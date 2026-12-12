using Helldivers.Models;
using Helldivers.Models.ArrowHead;
using Helldivers.Sync.Configuration;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Helldivers.Sync.Services;

/// <summary>
/// Handles communication with the ArrowHead API.
/// </summary>
public sealed class ArrowHeadApiService(
    IOptions<HelldiversSyncConfiguration> options,
    HttpClient http
)
{
    /// <summary>
    /// Gets the identifier of the current war season from ArrowHead's API.
    /// </summary>
    public async Task<(Memory<byte>, WarId)> GetCurrentSeason(CancellationToken cancellationToken)
    {
        var request = BuildRequest("/api/WarSeason/current/WarID");
        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        var memory = await CollectContent(response.Content, cancellationToken);
        var warId = JsonSerializer.Deserialize(
            memory.Span,
            ArrowHeadSerializerContext.Default.WarId
        ) ?? throw new InvalidOperationException();

        return (memory, warId);
    }

    /// <summary>
    /// Fetch <see cref="WarInfo" /> from ArrowHead's API.
    /// </summary>
    public async Task<Memory<byte>> GetWarInfo(string season, CancellationToken cancellationToken)
    {
        var request = BuildRequest($"/api/WarSeason/{season}/WarInfo");
        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        return await CollectContent(response.Content, cancellationToken);
    }

    /// <summary>
    /// Fetch <see cref="WarStatus" /> from ArrowHead's API.
    /// </summary>
    public async Task<Memory<byte>> GetWarStatus(string season, string language, CancellationToken cancellationToken)
    {
        var request = BuildRequest($"/api/WarSeason/{season}/Status", language);
        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        return await CollectContent(response.Content, cancellationToken);
    }

    /// <summary>
    /// Fetch a single page of the newsfeed of a given <paramref name="season" /> in <paramref name="language" />,
    /// starting at <paramref name="fromTimestamp" />. ArrowHead returns at most <see cref="HelldiversSyncConfiguration.NewsFeedMaxEntries" />
    /// entries per call, oldest-first from <paramref name="fromTimestamp" /> onwards.
    /// </summary>
    private async Task<Memory<byte>> LoadFeedPage(string season, string language, uint fromTimestamp,
        CancellationToken cancellationToken)
    {
        // If the `NewsFeedMaxEntries` flag is not set to 0 we pass it in.
        // This parameter needs to be passed or a 400 status code will be returned occasionally.
        var request = options.Value.NewsFeedMaxEntries is 0
            ? BuildRequest($"/api/NewsFeed/{season}?fromTimestamp={fromTimestamp}", language)
            : BuildRequest($"/api/NewsFeed/{season}?maxEntries={options.Value.NewsFeedMaxEntries}&fromTimestamp={fromTimestamp}", language);

        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        return await CollectContent(response.Content, cancellationToken);
    }

    /// <summary>
    /// Fetch the entire newsfeed of a given <paramref name="season" /> in <paramref name="language" />, paging
    /// through ArrowHead's API (which only ever returns up to <see cref="HelldiversSyncConfiguration.NewsFeedMaxEntries" />
    /// entries per call starting at a given timestamp) until every entry has been collected.
    /// </summary>
    public async Task<Memory<byte>> LoadFeed(string season, string language, CancellationToken cancellationToken)
    {
        var maxEntries = options.Value.NewsFeedMaxEntries;
        var fromTimestamp = options.Value.NewsFeedFromTimestamp;
        var pages = new List<Memory<byte>>(2);

        // Safety net so a misbehaving upstream (eg. always returning a full page) can't loop forever.
        for (var page = 0; page < 1_000; page++)
        {
            var raw = await LoadFeedPage(season, language, fromTimestamp, cancellationToken);

            // We only need to know how many entries the page holds and how far it got, so we scan the raw JSON
            // instead of materializing (and later re-serializing) every entry.
            var (count, newest) = ScanFeedPage(raw.Span);
            if (count is 0)
                break;

            pages.Add(raw);

            // A page smaller than what we asked for means we've reached the end of the feed.
            if (maxEntries is 0 || count < maxEntries)
                break;

            // Advance the window to just after the newest entry we've seen so far, so the next page
            // picks up where this one left off instead of re-fetching the same entries forever.
            fromTimestamp = checked((uint)(newest + 1));
        }

        return pages.Count switch
        {
            0 => "[]"u8.ToArray(),
            1 => pages[0], // The usual case: hand ArrowHead's response through untouched.
            _ => ConcatenateArrays(pages)
        };
    }

    /// <summary>
    /// Counts the entries of a newsfeed page and finds the newest <c>published</c> timestamp, without allocating.
    /// </summary>
    private static (int Count, long Newest) ScanFeedPage(ReadOnlySpan<byte> json)
    {
        var count = 0;
        var newest = long.MinValue;
        var reader = new Utf8JsonReader(json);

        while (reader.Read())
        {
            // The page is an array (depth 0) of flat objects (depth 1) whose properties are at depth 2.
            if (reader.TokenType is JsonTokenType.StartObject && reader.CurrentDepth is 1)
                count++;
            else if (reader.TokenType is JsonTokenType.PropertyName && reader.CurrentDepth is 2
                     && Ascii.EqualsIgnoreCase(reader.ValueSpan, "published"u8))
            {
                reader.Read();
                newest = Math.Max(newest, reader.GetInt64());
            }
        }

        return (count, newest);
    }

    /// <summary>
    /// Merges multiple raw JSON arrays into one, by splicing their elements together.
    /// </summary>
    private static Memory<byte> ConcatenateArrays(List<Memory<byte>> arrays)
    {
        var buffer = new byte[arrays.Sum(array => array.Length) + arrays.Count + 2];
        var written = 0;
        buffer[written++] = (byte)'[';

        foreach (var array in arrays)
        {
            var span = array.Span;
            var inner = span[(span.IndexOf((byte)'[') + 1)..span.LastIndexOf((byte)']')];
            if (inner.Trim(" \t\r\n"u8).IsEmpty)
                continue;

            if (written > 1)
                buffer[written++] = (byte)',';

            inner.CopyTo(buffer.AsSpan(written));
            written += inner.Length;
        }

        buffer[written++] = (byte)']';

        return buffer.AsMemory(0, written);
    }

    /// <summary>
    /// Loads assignments of a given <paramref name="season" /> in <paramref name="language" />.
    /// </summary>
    public async Task<Memory<byte>> LoadAssignments(string season, string language, CancellationToken cancellationToken)
    {
        var request = BuildRequest($"/api/v2/Assignment/War/{season}", language);
        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        return await CollectContent(response.Content, cancellationToken);
    }

    /// <summary>
    /// Loads space station of a given <paramref name="season" /> and <paramref name="id"/> in <paramref name="language" />.
    /// </summary>
    public async Task<Memory<byte>> LoadSpaceStations(string season, long id, string language,
        CancellationToken cancellationToken)
    {
        var request = BuildRequest($"/api/SpaceStation/{season}/{id}", language);
        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        return await CollectContent(response.Content, cancellationToken);
    }

    /// <summary>
    /// Fetch <see cref="WarSummary" /> from ArrowHead's API.
    /// </summary>
    public async Task<Memory<byte>> GetSummary(string season, CancellationToken cancellationToken)
    {
        var request = BuildRequest($"/api/Stats/war/{season}/summary");
        using var response = await http.SendAsync(request, cancellationToken);

        // Throw on error responses so we don't have to look down the entire serialisation tree.
        response.EnsureSuccessStatusCode();

        return await CollectContent(response.Content, cancellationToken);
    }

    private HttpRequestMessage BuildRequest(string url, string? language = null)
    {
        if (string.IsNullOrWhiteSpace(language))
            language = options.Value.Languages.First();

        return new HttpRequestMessage(HttpMethod.Get, url)
        {
            Headers = { AcceptLanguage = { StringWithQualityHeaderValue.Parse(language) } }
        };
    }

    /// <summary>
    /// Reads the <paramref name="content" /> into a single right-sized buffer (no intermediate MemoryStream growth
    /// and no trailing <c>ToArray()</c> copy) that can be used with zero-copy semantics.
    /// </summary>
    private static async Task<Memory<byte>> CollectContent(HttpContent content, CancellationToken cancellationToken)
        => new Memory<byte>(await content.ReadAsByteArrayAsync(cancellationToken));
}
