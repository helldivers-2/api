using Helldivers.Sync.Hosted;
using Helldivers.Sync.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace Helldivers.Sync.Extensions;

/// <summary>
/// Contains extension methods for <see cref="IServiceCollection" />.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds all services related to the Helldivers API to the service container.
    /// </summary>
    public static IServiceCollection AddHelldiversSync(this IServiceCollection services)
    {
        services.AddSingleton<ArrowHeadSyncService>();
        services.AddSingleton<SteamSyncService>();
        services.AddHostedService(provider => provider.GetRequiredService<ArrowHeadSyncService>());
        services.AddHostedService(provider => provider.GetRequiredService<SteamSyncService>());

        services.AddHttpClient<SteamApiService>()
            .ConfigurePrimaryHttpMessageHandler(CreateHandler);
        services.AddHttpClient<ArrowHeadApiService>(http =>
            {
                http.BaseAddress = new Uri("https://api.live.prod.thehelldiversgame.com");
            })
            .ConfigurePrimaryHttpMessageHandler(CreateHandler);

        return services;
    }

    /// <summary>
    /// Creates the primary handler for outgoing sync requests, with compression enabled.
    /// ArrowHead's JSON compresses ~3.5x, which reduces the amount of data we have to pull through the socket.
    /// </summary>
    private static SocketsHttpHandler CreateHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
    };
}
