using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SGV.Tests.Web.Common;
using Xunit;

namespace SGV.Tests.ReverseProxy;

/// <summary>
/// Comportamiento del shell web detrás de un proxy TLS.
///
/// El síntoma observable que protege este test es el login: las URLs
/// absolutas que emite la Web (el <c>Location</c> de la redirección al sign-in)
/// se arman con el esquema de la petición. Si el proxy no es reconocido, la
/// Web cree que la petición llegó por <c>http://</c> y emite
/// <c>Location: http://...</c>; como la cookie de sesión y la de antiforgery
/// son <c>Secure</c>, ese salto a <c>http://</c> las deja sin enviar y el
/// login queda inutilizable.
/// </summary>
public sealed class WebReverseProxyForwardedHeadersTests
{
    private const string WebBaseUrlConfigKey = "SgvApi:BaseUrl";
    private const string DevWebBaseUrl = "https://api.example.com";

    [Fact]
    public async Task ConProxyDeConfianza_LaRedireccionUsaElEsquemaAnunciadoPorElProxy()
    {
        await using var factory = CreateFactory(enabled: true, knownProxies: ["127.0.0.1"]);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("https://", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task SinProxyDeConfianza_LaRedireccionConservaElEsquemaHttp()
    {
        await using var factory = CreateFactory(enabled: true, knownProxies: ["10.9.9.9"]);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("http://", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Deshabilitado_LaRedireccionConservaElEsquemaHttp()
    {
        await using var factory = CreateFactory(enabled: false, knownProxies: ["127.0.0.1"]);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("http://", response.Headers.Location!.ToString());
    }

    private static WebApplicationFactory<SGV.Web.Program> CreateFactory(
        bool enabled,
        string[] knownProxies)
    {
        var settings = new Dictionary<string, string?>
        {
            [WebBaseUrlConfigKey] = DevWebBaseUrl,
            ["Jwt:SigningKey"] = AdminJwtTestHelper.SigningKey,
            ["ReverseProxy:Enabled"] = enabled ? "true" : "false",
        };

        if (knownProxies.Length > 0)
        {
            settings["ReverseProxy:KnownProxies:0"] = knownProxies[0];
        }

        return new WebApplicationFactory<SGV.Web.Program>()
            .WithWebHostBuilder(builder => builder
                .UseEnvironment("Production")
                .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings))
                .ConfigureTestServices(services => services
                    .AddSingleton<IStartupFilter>(new PeerAddressStartupFilter(IPAddress.Loopback))));
    }

    /// <summary>
    /// Con TestServer la IP remota viene vacía, así que el middleware de
    /// reverse proxy descartaría siempre los encabezados. Este filtro fija el
    /// peer antes del pipeline para poder exercise el camino de confianza.
    /// </summary>
    private sealed class PeerAddressStartupFilter(IPAddress peerAddress) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = peerAddress;
                await nextMiddleware();
            });

            next(app);
        };
    }
}
