using Helldivers.Core.Hdml;
using Helldivers.Models.ArrowHead;
using Helldivers.Models.Domain.Localization;
using Helldivers.Models.V2;

namespace Helldivers.Core.Mapping.V2;

/// <summary>
/// Handles mapping for <see cref="Dispatch" />.
/// </summary>
public sealed class DispatchMapper(HdmlParser parser)
{
    /// <summary>
    /// Maps ArrowHead's <see cref="WarInfo" /> onto V2's <see cref="Dispatch" />es.
    /// </summary>
    public IEnumerable<Dispatch> MapToV2(MappingContext context)
    {
        // Group all translations of each item in a single pass.
        foreach (var translations in TranslationIndex.Group(context.NewsFeeds, item => item.Id))
            yield return MapToV2(context, translations);
    }

    private Dispatch MapToV2(MappingContext context, Dictionary<string, NewsFeedItem> translations)
    {
        var invariant = translations.Values.First();
        var messages = translations.Select(pair =>
            new KeyValuePair<string, string>(pair.Key, parser.Compile(pair.Value.Message)));

        return new Dispatch(
            Id: invariant.Id,
            Published: context.RelativeGameStart.AddSeconds(invariant.Published),
            Type: invariant.Type,
            Message: LocalizedMessage.FromStrings(messages)
        );
    }
}
