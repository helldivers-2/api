using Helldivers.Models.ArrowHead;
using Helldivers.Models.Domain.Localization;
using Helldivers.Models.V1;

namespace Helldivers.Core.Mapping.V1;

/// <summary>
/// Handles mapping for <see cref="Dispatch" />.
/// </summary>
public sealed class DispatchMapper
{
    /// <summary>
    /// Maps ArrowHead's <see cref="WarInfo" /> onto V1's <see cref="Dispatch" />es.
    /// </summary>
    public IEnumerable<Dispatch> MapToV1(MappingContext context)
    {
        // Group all translations of each item in a single pass.
        foreach (var translations in TranslationIndex.Group(context.NewsFeeds, item => item.Id))
            yield return MapToV1(context, translations);
    }

    private Dispatch MapToV1(MappingContext context, Dictionary<string, NewsFeedItem> translations)
    {
        var invariant = translations.Values.First();
        var messages = translations.Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value.Message));

        return new Dispatch(
            Id: invariant.Id,
            Published: context.RelativeGameStart.AddSeconds(invariant.Published),
            Type: invariant.Type,
            Message: LocalizedMessage.FromStrings(messages)
        );
    }
}
