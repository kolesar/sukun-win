using System.Net;
using System.Net.Http;
using System.Text;
using Sukun.Core;

namespace Sukun.Tests;

/// <summary>
/// The Windows coach must not be "deterministic by default". These tests prove that the automatic
/// provider discovers a local OpenAI-compatible runtime, chooses a chat model, and only degrades
/// when no runtime exists.
/// </summary>
public static class CoachDiscoveryTests
{
    [Test]
    public static async Task Discovery_Finds_Ollama_On_Its_OpenAI_Port()
    {
        var handler = new LocalAiHandler("http://127.0.0.1:11434/v1");
        var result = await CoachEndpointDiscovery.DiscoverAsync(handler, "http://127.0.0.1:11434/v1");
        Assert.NotNull(result);
        Assert.Equal("ollama", result!.ProviderId);
        Assert.Equal("qwen2.5:7b", result.Model);
        Assert.True(result.Models.Any(model => model.Contains("embed", StringComparison.OrdinalIgnoreCase)));
    }

    [Test]
    public static async Task Automatic_Provider_Reports_Ready_When_Local_Model_Exists()
    {
        var handler = new LocalAiHandler("http://127.0.0.1:11434/v1");
        var model = CoachModelFactory.Create(new CoachProviderOptions
        {
            ProviderId = "auto",
            Endpoint = "http://127.0.0.1:11434/v1",
        }, handler);
        Assert.True(model is DiscoveringCoachModel);
        var state = await model.CheckAvailabilityAsync();
        Assert.True(state.IsAvailable, state.Label);
        Assert.True(state.Label.Contains("qwen2.5", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public static async Task Automatic_Provider_Is_Honest_When_No_Model_Exists()
    {
        var handler = new LocalAiHandler("http://127.0.0.1:33333/v1");
        var result = await CoachEndpointDiscovery.DiscoverAsync(handler, "http://127.0.0.1:1/v1");
        Assert.True(result is null);

        var model = CoachModelFactory.Create(new CoachProviderOptions
        {
            ProviderId = "auto",
            Endpoint = "http://127.0.0.1:1/v1",
        }, handler);
        var state = await model.CheckAvailabilityAsync();
        Assert.False(state.IsAvailable);
        Assert.Contains(state.Label, "No local language model", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public static void Model_Selection_Ignores_Embeddings_And_Prefers_Chat_Models()
    {
        var models = new[]
        {
            "nomic-embed-text:latest",
            "whisper-large-v3",
            "qwen2.5:7b",
            "llama3.2:latest",
        };
        Assert.Equal("qwen2.5:7b", CoachEndpointDiscovery.ChooseModel(models, null));
        Assert.Equal("llama3.2:latest", CoachEndpointDiscovery.ChooseModel(models, "llama3.2"));
    }

    [Test]
    public static void Existing_Deterministic_Default_Migrates_To_Automatic_Once()
    {
        var old = new ErgonomicPreferences
        {
            CoachProviderId = "deterministic",
            CoachProviderMigrationVersion = 0,
        };
        old.Normalize();
        Assert.Equal("auto", old.CoachProviderId);
        Assert.Equal(1, old.CoachProviderMigrationVersion);

        var explicitChoice = new ErgonomicPreferences
        {
            CoachProviderId = "deterministic",
            CoachProviderMigrationVersion = 1,
        };
        explicitChoice.Normalize();
        Assert.Equal("deterministic", explicitChoice.CoachProviderId);
    }
    private sealed class LocalAiHandler : HttpMessageHandler
    {
        private readonly string _liveEndpoint;

        public LocalAiHandler(string liveEndpoint) => _liveEndpoint = liveEndpoint.TrimEnd('/');

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.ToString() ?? string.Empty;
            if (!url.StartsWith(_liveEndpoint + "/models", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            const string json = """
                {"data":[
                  {"id":"nomic-embed-text:latest"},
                  {"id":"llama3.2:latest"},
                  {"id":"qwen2.5:7b"}
                ]}
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }
}
