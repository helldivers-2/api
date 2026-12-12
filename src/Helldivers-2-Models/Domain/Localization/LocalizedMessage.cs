using System.Globalization;
using System.Text.Json.Serialization;

namespace Helldivers.Models.Domain.Localization;

/// <summary>
/// Represents a string that is available in multiple languages.
/// </summary>
/// <param name="Messages">A list of all messages and the <see cref="CultureInfo" /> in which they are available.</param>
[JsonConverter(typeof(LocalizedMessageConverter))]
public sealed record LocalizedMessage(IReadOnlyDictionary<CultureInfo, string> Messages)
{
    /// <summary>
    /// The culture to retrieve when the <see cref="CultureInfo.CurrentCulture" /> is not available.
    /// </summary>
    public static CultureInfo FallbackCulture { get; set; } = null!;

    /// <summary>
    /// Represents the <see cref="CultureInfo.InvariantCulture" /> as a named culture that can be assigned by the request
    /// localization middleware.
    /// Selecting this culture will result in all languages being serialized at once.
    /// </summary>
    public static readonly CultureInfo InvariantCulture = new CultureInfo("ivl-IV");

    /// <summary>
    /// Factory method for creating a <see cref="LocalizedMessage" /> from a list of {language, value} pairs.
    /// </summary>
    public static LocalizedMessage FromStrings(IEnumerable<KeyValuePair<string, string>> values)
    {
        var messages = new Dictionary<CultureInfo, string>();
        foreach (var (key, value) in values)
            Add(messages, key, value);

        return new LocalizedMessage(messages);
    }

    /// <summary>
    /// Factory method for creating a <see cref="LocalizedMessage" /> from a list of [language, value] pairs.
    /// </summary>
    public static LocalizedMessage FromStrings(IEnumerable<string[]> values)
    {
        var messages = new Dictionary<CultureInfo, string>();
        foreach (var pair in values)
            Add(messages, pair[0], pair[1]);

        return new LocalizedMessage(messages);
    }

    /// <summary>
    /// Adds <paramref name="value" /> for both the culture of <paramref name="language" /> and its parent
    /// (eg. 'en-US' and 'en'). The first value for a culture wins.
    /// </summary>
    private static void Add(Dictionary<CultureInfo, string> messages, string language, string value)
    {
        // GetCultureInfo returns cached instances, whereas `new CultureInfo(..)` is relatively expensive and was
        // called for every language of every message on every sync.
        var culture = CultureInfo.GetCultureInfo(language);

        messages.TryAdd(culture, value);
        messages.TryAdd(culture.Parent, value);
    }
}
