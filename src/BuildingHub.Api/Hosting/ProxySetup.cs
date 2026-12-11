using Microsoft.AspNetCore.HttpOverrides;

namespace BuildingHub.Api.Hosting;

/// <summary>Trusts X-Forwarded-For and X-Forwarded-Proto only from the host nginx (loopback and Docker networks by default).</summary>
internal static class ProxySetup
{
    public static IServiceCollection AddBuildingHubForwardedHeaders(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var networks = configuration.GetSection("Proxy:KnownNetworks").Get<string[]>()
                ?? ["127.0.0.0/8", "::1/128", "172.16.0.0/12"];
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var network in networks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
        return services;
    }
}
