using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sukun.Core;

/// <summary>
/// Preserves the stable wire/raw identifier of an enum member (the Swift raw values used by
/// persisted history and context keys) while keeping idiomatic PascalCase C# member names.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RawValueAttribute(string value) : Attribute
{
    public string Value { get; } = value;
}

public static class RawEnum
{
    private static readonly ConcurrentDictionary<Type, Dictionary<string, Enum>> ByRaw = new();
    private static readonly ConcurrentDictionary<Type, Dictionary<Enum, string>> ByMember = new();

    private static void Ensure(Type type)
    {
        ByRaw.GetOrAdd(type, static t =>
        {
            var map = new Dictionary<string, Enum>(StringComparer.Ordinal);
            foreach (var field in t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                var member = (Enum)field.GetValue(null)!;
                var raw = field.GetCustomAttributes(typeof(RawValueAttribute), false)
                    .OfType<RawValueAttribute>()
                    .FirstOrDefault()?.Value ?? field.Name;
                map[raw] = member;
                ByMember.GetOrAdd(t, _ => new Dictionary<Enum, string>())[member] = raw;
            }
            return map;
        });
    }

    /// <summary>Returns the stable raw identifier (for example "codingAndWriting").</summary>
    public static string ToRaw(this Enum value)
    {
        Ensure(value.GetType());
        return ByMember.TryGetValue(value.GetType(), out var map) && map.TryGetValue(value, out var raw)
            ? raw
            : value.ToString();
    }

    public static T ParseRaw<T>(string raw) where T : struct, Enum
    {
        Ensure(typeof(T));
        if (ByRaw.TryGetValue(typeof(T), out var map) && map.TryGetValue(raw, out var member))
        {
            return (T)member;
        }
        return Enum.TryParse<T>(raw, ignoreCase: true, out var fallback) ? fallback : default;
    }

    public static bool TryParseRaw<T>(string raw, out T value) where T : struct, Enum
    {
        Ensure(typeof(T));
        if (ByRaw.TryGetValue(typeof(T), out var map) && map.TryGetValue(raw, out var member))
        {
            value = (T)member;
            return true;
        }
        return Enum.TryParse(raw, ignoreCase: true, out value);
    }

    public static IReadOnlyList<T> All<T>() where T : struct, Enum =>
        Enum.GetValues<T>();
}

/// <summary>JSON converter that reads and writes the raw identifier instead of the C# member name.</summary>
public sealed class RawEnumJsonConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var raw = reader.GetString();
        return string.IsNullOrEmpty(raw) ? default : RawEnum.ParseRaw<T>(raw);
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToRaw());
    }
}

public sealed class RawEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var converter = typeof(RawEnumJsonConverter<>).MakeGenericType(typeToConvert);
        return (JsonConverter)Activator.CreateInstance(converter)!;
    }
}

public static class SukunJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };
        options.Converters.Add(new RawEnumConverterFactory());
        return options;
    }
}

public static class DateKey
{
    /// <summary>Local calendar day key in `yyyy-MM-dd`, matching the macOS persisted history.</summary>
    public static string For(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string For(DateTimeOffset date) => For(date.LocalDateTime);
}

public static class TimeText
{
    public static string Short(DateTime value) => value.ToString("HH:mm", Localization.Loc.Culture);

    public static string Duration(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        var totalMinutes = (int)Math.Floor(value.TotalMinutes);
        return totalMinutes < 60
            ? Localization.Loc.T("duration.minutes", totalMinutes)
            : Localization.Loc.T("duration.hoursMinutes", totalMinutes / 60,
                (totalMinutes % 60).ToString("00", Localization.Loc.Culture));
    }

    public static string Countdown(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        var totalSeconds = (int)Math.Floor(value.TotalSeconds);
        return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
    }
}
