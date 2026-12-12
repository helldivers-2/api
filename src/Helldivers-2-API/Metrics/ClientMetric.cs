using Microsoft.AspNetCore.Localization;
using System.Text.RegularExpressions;

namespace Helldivers.API.Metrics;

/// <summary>
/// Handles the logic for generating the `Client` label in the Prometheus metrics for HTTP requests.
/// </summary>
public static partial class ClientMetric
{
    /// <summary>
    /// The name of a client that couldn't be identified.
    /// </summary>
    private const string UNKNOWN_CLIENT_NAME = "Unknown";

    /// <summary>
    /// The name for clients that are developing locally (e.g. localhost, ...).
    /// </summary>
    private const string LOCAL_DEVELOPMENT_CLIENT_NAME = "Development";

    [GeneratedRegex(@"^[a-z0-9]{24}--.+\.netlify\.app$")]
    private static partial Regex IsNetlifyApp();

    /// <summary>
    /// The maximum number of distinct client names we keep a Prometheus label for.
    /// Client names are user supplied, so without a limit anyone can create an unbounded number of metric series.
    /// </summary>
    private const int MAX_METRIC_CLIENTS = 100;

    private const int MAX_CLIENT_NAME_LENGTH = 64;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> KnownMetricClients = new();

    /// <summary>
    /// Like <see cref="GetClientName" />, but bounded so it can be safely used as a metric label.
    /// Names beyond the first <see cref="MAX_METRIC_CLIENTS" /> distinct ones are reported as 'Other'.
    /// </summary>
    public static string GetMetricClientName(HttpContext context)
    {
        var name = GetClientName(context);
        if (name.Length > MAX_CLIENT_NAME_LENGTH)
            name = name[..MAX_CLIENT_NAME_LENGTH];

        if (KnownMetricClients.ContainsKey(name))
            return name;

        if (KnownMetricClients.Count >= MAX_METRIC_CLIENTS)
            return "Other";

        KnownMetricClients.TryAdd(name, 0);

        return name;
    }

    /// <summary>
    /// Counts requests per language, to find out which of the synchronized languages are actually used.
    /// </summary>
    public static readonly Prometheus.Counter RequestsByLanguage = Prometheus.Metrics.CreateCounter(
        "helldivers_requests_by_language_total",
        "Number of API requests, by the language they were served in.",
        "language"
    );

    /// <summary>
    /// The language (culture) the request was served in, for use as a metric label.
    /// </summary>
    /// <remarks>
    /// This is the culture selected by the request localization middleware, which only ever resolves to one of the
    /// supported cultures (or the default), so the number of distinct values is bounded by the configured languages.
    /// Requests that never reach the localization middleware (eg. blacklisted clients) are reported as 'none'.
    /// </remarks>
    public static string GetLanguage(HttpContext context)
        => context.Features.Get<IRequestCultureFeature>()?.RequestCulture.Culture.Name ?? "none";

    /// <summary>
    /// Extracts the name of the client for the incoming request.
    /// </summary>
    public static string GetClientName(HttpContext context)
    {
        // If we have an authenticated user, use their name instead
        if (context.User.Identity is { Name: { } name })
            return name;

        // If the client sends `X-Super-Client` we use that name
        if (context.Request.Headers.TryGetValue(Constants.CLIENT_HEADER_NAME, out var superClient))
            if (string.IsNullOrWhiteSpace(superClient) is false)
                return superClient!;

        if (GetBrowserClientName(context.Request) is { } clientName)
            return clientName;

        return UNKNOWN_CLIENT_NAME;
    }

    /// <summary>
    /// If the client is a browser it sends specific headers along.
    /// Attempt to parse out those headers to get the domain and perform some additional normalization.
    ///
    /// If we can't find any of those headers simply return <c>null</c>
    /// </summary>
    private static string? GetBrowserClientName(HttpRequest request)
    {
        string? result = null;
        if (string.IsNullOrWhiteSpace(request.Headers.Referer) is false)
            result = request.Headers.Referer!;
        if (string.IsNullOrWhiteSpace(request.Headers.Origin) is false)
            result = request.Headers.Origin!;

        if (result is not null && Uri.TryCreate(result, UriKind.Absolute, out var uri))
        {
            // Localhost etc just return local development for a client name.
            if (uri.Host.Equals("localhost", StringComparison.InvariantCultureIgnoreCase))
                return LOCAL_DEVELOPMENT_CLIENT_NAME;

            // Netlify seems to generate urls with random prefixes like following:
            // <24 characters random>--<projectname>.netlify.app
            // we normalize to <projectname>.netlify.app
            if (IsNetlifyApp().IsMatch(uri.Host))
                return uri.Host[26..];

            return uri.Host;
        }

        return result;
    }

    private static string? GetSuperClient(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(Constants.CLIENT_HEADER_NAME, out var superClient))
            if (string.IsNullOrWhiteSpace(superClient) is false)
                return superClient;

        return context.Request.Query[Constants.CLIENT_HEADER_NAME.ToLowerInvariant()];
    }
}
