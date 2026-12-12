using Helldivers.Core.Facades;
using Helldivers.Core.Mapping;
using Helldivers.Core.Storage.ArrowHead;
using Helldivers.Models;
using Helldivers.Models.Steam;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Helldivers.Core;

/// <summary>
/// Rather than having the sync service be aware of all mappings and storage versions,
/// this facade class handles dispatching incoming data to the correct underlying stores.
/// </summary>
public sealed class StorageFacade(ArrowHeadStore arrowHead, SteamFacade steam, V1Facade v1, V2Facade v2)
{
    /// <summary>
    /// The raw newsfeeds that were last mapped successfully, used to skip re-parsing and re-mapping when ArrowHead
    /// returns the exact same bytes (the newsfeed rarely changes, but is by far the largest payload).
    /// </summary>
    private Dictionary<string, Memory<byte>>? _lastRawNewsFeeds;

    /// <summary>
    /// Updates all stores that rely on <see cref="SteamNewsFeed" />.
    /// </summary>
    public ValueTask UpdateStores(SteamNewsFeed feed)
        => steam.UpdateStores(feed);

    /// <summary>
    /// Updates all stores that rely on ArrowHead's models.
    /// </summary>
    public async ValueTask UpdateStores(Memory<byte> rawWarId,
        Memory<byte> rawWarInfo,
        Dictionary<string, Memory<byte>> rawWarStatuses,
        Memory<byte> rawWarSummary,
        Dictionary<string, Memory<byte>> rawNewsFeeds,
        Dictionary<string, Memory<byte>> rawAssignments,
        Dictionary<long, Dictionary<string, Memory<byte>>> rawStations)
    {
        // If the newsfeeds are byte-for-byte identical to the previous sync we keep the previous buffers
        // (so the freshly downloaded ones can be collected immediately) and skip parsing + mapping them.
        var newsFeedsChanged = HasChanged(_lastRawNewsFeeds, rawNewsFeeds);
        if (newsFeedsChanged is false)
            rawNewsFeeds = _lastRawNewsFeeds!;

        arrowHead.UpdateRawStore(
            rawWarId,
            rawWarInfo,
            rawWarSummary,
            rawWarStatuses,
            rawNewsFeeds,
            rawAssignments,
            rawStations
        );

        var warId = DeserializeOrThrow(rawWarId, ArrowHeadSerializerContext.Default.WarId);
        var warInfo = DeserializeOrThrow(rawWarInfo, ArrowHeadSerializerContext.Default.WarInfo);
        // Only the first (invariant) war status is used for mapping, so there's no need to parse all translations.
        var warStatuses = new Dictionary<string, Models.ArrowHead.WarStatus>(1);
        foreach (var (language, rawWarStatus) in rawWarStatuses)
        {
            warStatuses.Add(language, DeserializeOrThrow(rawWarStatus, ArrowHeadSerializerContext.Default.WarStatus));
            break;
        }
        var warSummary = DeserializeOrThrow(rawWarSummary, ArrowHeadSerializerContext.Default.WarSummary);
        var newsFeeds = new Dictionary<string, List<Models.ArrowHead.NewsFeedItem>>(newsFeedsChanged ? rawNewsFeeds.Count : 0);
        if (newsFeedsChanged)
        {
            foreach (var (language, rawNewsFeed) in rawNewsFeeds)
                newsFeeds.Add(language, DeserializeOrThrow(rawNewsFeed, ArrowHeadSerializerContext.Default.ListNewsFeedItem));
        }
        var assignments = rawAssignments.ToDictionary(
            pair => pair.Key,
            pair => DeserializeOrThrow(pair.Value, ArrowHeadSerializerContext.Default.ListAssignment)
        );

        var spaceStations = new Dictionary<string, List<Models.ArrowHead.SpaceStation>>();
        foreach (var (id, translations) in rawStations)
        {
            foreach (var (lang, translation) in translations)
            {
                if (spaceStations.ContainsKey(lang) is false)
                    spaceStations.Add(lang, new List<Models.ArrowHead.SpaceStation>());

                var stations = spaceStations[lang];
                stations.Add(DeserializeOrThrow(translation, ArrowHeadSerializerContext.Default.SpaceStation));
            }
        }

        var context = new MappingContext(
            warId,
            warInfo,
            warStatuses,
            warSummary,
            newsFeeds,
            assignments,
            spaceStations,
            newsFeedsChanged
        );

        await v1.UpdateStores(context);
        await v2.UpdateStores(context);

        // Only remember the newsfeeds once they've been mapped successfully, so a failure is retried next sync.
        _lastRawNewsFeeds = rawNewsFeeds;
    }

    /// <summary>
    /// Whether <paramref name="current" /> differs from <paramref name="previous" /> (languages or contents).
    /// </summary>
    private static bool HasChanged(Dictionary<string, Memory<byte>>? previous, Dictionary<string, Memory<byte>> current)
    {
        if (previous is null || previous.Count != current.Count)
            return true;

        foreach (var (language, bytes) in current)
        {
            if (previous.TryGetValue(language, out var old) is false || old.Span.SequenceEqual(bytes.Span) is false)
                return true;
        }

        return false;
    }

    private T DeserializeOrThrow<T>(Memory<byte> memory, JsonTypeInfo<T> typeInfo)
        => JsonSerializer.Deserialize(memory.Span, typeInfo) ?? throw new InvalidOperationException();
}
