using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Gumption.Configuration;

/// <summary>
/// Refuses <c>null</c> for a setting that has no meaning for it, as a site's files are read
/// (D77). A few have one: an offline copy's <c>refuseAfterDays</c> is never when it is null,
/// and a week when it is left out. They are the ones whose type here says they may be null.
/// </summary>
/// <remarks>
/// <para>
/// System.Text.Json refuses null for a number or a choice, in words for whoever wrote the
/// class, and otherwise puts it in a property that says it is never null, so that whatever
/// uses the setting first fails. Its <c>RespectNullableAnnotations</c> looks at neither a
/// list's entries nor a map's, and names .NET's types in what it says.
/// </para>
/// <para>
/// <see cref="Refuse"/> gives it to every settings type in one place, as
/// <see cref="UnknownSettings"/> does, so a setting added later cannot be without it.
/// </para>
/// </remarks>
internal static class NullSettings
{
    internal const string Optional = "null is no value for this setting: give it one, or take the setting out to have its default";
    internal const string Required = "null is no value for this setting, which must have one";

    /// <summary>For a contract's modifiers: has a settings type's settings refuse null, and a list or a map of them null in it.</summary>
    public static void Refuse(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || !UnknownSettings.IsSettings(info.Type))
        {
            return;
        }

        var annotations = new NullabilityInfoContext();
        foreach (JsonPropertyInfo property in info.Properties)
        {
            if (property.Set is not { } set || property.AttributeProvider is not PropertyInfo member)
            {
                continue;
            }

            string refusal = property.IsRequired ? Required : Optional;
            Type type = property.PropertyType;
            if (type.IsValueType)
            {
                if (Nullable.GetUnderlyingType(type) is null)
                {
                    property.CustomConverter = (JsonConverter)Activator.CreateInstance(typeof(NeverNull<>).MakeGenericType(type), info.Options.GetConverter(type), refusal)!;
                }

                continue;
            }

            bool mayBeNull = annotations.Create(member).WriteState == NullabilityState.Nullable;
            property.Set = (settings, value) =>
            {
                if ((value is null && !mayBeNull ? refusal : NullIn(value)) is { } problem)
                {
                    throw new JsonException(problem);
                }

                set(settings, value);
            };
        }
    }

    /// <summary>Which entry of a list or a map is null, or null when none is. No setting has a meaning for one.</summary>
    private static string? NullIn(object? value)
    {
        string? entry = value switch
        {
            IDictionary map => map.Keys.Cast<object>().Where(key => map[key] is null).Select(key => $"\"{key}\"").FirstOrDefault(),
            IList list when list.Cast<object?>().ToList().IndexOf(null) is >= 0 and var place => $"entry {place + 1}",
            _ => null,
        };
        return entry is null ? null : $"{entry} is null: give it a value, or take it out";
    }

    /// <summary>Reads a number, a yes or no, or a choice as it is read anywhere, but for null.</summary>
    private sealed class NeverNull<T>(JsonConverter<T> usual, string refusal) : JsonConverter<T>
        where T : struct
    {
        public override bool HandleNull => true;

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.Null ? throw new JsonException(refusal) : usual.Read(ref reader, typeToConvert, options);

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => usual.Write(writer, value, options);
    }
}
