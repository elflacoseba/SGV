using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

// .NET 10 marca Microsoft.AspNetCore.HttpOverrides.IPNetwork como obsoleto en
// favor de System.Net.IPNetwork, que es el tipo de KnownIPNetworks.
using IPNetwork = System.Net.IPNetwork;

namespace SGV.Api.Infrastructure.ReverseProxy;

/// <summary>
/// Registro y uso del soporte de reverse proxy. Es código compartido entre
/// SGV.Api y SGV.Web: el fichero se linkea en el proyecto web (ver
/// <c>SGV.Web.csproj</c>), igual que <c>HealthCheckResponseWriter</c>.
/// </summary>
public static class ReverseProxyExtensions
{
    /// <summary>
    /// Registra la configuración de reverse proxy y el mapeo de
    /// <see cref="ForwardedHeadersOptions"/>. La lista de proxies de confianza
    /// se valida al arrancar: una IP o un CIDR mal formado aborta el host con
    /// un mensaje explícito en vez de ignorar los encabezados en silencio.
    /// </summary>
    public static IServiceCollection AddSgvReverseProxy(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<ReverseProxyOptions>()
            .BindConfiguration(ReverseProxyOptions.SectionName)
            .Validate(
                static options => options.KnownProxies.All(static value => IPAddress.TryParse(value, out _)),
                "ReverseProxy:KnownProxies debe contener direcciones IP válidas.")
            .Validate(
                static options => options.KnownNetworks.All(static value => IPNetwork.TryParse(value, out _)),
                "ReverseProxy:KnownNetworks debe contener redes CIDR válidas (ej. 172.16.0.0/12).")
            .ValidateOnStart();

        services
            .AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ReverseProxyOptions>>((forwarded, reverseProxy) =>
            {
                // Sólo For y Proto: el Host ya lo reenvía el proxy con el
                // dominio público y no hay que aceptar un host inyectado.
                forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                // Un solo salto de proxy (el túnel) delante de la aplicación.
                forwarded.ForwardLimit = 1;

                // La lista de confianza es EXACTAMENTE la configurada. El
                // framework viene con loopback de confianza por defecto; se
                // limpia para que "confiable" signifique "confiable según el
                // operador" y no "cualquier proceso local".
                forwarded.KnownProxies.Clear();
                forwarded.KnownIPNetworks.Clear();

                foreach (var proxy in reverseProxy.Value.KnownProxies)
                {
                    forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
                }

                foreach (var network in reverseProxy.Value.KnownNetworks)
                {
                    forwarded.KnownIPNetworks.Add(IPNetwork.Parse(network));
                }
            });

        return services;
    }

    /// <summary>
    /// Habilita el procesamiento de los encabezados <c>X-Forwarded-*</c>.
    /// Debe invocarse como <em>primer</em> middleware del pipeline: el
    /// middleware de rate limiting y el de redirección HTTPS consultan el
    /// esquema y la IP de conexión, y los leen antes de que otro middleware
    /// pueda corregirlos.
    /// </summary>
    public static IApplicationBuilder UseSgvReverseProxy(this IApplicationBuilder app)
    {
        var options = app.ApplicationServices.GetRequiredService<IOptions<ReverseProxyOptions>>().Value;
        var logger = app.ApplicationServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("SGV.ReverseProxy");

        if (!options.Enabled)
        {
            logger.LogInformation(
                "Reverse proxy: DESHABILITADO. Los encabezados X-Forwarded-* se ignoran. " +
                "Si la aplicación corre detrás de un proxy TLS, habilitá " +
                "{Section}:Enabled con la lista de proxies de confianza.",
                ReverseProxyOptions.SectionName);
            return app;
        }

        logger.LogInformation(
            "Reverse proxy: HABILITADO. Proxies de confianza: {Proxies} | Redes de confianza: {Networks}.",
            options.KnownProxies.Length,
            options.KnownNetworks.Length);

        return app.UseForwardedHeaders();
    }
}
