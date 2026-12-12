using Helldivers.Sync.Hosted;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Helldivers.API.Services;

/// <summary>
/// Caches serialized (and compressed) JSON responses of endpoints whose payload only changes when a sync completes.
/// </summary>
/// <remarks>
/// Without this every request re-serializes (and re-compresses) payloads of up to several hundred kilobytes, while
/// the underlying data only changes once per sync (every ~20 seconds).
/// Responses are cached per endpoint and per culture (the only request-specific input of the payload), and the whole
/// cache is replaced whenever one of the sync services completes a new sync.
/// </remarks>
public sealed class JsonResponseCache(
    IOptions<JsonOptions> json,
    ArrowHeadSyncService arrowHead,
    SteamSyncService steam
)
{
    private const string ContentType = "application/json; charset=utf-8";

    private sealed class Generation((long ArrowHead, long Steam) version)
    {
        public (long ArrowHead, long Steam) Version { get; } = version;

        public ConcurrentDictionary<(string Endpoint, string Culture), Lazy<Entry>> Entries { get; } = new();
    }

    private sealed class Entry(byte[] json)
    {
        private readonly object _lock = new();
        private byte[]? _brotli;
        private byte[]? _gzip;

        public byte[] Json { get; } = json;

        public byte[] Brotli()
        {
            lock (_lock)
                return _brotli ??= Compress(Json, static stream => new BrotliStream(stream, CompressionLevel.Optimal, leaveOpen: true));
        }

        public byte[] Gzip()
        {
            lock (_lock)
                return _gzip ??= Compress(Json, static stream => new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true));
        }

        private static byte[] Compress(byte[] source, Func<Stream, Stream> createCompressor)
        {
            using var output = new MemoryStream(capacity: source.Length / 4);
            using (var compressor = createCompressor(output))
                compressor.Write(source);

            return output.ToArray();
        }
    }

    private Generation _generation = new((0, 0));

    /// <summary>
    /// Returns the (cached) JSON response for <paramref name="endpoint" />, building it with <paramref name="factory" />
    /// if it hasn't been built since the last sync.
    /// </summary>
    public IResult Json<T>(HttpContext context, string endpoint, Func<T> factory)
    {
        var entry = GetEntry(endpoint, factory);

        var encoding = SelectEncoding(context.Request);
        var body = encoding switch
        {
            "br" => entry.Brotli(),
            "gzip" => entry.Gzip(),
            _ => entry.Json
        };

        // Compressed bodies are pre-built, so tell the compression middleware (which skips already-encoded responses)
        // to stay out of the way.
        context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
        if (encoding is not null)
            context.Response.Headers.ContentEncoding = encoding;

        return Results.Bytes(body, ContentType);
    }

    private Entry GetEntry<T>(string endpoint, Func<T> factory)
    {
        var version = (arrowHead.LastUpdated?.Ticks ?? 0, steam.LastUpdated?.Ticks ?? 0);
        var generation = _generation;
        if (generation.Version != version)
        {
            // A sync completed since the last request, so everything cached is stale.
            generation = new Generation(version);
            _generation = generation;
        }

        var lazy = generation.Entries.GetOrAdd((endpoint, CultureInfo.CurrentCulture.Name), _ => new Lazy<Entry>(() =>
        {
            var typeInfo = (JsonTypeInfo<T>)json.Value.SerializerOptions.GetTypeInfo(typeof(T));

            return new Entry(JsonSerializer.SerializeToUtf8Bytes(factory(), typeInfo));
        }));

        return lazy.Value;
    }

    /// <summary>
    /// Picks the best encoding the client accepts out of the ones we can pre-build.
    /// </summary>
    private static string? SelectEncoding(HttpRequest request)
    {
        var header = request.Headers.AcceptEncoding;
        if (header.Count is 0)
            return null;

        var brotli = false;
        var gzip = false;
        foreach (var value in header)
        {
            foreach (var part in (value ?? string.Empty).Split(','))
            {
                var segments = part.Split(';', 2, StringSplitOptions.TrimEntries);
                var name = segments[0];

                // Skip encodings the client explicitly refuses (q=0).
                if (segments.Length is 2 && IsZeroQuality(segments[1]))
                    continue;

                if (name.Equals("br", StringComparison.OrdinalIgnoreCase))
                    brotli = true;
                else if (name.Equals("gzip", StringComparison.OrdinalIgnoreCase) || name is "*")
                    gzip = true;
            }
        }

        return brotli ? "br" : gzip ? "gzip" : null;
    }

    private static bool IsZeroQuality(string parameter)
    {
        var separator = parameter.IndexOf('=');

        return separator > 0
            && parameter[..separator].Trim().Equals("q", StringComparison.OrdinalIgnoreCase)
            && double.TryParse(parameter[(separator + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var quality)
            && quality is 0;
    }
}
