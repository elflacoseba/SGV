using System.Net;

namespace SGV.Api.Infrastructure.ReverseProxy;

/// <summary>
/// Configuración del soporte de reverse proxy (encabezados <c>X-Forwarded-For</c>
/// y <c>X-Forwarded-Proto</c>) que SGV.Api y SGV.Web necesitan cuando corren
/// detrás de un proxy TLS (por ejemplo, el Cloudflare Tunnel del NASFLACO).
/// </summary>
/// <remarks>
/// <para>
/// El proxy termina el TLS y reenvía la petición por HTTP plano. Sin procesar
/// los encabezados <c>X-Forwarded-*</c>, la aplicación cree que la petición
/// llegó por <c>http</c> y que el cliente es el propio proxy. Consecuencias
/// observables:
/// </para>
/// <list type="bullet">
/// <item>Las URLs absolutas que genera la aplicación (por ejemplo, el
/// <c>Location</c> de una redirección de la Razor Page) se emiten con esquema
/// <c>http</c>. La cookie de sesión y la de antiforgery son <c>Secure</c>, así
/// que el salto a <c>http://</c> las deja sin enviar y el login falla.</item>
/// <item>En la API, el rate limiting particionado por IP colapsa a un único
/// bucket compartido por todo el tráfico del túnel: las cuotas anónimas
/// (olvidé-mi-contraseña, reset, setup) pasarían a ser globales.</item>
/// </list>
/// <para>
/// La lista de proxies de confianza es explícita: sólo se procesan los
/// encabezados que llegan desde una IP o una red configurada. Un cliente que
/// se conecte directamente al puerto publicado no puede inyectar
/// <c>X-Forwarded-For</c> para evadir el rate limiting por IP.
/// </para>
/// </remarks>
public sealed class ReverseProxyOptions
{
    /// <summary>Sección de configuración que bindea esta clase.</summary>
    public const string SectionName = "ReverseProxy";

    /// <summary>
    /// Activa el procesamiento de los encabezados <c>X-Forwarded-*</c>.
    /// Por defecto está desactivado: en desarrollo no hay proxy y activarlo no
    /// aporta nada.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Direcciones IP exactas de proxies de confianza (por ejemplo, la IP del
    /// host cuando el túnel corre como proceso nativo del sistema).
    /// </summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>
    /// Redes CIDR de proxies de confianza (por ejemplo, <c>172.16.0.0/12</c>
    /// para los bridges de Docker por los que entra el tráfico del túnel).
    /// </summary>
    public string[] KnownNetworks { get; set; } = [];
}
