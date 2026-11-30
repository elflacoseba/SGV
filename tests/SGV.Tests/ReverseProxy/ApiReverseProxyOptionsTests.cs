using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

// .NET 10 marca Microsoft.AspNetCore.HttpOverrides.IPNetwork como obsoleto en
// favor de System.Net.IPNetwork, que es el tipo de KnownIPNetworks.
using IPNetwork = System.Net.IPNetwork;

namespace SGV.Tests.ReverseProxy;

/// <summary>
/// Comportamiento del soporte de reverse proxy en SGV.Api.
///
/// La API corre detrás del mismo proxy TLS que el shell web (Cloudflare
/// Tunnel del NASFLACO). Dos cosas dependen de que el proxy sea reconocido:
/// </para>
/// <list type="bullet">
/// <item>el rate limiting particionado por IP: sin el IP real del cliente,
/// todas las peticiones del túnel caen en el mismo bucket y las cuotas
/// anónimas (olvidé-mi-contraseña, reset, setup) pasan a ser globales;</item>
/// <item>el esquema y el host con los que la API describe sus propios
/// errores y redirecciones.</item>
/// </list>
/// <para>
/// La lista de confianza es explícita: sólo se procesan los encabezados
/// <c>X-Forwarded-*</c> que llegan desde una IP o una red configurada. Un
/// cliente que alcance el puerto publicado directamente no puede inyectar su
/// IP para evadir el rate limiting.
/// </para>
/// </summary>
public sealed class ApiReverseProxyOptionsTests
{
    private const string JwtSigningKeyConfigKey = "Jwt:SigningKey";
    private const string ConnectionStringConfigKey = "ConnectionStrings:SgvDatabase";
    private const string DevValidSigningKey = "0123456789abcdef0123456789abcdef";
    private const string DevValidConnectionString = "Server=localhost;Database=sgv_test;Uid=root;Connection Timeout=5;";
    private const string TrustedProxy = "192.168.0.216";
    private const string TrustedNetwork = "172.16.0.0/12";

    [Fact]
    public async Task LaListaDeConfianzaSeMapeaAlHost()
    {
        await using var factory = CreateFactory(extraSettings: new Dictionary<string, string?>
        {
            ["ReverseProxy:Enabled"] = "true",
            [$"ReverseProxy:KnownProxies:0"] = TrustedProxy,
            [$"ReverseProxy:KnownNetworks:0"] = TrustedNetwork,
        });

        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();

        var options = scope.ServiceProvider
            .GetRequiredService<IOptions<ForwardedHeadersOptions>>()
            .Value;

        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, options.ForwardedHeaders);
        Assert.Equal(1, options.ForwardLimit);
        Assert.Contains(options.KnownProxies, proxy => proxy.Equals(IPAddress.Parse(TrustedProxy)));
        Assert.Contains(options.KnownIPNetworks, network => network.Equals(IPNetwork.Parse(TrustedNetwork)));
    }

    [Fact]
    public async Task SinConfiguracionDeConfianza_NoHayProxiesNiRedes()
    {
        await using var factory = CreateFactory(extraSettings: new Dictionary<string, string?>
        {
            ["ReverseProxy:Enabled"] = "false",
        });

        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();

        var options = scope.ServiceProvider
            .GetRequiredService<IOptions<ForwardedHeadersOptions>>()
            .Value;

        Assert.Empty(options.KnownProxies);
        Assert.Empty(options.KnownIPNetworks);
    }

    [Fact]
    public async Task CidrInvalido_ElHostNoArranca()
    {
        await using var factory = CreateFactory(extraSettings: new Dictionary<string, string?>
        {
            ["ReverseProxy:Enabled"] = "true",
            ["ReverseProxy:KnownNetworks:0"] = "no-es-un-cidr",
        });

        // La validación es fail-loud: una lista de confianza mal escrita tiene
        // que abortar el arranque, no dejar los encabezados sin procesar en
        // silencio (que es el síntoma silencioso más caro).
        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }

    private static WebApplicationFactory<SGV.Api.Program> CreateFactory(
        Dictionary<string, string?> extraSettings)
    {
        var settings = new Dictionary<string, string?>
        {
            [JwtSigningKeyConfigKey] = DevValidSigningKey,
            [ConnectionStringConfigKey] = DevValidConnectionString,
            ["Smtp:FromAddress"] = "no-reply@sgv.local",
            ["Smtp:FromName"] = "SGV",
            ["Smtp:WebBaseUrl"] = "https://sgv.example.com",
            ["AllowedOrigins:0"] = "https://app.example.com",
        };

        foreach (var (key, value) in extraSettings)
        {
            settings[key] = value;
        }

        return new WebApplicationFactory<SGV.Api.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");

                // UseSetting y no ConfigureAppConfiguration: la API lee la
                // connection string en la PRIMERA línea de Program.cs, antes
                // de que el host se construya, así que la configuración
                // diferida no llegaría a tiempo.
                foreach (var (key, value) in settings)
                {
                    builder.UseSetting(key, value);
                }
            });
    }
}
