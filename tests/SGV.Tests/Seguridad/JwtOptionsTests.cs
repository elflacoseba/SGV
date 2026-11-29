using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace SGV.Tests.Seguridad;

/// <summary>
/// Fail-loud tests for <see cref="SGV.Contracts.Seguridad.JwtOptions.SigningKey"/>.
///
/// The validator wired in <c>SGV.Api/Program.cs</c> must:
/// <list type="bullet">
/// <item>reject an absent or blank <c>Jwt:SigningKey</c> at host build time;</item>
/// <item>reject a key whose UTF-8 byte length is &lt; 32;</item>
/// <item>accept the dev placeholder that each environment supplies
/// (<c>appsettings.Development.json</c> locally, environment variables in CI).</item>
/// </list>
///
/// Tests rely on <see cref="Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory{TEntryPoint}"/>
/// to trigger <c>ValidateOnStart</c>: <c>CreateClient()</c> builds the host and surfaces any
/// <see cref="OptionsValidationException"/> to the caller.
/// </summary>
public sealed class JwtOptionsTests
{
    private const string SigningKeyConfigKey = "Jwt:SigningKey";

    [Fact]
    public async Task HostBuild_SinSigningKey_LanzaOptionsValidationException()
    {
        await using var factory = new WebApplicationFactory<SGV.Api.Program>()
            .WithWebHostBuilder(builder => builder
                .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
                    new Dictionary<string, string?> { [SigningKeyConfigKey] = string.Empty })));

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains(SigningKeyConfigKey, ex.Message);
    }

    [Fact]
    public async Task HostBuild_SigningKeyCorto_LanzaOptionsValidationException()
    {
        await using var factory = new WebApplicationFactory<SGV.Api.Program>()
            .WithWebHostBuilder(builder => builder
                .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
                    new Dictionary<string, string?> { [SigningKeyConfigKey] = "short-key" })));

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("32 UTF-8 bytes", ex.Message);
    }

    [Fact]
    public async Task HostBuild_SigningKey31Bytes_Lanza()
    {
        // 31 ASCII chars — UTF-8 byte count == 31, must fail the >= 32 validator.
        var clave31Bytes = new string('a', 31);

        await using var factory = new WebApplicationFactory<SGV.Api.Program>()
            .WithWebHostBuilder(builder => builder
                .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
                    new Dictionary<string, string?> { [SigningKeyConfigKey] = clave31Bytes })));

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("32 UTF-8 bytes", ex.Message);
    }

    [Fact]
    public async Task HostBuild_SigningKey32Bytes_Arranca()
    {
        // 32 ASCII chars — UTF-8 byte count == 32, must pass the >= 32 validator.
        var clave32Bytes = new string('b', 32);

        await using var factory = new WebApplicationFactory<SGV.Api.Program>()
            .WithWebHostBuilder(builder => builder
                .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
                    new Dictionary<string, string?> { [SigningKeyConfigKey] = clave32Bytes })));

        using var client = factory.CreateClient();
        Assert.NotNull(client);
    }

    /// <summary>
    /// Smoke guard: the host must build when the environment supplies the mandatory
    /// settings (<c>Jwt:SigningKey</c>, <c>ConnectionStrings:SgvDatabase</c> and the
    /// <c>Smtp</c> trio). Locally they come from <c>appsettings.Development.json</c>
    /// (archivo local, no versionado) or from user-secrets; in CI they come from
    /// environment variables.
    /// </summary>
    [Fact]
    public async Task HostBuild_PlaceholderDev_Arranca()
    {
        await using var factory = new WebApplicationFactory<SGV.Api.Program>();
        using var client = factory.CreateClient();

        Assert.NotNull(client);
    }

    /// <summary>
    /// Structural guard for the versioned reference file <c>src/SGV.Api/appsettings.json</c>:
    /// it must document every configuration parameter the API reads and must NOT carry
    /// real values (the mandatory keys are declared with an empty value).
    /// </summary>
    [Fact]
    public void appsettings_Reference_Versionado_DocumentaTodasLasClaves_SinValores()
    {
        var repoRoot = LocateRepoRoot();
        var path = Path.Combine(repoRoot, "src", "SGV.Api", "appsettings.json");
        Assert.True(File.Exists(path), $"Expected the versioned reference settings at {path}");

        var raw = File.ReadAllText(path);

        // Every parameter read by the API must be documented in the reference file.
        string[] clavesDocumentadas =
        [
            "SgvDatabase",          // ConnectionStrings:SgvDatabase
            "ServerVersion",        // MySql:ServerVersion
            "Issuer",               // Jwt:Issuer
            "Audience",             // Jwt:Audience
            "SigningKey",           // Jwt:SigningKey
            "TokenLifetimeMinutes", // Jwt:TokenLifetimeMinutes
            "RefreshTokenLifetimeDays",
            "RateLimitPermitLimit",
            "RateLimitWindowMinutes",
            "Mode",                 // Smtp:Mode
            "Host",                 // Smtp:Host
            "Port",                 // Smtp:Port
            "EnableSsl",            // Smtp:EnableSsl
            "UserName",             // Smtp:UserName
            "Password",             // Smtp:Password
            "FromAddress",          // Smtp:FromAddress
            "FromName",             // Smtp:FromName
            "WebBaseUrl",           // Smtp:WebBaseUrl
            "AllowedOrigins",
            "LogLevel",
            "AllowedHosts"
        ];

        foreach (var clave in clavesDocumentadas)
        {
            Assert.Contains(clave, raw, StringComparison.Ordinal);
        }

        // The mandatory keys are declared with an empty value: no secrets in git.
        using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        Assert.Equal(
            string.Empty,
            doc.RootElement.GetProperty("ConnectionStrings").GetProperty("SgvDatabase").GetString());
        Assert.Equal(
            string.Empty,
            doc.RootElement.GetProperty("Jwt").GetProperty("SigningKey").GetString());
        Assert.Equal(
            string.Empty,
            doc.RootElement.GetProperty("Smtp").GetProperty("FromAddress").GetString());
        Assert.Equal(
            string.Empty,
            doc.RootElement.GetProperty("Smtp").GetProperty("FromName").GetString());
        Assert.Equal(
            string.Empty,
            doc.RootElement.GetProperty("Smtp").GetProperty("WebBaseUrl").GetString());

        // AllowedOrigins is declared (empty) so the section exists but fails loud
        // outside Development until the real origins are provided.
        var allowedOrigins = doc.RootElement.GetProperty("AllowedOrigins");
        Assert.Equal(JsonValueKind.Array, allowedOrigins.ValueKind);
        Assert.Empty(allowedOrigins.EnumerateArray());
    }

    /// <summary>
    /// Structural guard for the LOCAL dev file: <c>appsettings.Development.json</c> is not
    /// versioned (it stays on each developer's machine), so this guard only runs when the
    /// file is present. When it exists, its placeholder must be recognisable
    /// (&gt;=32 bytes UTF-8) so a fresh <c>dotnet run</c> works out of the box.
    /// </summary>
    [Fact]
    public void appsettings_Development_Local_Tiene_Placeholder_Valido_MayorIgual32Bytes()
    {
        var repoRoot = LocateRepoRoot();
        var path = Path.Combine(repoRoot, "src", "SGV.Api", "appsettings.Development.json");

        // Archivo local: si no existe (checkout limpio, CI, otro contributor), no hay nada que guardar.
        if (!File.Exists(path))
        {
            return;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var signingKey = doc.RootElement
            .GetProperty("Jwt")
            .GetProperty("SigningKey")
            .GetString();

        Assert.False(string.IsNullOrWhiteSpace(signingKey));
        Assert.True(
            Encoding.UTF8.GetByteCount(signingKey!) >= 32,
            "Placeholder Jwt:SigningKey must be >=32 UTF-8 bytes to satisfy the validator");
    }

    private static string LocateRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SGV.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
