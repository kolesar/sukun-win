using System.Net.Http;
using System.Text.Json;

namespace Sukun.Core;

/// <summary>A local OpenAI-compatible model server discovered on this PC.</summary>
public sealed record CoachDiscoveryResult(
    string ProviderId,
    string DisplayName,
    string Endpoint,
    string Model,
    IReadOnlyList<string> Models)
{
    public bool IsAvailable => Model.Length > 0;
}

/// <summary>
/// Finds a local, OpenAI-compatible language-model server without bundling a multi-gigabyte runtime.
/// This is the Windows equivalent of FoundationModels' "the model is already there" contract: use
/// the best local runtime the user has, otherwise keep the honest guided fallback.
/// </summary>
public static class CoachEndpointDiscovery
{
    private static readonly (string ProviderId, string DisplayName, string Endpoint)[] Candidates =
    {
        ("ollama", "Ollama", "http://127.0.0.1:11434/v1"),
        ("foundry", "Foundry Local", "http://127.0.0.1:52495/v1"),
        ("foundry", "Foundry Local", "http://127.0.0.1:5764/v1"),
        ("openai-compatible", "LM Studio", "http://127.0.0.1:1234/v1"),
        ("openai-compatible", "llama.cpp", "http://127.0.0.1:8080/v1"),
    };

    private static readonly string[] PreferredModelFragments =
    {
        "phi-4-mini", "phi-4", "phi-3.5", "qwen3", "qwen2.5", "llama3.2", "llama3.1",
        "mistral", "gemma", "granite", "deepseek",
    };

    /// <summary>
    /// Probes local endpoints in a stable order. A configured endpoint is tried first, then the
    /// common Ollama, Foundry Local, LM Studio, and llama.cpp ports.
    /// </summary>
    public static async Task<CoachDiscoveryResult?> DiscoverAsync(
        HttpMessageHandler? handler = null,
        string? preferredEndpoint = null,
        CancellationToken cancellationToken = default)
    {
        var endpoints = new List<(string ProviderId, string DisplayName, string Endpoint)>();
        var preferred = (preferredEndpoint ?? string.Empty).Trim();
        if (preferred.Length > 0 && Uri.TryCreate(preferred, UriKind.Absolute, out var preferredUri))
        {
            var normalized = preferred.TrimEnd('/').Replace("localhost", "127.0.0.1", StringComparison.OrdinalIgnoreCase);
            var known = Candidates.FirstOrDefault(candidate =>
                string.Equals(candidate.Endpoint.TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase));
            endpoints.Add(known.Endpoint is null
                ? ("custom", "Custom local endpoint", normalized)
                : known);
        }
        foreach (var candidate in Candidates)
        {
            if (!endpoints.Any(existing => string.Equals(existing.Endpoint, candidate.Endpoint, StringComparison.OrdinalIgnoreCase)))
            {
                endpoints.Add(candidate);
            }
        }

        // Probe concurrently: a firewall-blackholed port must not delay a healthy Ollama/Foundry
        // server by several seconds. Order is preserved for the first working endpoint.
        var probes = endpoints
            .Select(candidate => ProbeAsync(candidate.ProviderId, candidate.DisplayName, candidate.Endpoint, handler, cancellationToken))
            .ToArray();
        var results = await Task.WhenAll(probes).ConfigureAwait(false);
        return results.FirstOrDefault(result => result is not null);
    }

    private static async Task<CoachDiscoveryResult?> ProbeAsync(
        string providerId,
        string displayName,
        string endpoint,
        HttpMessageHandler? handler,
        CancellationToken cancellationToken)
    {
        try
        {
            using var client = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null)
            {
                Timeout = TimeSpan.FromSeconds(1.8),
            };
            using var response = await client.GetAsync($"{endpoint}/models", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var models = ReadModelIds(document.RootElement);
            if (models.Count == 0) return null;
            var model = ChooseModel(models, preferredModel: null);
            return model.Length == 0 ? null : new CoachDiscoveryResult(providerId, displayName, endpoint, model, models);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
                                          or JsonException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reads both OpenAI (<c>data[].id</c>) and Ollama-style (<c>models[].name</c>) listings.</summary>
    public static IReadOnlyList<string> ReadModelIds(JsonElement root)
    {
        var ids = new List<string>();
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                AddIds(data, "id", ids);
            }
            if (root.TryGetProperty("models", out var models) && models.ValueKind == JsonValueKind.Array)
            {
                AddIds(models, "name", ids);
                AddIds(models, "id", ids);
            }
        }
        return ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void AddIds(JsonElement array, string property, ICollection<string> ids)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!item.TryGetProperty(property, out var value)) continue;
            if (value.ValueKind != JsonValueKind.String) continue;
            var id = value.GetString()?.Trim();
            if (!string.IsNullOrEmpty(id)) ids.Add(id);
        }
    }

    /// <summary>Chooses a small instruction-tuned chat model; embeddings and audio models are ignored.</summary>
    public static string ChooseModel(IReadOnlyList<string> models, string? preferredModel)
    {
        var usable = models
            .Where(id => !IsNonChatModel(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (usable.Count == 0) return string.Empty;

        var preferred = (preferredModel ?? string.Empty).Trim();
        if (preferred.Length > 0)
        {
            var exact = usable.FirstOrDefault(id => string.Equals(id, preferred, StringComparison.OrdinalIgnoreCase));
            if (exact is not null) return exact;
            var prefix = usable.FirstOrDefault(id => id.StartsWith(preferred, StringComparison.OrdinalIgnoreCase));
            if (prefix is not null) return prefix;
        }

        foreach (var fragment in PreferredModelFragments)
        {
            var match = usable.FirstOrDefault(id => id.Contains(fragment, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        return usable[0];
    }

    public static bool IsNonChatModel(string id) =>
        id.Contains("embed", StringComparison.OrdinalIgnoreCase)
        || id.Contains("whisper", StringComparison.OrdinalIgnoreCase)
        || id.Contains("tts", StringComparison.OrdinalIgnoreCase)
        || id.Contains("image", StringComparison.OrdinalIgnoreCase)
        || id.Contains("vision-only", StringComparison.OrdinalIgnoreCase);
}
