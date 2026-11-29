using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Web;
using SGV.Contracts.Comun;
using SGV.Contracts.Organizacion.Comandos;
using SGV.Contracts.Organizacion.Consultas.Dtos;
using SGV.Tests.Web.Collections;
using SGV.Web.Integration.Organizacion;
using Xunit;
using CargoListQuery = SGV.Web.Integration.Organizacion.CargoListQuery;

namespace SGV.Tests.Web.Cargo;

/// <summary>
/// Tests del módulo web de Cargos para PR 2: listado activo, baja lógica
/// confirmada y harness JS de <c>cargos-index.js</c>. Cubre los escenarios
/// "Cuando carga inicial", "Sin resultados", "Falla la consulta", "Confirmación
/// cancelada/confirmada" y "Baja exitosa/con conflicto".
/// </summary>
[Collection("WebIntegration")]
public sealed class CargoIndexPageTests
{
    private readonly WebIntegrationFixture _fixture;

    public CargoIndexPageTests(WebIntegrationFixture fixture) => _fixture = fixture;

    // ──────────────────────────────────────────────
    // Task 2.1: carga inicial con tabla de cargos activos
    // ──────────────────────────────────────────────

    [Fact]
    public async Task Get_Index_WhenAuthenticated_RendersActiveCargosTable()
    {
        var first = CargoWebTestFixture.BuildCargoDto("C-001", "Analista", "Descripción A", "Junior");
        var second = CargoWebTestFixture.BuildCargoDto("C-002", "Líder de Proyecto", null, "Senior");
        var apiClient = FakeCargoApiClient.WithCargoList(first, second);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var response = await lease.Client.GetAsync("/organizacion/cargos");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cargos", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Listado de cargos activos", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(first.Codigo, content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(first.Nombre, content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Junior", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(second.Codigo, content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(second.Nombre, content, StringComparison.OrdinalIgnoreCase);

        // Las filas deben exponer las acciones Detalle, Editar y Eliminar
        Assert.Contains($"/organizacion/cargos/detalles/{first.Id}", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"/organizacion/cargos/editar/{first.Id}", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data-bs-title=\"Editar\"", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data-cargo-delete-form", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data-cargo-delete-button", content, StringComparison.OrdinalIgnoreCase);

        // En vista activas: no se exponen acciones de eliminadas. La entrada
        // "Habilidades" en el sidenav sí está visible (PR 3A la agregó), pero
        // NO debe aparecer como contenido de la grilla de cargos.
        Assert.DoesNotContain("data-cargo-reactivate-button", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Listado de cargos eliminados", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-cargo-reactivate-form", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-habilidad-delete-form", content, StringComparison.OrdinalIgnoreCase);

        // Después del refactor a server-side, el page model invoca QueryAsync
        // en vez de GetAllAsync. Mantener ambos checks permite asegurar el corte.
        Assert.Empty(apiClient.GetAllCalls);
        Assert.NotEmpty(apiClient.QueryCalls);
    }

    // ──────────────────────────────────────────────
    // Task 2.2: listado sin resultados activos
    // ──────────────────────────────────────────────

    [Fact]
    public async Task Get_Index_WhenSearchHasNoResults_ShowsEmptyState()
    {
        var apiClient = FakeCargoApiClient.WithCargoList();

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var response = await lease.Client.GetAsync("/organizacion/cargos?search=zzz");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("No se encontraron cargos", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-cargo-delete-button", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name=\"search\"", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("value=\"zzz\"", content, StringComparison.OrdinalIgnoreCase);

        Assert.Empty(apiClient.GetAllCalls);
        Assert.NotEmpty(apiClient.QueryCalls);
    }

    // ──────────────────────────────────────────────
    // Task 2.3: fallo en la consulta del listado
    // ──────────────────────────────────────────────

    [Fact]
    public async Task Get_Index_WhenQueryFails_ShowsVisibleError()
    {
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.QueryException = new HttpRequestException("boom");

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var response = await lease.Client.GetAsync("/organizacion/cargos");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("No se pudo cargar el listado", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name=\"search\"", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Buscar", content, StringComparison.OrdinalIgnoreCase);
    }

    // ──────────────────────────────────────────────
    // T1.1 + T1.2 (cargos-navegacion-habilidades): CTA Habilidades en Index activo
    // ──────────────────────────────────────────────

    [Fact]
    public async Task Get_Index_ActiveRow_ExposesHabilidadesCtaWithAriaLabelAndHref()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("HAB-001", "Cargo Con Habilidades", "Desc", "Senior");
        var apiClient = FakeCargoApiClient.WithCargoList(cargo);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var response = await lease.Client.GetAsync("/organizacion/cargos");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // La fila activa MUST exponer un <a> con aria-label específico y
        // href al detalle de Habilidades del cargo. Req 6 escenario
        // "Fila activa expone enlace a habilidades".
        Assert.Contains(
            $"aria-label=\"Gestionar habilidades de {cargo.Nombre}\"",
            content,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            $"href=\"/organizacion/cargos/{cargo.Id}/habilidades\"",
            content,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_Index_EliminadasView_DoesNotExposeHabilidadesCta()
    {
        var eliminado = CargoWebTestFixture.BuildCargoDto("HAB-DEL", "Cargo Eliminado", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.QueryHandler = q => new PagedResult<CargoDto>(
            q.Status == "eliminadas" ? [eliminado] : [],
            q.Status == "eliminadas" ? 1 : 0,
            q.Page,
            q.PageSize);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var response = await lease.Client.GetAsync("/organizacion/cargos?status=eliminadas");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Req 6 escenario "Vista eliminadas no expone enlace a habilidades":
        // ninguna fila del segmento eliminado debe enlazar a Habilidades.
        Assert.DoesNotContain(
            "Gestionar habilidades de",
            content,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            $"/organizacion/cargos/{eliminado.Id}/habilidades",
            content,
            StringComparison.OrdinalIgnoreCase);
    }

    // ──────────────────────────────────────────────
    // Task 2.4: harness de cargos-index.js (SweetAlert2)
    // ──────────────────────────────────────────────

    [Fact]
    public async Task DeleteConfirmationScript_WhenCancelled_DoesNotSubmitForm()
    {
        var result = await ExecuteDeleteConfirmationScriptAsync(false);

        Assert.Equal(0, result.SubmitCount);
        Assert.True(result.PreventDefaultCalled);
        Assert.True(result.ShowCancelButton);
        Assert.Equal("Cancelar", result.CancelButtonText);
        Assert.True(result.ReverseButtons);
    }

    [Fact]
    public async Task DeleteConfirmationScript_WhenConfirmed_SubmitsFormOnce()
    {
        var result = await ExecuteDeleteConfirmationScriptAsync(true);

        Assert.Equal(1, result.SubmitCount);
        Assert.True(result.PreventDefaultCalled);
        Assert.Equal("Sí, eliminar", result.ConfirmButtonText);
    }

    [Fact]
    public async Task ReactivateConfirmationScript_WhenCancelled_DoesNotSubmitForm()
    {
        var result = await ExecuteReactivateConfirmationScriptAsync(false);

        Assert.Equal(0, result.SubmitCount);
        Assert.True(result.PreventDefaultCalled);
        Assert.True(result.ShowCancelButton);
        Assert.Equal("Cancelar", result.CancelButtonText);
        Assert.True(result.ReverseButtons);
        Assert.Equal("question", result.Icon);
    }

    [Fact]
    public async Task ReactivateConfirmationScript_WhenConfirmed_SubmitsFormOnce()
    {
        var result = await ExecuteReactivateConfirmationScriptAsync(true);

        Assert.Equal(1, result.SubmitCount);
        Assert.True(result.PreventDefaultCalled);
        Assert.Equal("Sí, reactivar", result.ConfirmButtonText);
        Assert.Equal("¿Reactivar cargo?", result.Title);
    }

    // ──────────────────────────────────────────────
    // Task 2.5: POST ?handler=Delete — éxito y conflicto
    // ──────────────────────────────────────────────

    [Fact]
    public async Task Post_Delete_WhenSuccessful_RedirectsPreservingFiltersAndRefreshRemovesRow()
    {
        var toDelete = CargoWebTestFixture.BuildCargoDto("DEL-01", "Analista Senior", "Desc", "Junior");
        var remaining = CargoWebTestFixture.BuildCargoDto("DEL-02", "Analista Junior", null, "Senior");
        var apiClient = FakeCargoApiClient.WithCargoList(toDelete, remaining);
        apiClient.DeleteResult = new CargoDeleteResult(true, HttpStatusCode.NoContent, null, null);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos?p=1&search=ana&sort=nombre_desc");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = toDelete.Id.ToString(),
            ["page"] = "1",
            ["search"] = "ana",
            ["sort"] = "nombre_desc"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(toDelete.Id, Assert.Single(apiClient.DeleteCalls));

        // Tras el borrado se vuelve al listado preservando filtros/sort
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.Contains("search=ana", location, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sort=nombre_desc", location, StringComparison.OrdinalIgnoreCase);

        // Al refrescar el listado, el cargo eliminado ya no aparece pero el otro sigue visible
        var refreshed = await lease.Client.GetAsync(response.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Contains("se eliminó correctamente", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Analista Senior", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Analista Junior", refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_Delete_WhenConflict_ShowsFeedbackAndKeepsRowVisible()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("CONF-01", "Cargo con Puestos", "Desc", "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList(cargo);
        apiClient.DeleteResult = new CargoDeleteResult(
            Succeeded: false,
            StatusCode: HttpStatusCode.Conflict,
            Code: "CargoConPuestosActivos",
            Message: "El cargo tiene puestos activos asociados.",
            Categoria: ErrorCategoria.Conflict);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos?search=c&sort=codigo_asc");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1",
            ["search"] = "c",
            ["sort"] = "codigo_asc"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.Contains("search=c", location, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sort=codigo_asc", location, StringComparison.OrdinalIgnoreCase);

        var refreshed = await lease.Client.GetAsync(response.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Contains("No se pudo eliminar el cargo", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("El cargo tiene puestos activos asociados.", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(cargo.Nombre, refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_Delete_WhenNotFound_ShowsFeedbackAndKeepsRowVisible()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("NF-01", "Cargo a Borrar", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList(cargo);
        apiClient.DeleteResult = new CargoDeleteResult(
            Succeeded: false,
            StatusCode: HttpStatusCode.NotFound,
            Code: "CargoNoEncontrado",
            Message: "El cargo no existe.");

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var refreshed = await lease.Client.GetAsync(response.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Contains("El recurso ya no está disponible.", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(cargo.Nombre, refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    // ──────────────────────────────────────────────
    // T-006: segmento activas/eliminadas + reactivate + TempData
    // ──────────────────────────────────────────────

    [Fact]
    public async Task Get_Index_Default_MuestraVistaActivas()
    {
        var apiClient = FakeCargoApiClient.WithCargoList();

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var response = await lease.Client.GetAsync("/organizacion/cargos");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Listado de cargos activos", content, StringComparison.OrdinalIgnoreCase);

        // El query inicial debe usar segmento activas (Status == null)
        var query = Assert.Single(apiClient.QueryCalls);
        Assert.Null(query.Status);
    }

    [Fact]
    public async Task Get_Index_StatusEliminadas_MuestraToggleActivoEnEliminadas()
    {
        var eliminado = CargoWebTestFixture.BuildCargoDto("DEL-001", "Eliminado", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.QueryHandler = q => new PagedResult<CargoDto>(
            q.Status == "eliminadas" ? [eliminado] : [],
            q.Status == "eliminadas" ? 1 : 0,
            q.Page,
            q.PageSize);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var response = await lease.Client.GetAsync("/organizacion/cargos?status=eliminadas");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Listado de cargos eliminados", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DEL-001", content, StringComparison.OrdinalIgnoreCase);

        // El query debe llevar status=eliminadas
        var query = Assert.Single(apiClient.QueryCalls);
        Assert.Equal("eliminadas", query.Status);
    }

    [Fact]
    public async Task Get_Index_SinStatus_CaeA_Activas()
    {
        var apiClient = FakeCargoApiClient.WithCargoList();

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        await lease.Client.GetAsync("/organizacion/cargos?status=archivo");

        var query = Assert.Single(apiClient.QueryCalls);
        Assert.Null(query.Status);
    }

    [Fact]
    public async Task Post_Reactivate_Exito_RedirigeAActivas()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("REACT-01", "A Reactivar", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.ReactivateResult = CargoCommandResult.Success(
            new CargoDto(cargo.Id, cargo.Codigo, cargo.Nombre, cargo.Descripcion, cargo.NivelId, cargo.NivelNombre));

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos?status=eliminadas&search=react&sort=nombre_asc");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Reactivate", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1",
            ["search"] = "react",
            ["sort"] = "nombre_asc",
            ["status"] = "eliminadas"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(cargo.Id, Assert.Single(apiClient.ReactivateCalls));

        // Tras reactivar con éxito, redirect debe ir a activas (sin status=eliminadas)
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.DoesNotContain("status=eliminadas", location, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("search=react", location, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sort=nombre_asc", location, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_Reactivate_Falla_ConservaSegmentoEliminadas()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("CONF-REACT-01", "Conflicto React", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.ReactivateResult = CargoCommandResult.Failure(
            new CargoError(CargoErrorType.Conflict, "CodigoDuplicado",
                "Ya existe un cargo activo con el mismo código."));

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos?status=eliminadas");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Reactivate", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1",
            ["status"] = "eliminadas"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(cargo.Id, Assert.Single(apiClient.ReactivateCalls));

        // Tras fallo, redirect debe permanecer en eliminadas
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.Contains("status=eliminadas", location, StringComparison.OrdinalIgnoreCase);

        var refreshed = await lease.Client.GetAsync(response.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Contains("No se pudo reactivar el cargo", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CodigoDuplicado", refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_Delete_AlmacenaLastDeletedId_PermiteReactivarEnBanner()
    {
        // REQ-CW-06: tras una baja lógica exitosa desde el listado, el
        // banner de feedback debe mostrar un botón "Reactivar" que
        // ejecute ?handler=Reactivate con el id del último cargo eliminado.
        // El CTA se persiste vía TempData["LastDeletedId"] y solo se
        // muestra cuando el segmento actual es Activas.
        var toDelete = CargoWebTestFixture.BuildCargoDto("BANNER-01", "Para Eliminar", null, "Junior");
        var remaining = CargoWebTestFixture.BuildCargoDto("BANNER-02", "Quedan Cargos", null, "Senior");
        var apiClient = FakeCargoApiClient.WithCargoList(toDelete, remaining);
        apiClient.DeleteResult = new CargoDeleteResult(true, HttpStatusCode.NoContent, null, null);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos?p=1&search=ban&sort=nombre_asc");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var deleteResponse = await lease.Client.PostAsync("/organizacion/cargos?handler=Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = toDelete.Id.ToString(),
            ["page"] = "1",
            ["search"] = "ban",
            ["sort"] = "nombre_asc"
        }));

        Assert.Equal(HttpStatusCode.Redirect, deleteResponse.StatusCode);
        Assert.Equal(toDelete.Id, Assert.Single(apiClient.DeleteCalls));

        var refreshed = await lease.Client.GetAsync(deleteResponse.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Contains("se eliminó correctamente", refreshedContent, StringComparison.OrdinalIgnoreCase);

        // El banner debe contener el botón Reactivar apuntando a
        // ?handler=Reactivate con el id del cargo eliminado.
        Assert.Contains("formaction=\"?handler=Reactivate\"", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"value=\"{toDelete.Id}\"", refreshedContent, StringComparison.OrdinalIgnoreCase);

        // El botón debe preservar el contexto: page, search, sort, status.
        Assert.Contains("value=\"ban\"", refreshedContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("value=\"nombre_asc\"", refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_Index_WhenAuthenticatedWithoutAdminRole_HidesAdminActions()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("C-001", "Analista", "Descripción A", "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList(cargo);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var response = await lease.Client.GetAsync("/organizacion/cargos");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"/organizacion/cargos/detalles/{cargo.Id}", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Crear cargo", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/organizacion/cargos/{cargo.Id}/habilidades", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/organizacion/cargos/editar/{cargo.Id}", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-cargo-delete-form", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_Index_WhenDeletedViewAndAuthenticatedWithoutAdminRole_HidesReactivateAction()
    {
        var eliminado = CargoWebTestFixture.BuildCargoDto("DEL-001", "Eliminado", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.QueryHandler = q => new PagedResult<CargoDto>(
            q.Status == "eliminadas" ? [eliminado] : [],
            q.Status == "eliminadas" ? 1 : 0,
            q.Page,
            q.PageSize);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var response = await lease.Client.GetAsync("/organizacion/cargos?status=eliminadas");
        var content = HttpUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("Crear cargo", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-cargo-reactivate-form", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_Delete_WhenAuthenticatedWithoutAdminRole_RedirectsToAccessDenied()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("DENY-DEL", "Sin permisos", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList(cargo);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/error/403", response.Headers.Location?.OriginalString, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(apiClient.DeleteCalls);
    }

    [Fact]
    public async Task Post_Reactivate_WhenAuthenticatedWithoutAdminRole_RedirectsToAccessDenied()
    {
        var cargo = CargoWebTestFixture.BuildCargoDto("DENY-REACT", "Sin permisos", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList(cargo);

        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var response = await lease.Client.PostAsync("/organizacion/cargos?handler=Reactivate", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1"
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/error/403", response.Headers.Location?.OriginalString, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(apiClient.ReactivateCalls);
    }

    [Fact]
    public async Task Post_Delete_CuandoSegmentoEsEliminadas_NoMuestraCtaReactivar()
    {
        // REQ-CW-06 MUST NOT: cuando el usuario está en la vista Eliminadas,
        // el CTA de reactivación rápida del banner NO debe aparecer (el
        // banner sigue mostrando el feedback, pero sin el botón Reactivar).
        var toDelete = CargoWebTestFixture.BuildCargoDto("NOSHOW-01", "Eliminar Sin CTA", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList(toDelete);
        apiClient.DeleteResult = new CargoDeleteResult(true, HttpStatusCode.NoContent, null, null);

        // El handler POST Delete requiere rol admin (Issue #115). Antes este
        // test usaba CreateAuthenticatedClientAsync y se silenciaba porque el
        // gate Forbid() redirigía a /error/403, donde trivialmente no aparece
        // el texto ">Reactivar</button>". Subimos a admin para ejercitar el
        // camino real del POST.
        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        var getResponse = await lease.Client.GetAsync("/organizacion/cargos?status=eliminadas");
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(getResponse);

        var deleteResponse = await lease.Client.PostAsync("/organizacion/cargos?handler=Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = toDelete.Id.ToString(),
            ["page"] = "1",
            ["status"] = "eliminadas"
        }));

        Assert.Equal(HttpStatusCode.Redirect, deleteResponse.StatusCode);

        // Tras la baja, el redirect debe llevar al usuario de vuelta a
        // Eliminadas (la baja actualizó el segmento activo, pero la vista
        // Eliminadas es donde seguimos). En esa vista el CTA NO debe mostrarse.
        var refreshed = await lease.Client.GetAsync(deleteResponse.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        // El CTA Reactivar del banner debe estar AUSENTE. El banner (válido
        // sólo en vista Activas) tiene el texto plano "Reactivar" entre el
        // tag <button>; los botones por fila de la grilla usan sólo el
        // icono (data-cargo-reactivate-form). Por eso verificamos el texto
        // del banner en vez del genérico formaction="?handler=Reactivate",
        // que aparece también en cada fila de la grilla de Eliminadas.
        Assert.DoesNotContain(">Reactivar</button>", refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_Reactivate_Exito_LimpiaLastDeletedId_BannerDesaparece()
    {
        // Triangulación: una vez que el usuario reactiva el último cargo
        // eliminado, el CTA del banner debe desaparecer (LastDeletedId
        // se limpia vía TempData.Remove).
        var cargo = CargoWebTestFixture.BuildCargoDto("CLEAR-01", "Reactivar y Limpiar", null, "Junior");
        var apiClient = FakeCargoApiClient.WithCargoList();
        apiClient.ReactivateResult = CargoCommandResult.Success(
            new CargoDto(cargo.Id, cargo.Codigo, cargo.Nombre, cargo.Descripcion, cargo.NivelId, cargo.NivelNombre));

        // El handler POST Reactivate requiere rol admin (Issue #115). Antes
        // este test usaba CreateAuthenticatedClientAsync y se silenciaba
        // porque el gate Forbid() redirigía a /error/403, donde trivialmente
        // no aparece el formaction del banner. Subimos a admin para ejercitar
        // el camino real del POST.
        await using var lease = await _fixture.CreateCargoLeaseAsync(apiClient, adminRole: true);

        // GET inicial sin LastDeletedId: el CTA no debe aparecer.
        var firstGet = await lease.Client.GetAsync("/organizacion/cargos");
        var firstContent = HttpUtility.HtmlDecode(await firstGet.Content.ReadAsStringAsync());
        Assert.DoesNotContain("formaction=\"?handler=Reactivate\"", firstContent, StringComparison.OrdinalIgnoreCase);

        // Reactivar exitosamente debe limpiar el LastDeletedId para que
        // un GET posterior no muestre el CTA.
        var antiforgeryToken = await WebTestBuilders.ExtractAntiforgeryTokenAsync(firstGet);
        var reactivate = await lease.Client.PostAsync("/organizacion/cargos?handler=Reactivate", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgeryToken,
            ["id"] = cargo.Id.ToString(),
            ["page"] = "1"
        }));

        Assert.Equal(HttpStatusCode.Redirect, reactivate.StatusCode);

        var refreshed = await lease.Client.GetAsync(reactivate.Headers.Location);
        var refreshedContent = HttpUtility.HtmlDecode(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.DoesNotContain("formaction=\"?handler=Reactivate\"", refreshedContent, StringComparison.OrdinalIgnoreCase);
    }

    // ──────────────────────────────────────────────
    // Helpers de soporte (JS harness vive aquí porque solo lo usa este test)
    // ──────────────────────────────────────────────

    private static async Task<DeleteScriptExecutionResult> ExecuteDeleteConfirmationScriptAsync(bool isConfirmed)
    {
        var scriptPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/SGV.Web/wwwroot/js/pages/cargos-index.js"));
        var harnessPath = Path.Combine(Path.GetTempPath(), $"cargo-delete-confirmation-{Guid.NewGuid():N}.cjs");

        await File.WriteAllTextAsync(harnessPath, $$"""
const { wireCargoDeleteConfirmation } = require({{JsonSerializer.Serialize(scriptPath)}});

let clickHandler = null;
let submitCount = 0;
let preventDefaultCalled = false;
let swalConfig = null;

const button = {
  getAttribute(name) {
    if (name === 'data-cargo-item-name') {
      return 'Analista';
    }

    if (name === 'data-cargo-item-code') {
      return 'C-001';
    }

    return null;
  },
  addEventListener(type, handler) {
    if (type === 'click') {
      clickHandler = handler;
    }
  }
};

const form = {
  querySelector(selector) {
    return selector === '[data-cargo-delete-button]' ? button : null;
  },
  submit() {
    submitCount += 1;
  }
};

const root = {
  querySelectorAll(selector) {
    return selector === '[data-cargo-delete-form]' ? [form] : [];
  }
};

const Swal = {
  fire(config) {
    swalConfig = config;
    return Promise.resolve({ isConfirmed: {{(isConfirmed ? "true" : "false")}} });
  }
};

async function main() {
  wireCargoDeleteConfirmation(root, Swal);

  if (!clickHandler) {
    throw new Error('Delete confirmation click handler was not wired.');
  }

  clickHandler({
    preventDefault() {
      preventDefaultCalled = true;
    }
  });

  await Promise.resolve();
  await Promise.resolve();

  process.stdout.write(JSON.stringify({
    submitCount,
    preventDefaultCalled,
    showCancelButton: Boolean(swalConfig && swalConfig.showCancelButton),
    reverseButtons: Boolean(swalConfig && swalConfig.reverseButtons),
    confirmButtonText: swalConfig ? swalConfig.confirmButtonText : null,
    cancelButtonText: swalConfig ? swalConfig.cancelButtonText : null
  }));
}

main().catch(error => {
  process.stderr.write(error.stack || String(error));
  process.exit(1);
});
""");

        try
        {
            var startInfo = new ProcessStartInfo("node", $"\"{harnessPath}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
                UseShellExecute = false
            };

            using var process = Process.Start(startInfo);
            Assert.NotNull(process);

            var standardOutput = await process.StandardOutput.ReadToEndAsync();
            var standardError = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            Assert.True(process.ExitCode == 0, $"Node harness failed with exit code {process.ExitCode}: {standardError}");

            var result = JsonSerializer.Deserialize<DeleteScriptExecutionResult>(standardOutput, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            Assert.NotNull(result);
            return result!;
        }
        finally
        {
            if (File.Exists(harnessPath))
            {
                File.Delete(harnessPath);
            }
        }
    }

    private sealed record DeleteScriptExecutionResult(
        int SubmitCount,
        bool PreventDefaultCalled,
        bool ShowCancelButton,
        bool ReverseButtons,
        string? ConfirmButtonText,
        string? CancelButtonText);

    private static async Task<ReactivateScriptExecutionResult> ExecuteReactivateConfirmationScriptAsync(bool isConfirmed)
    {
        var scriptPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/SGV.Web/wwwroot/js/pages/cargos-index.js"));
        var harnessPath = Path.Combine(Path.GetTempPath(), $"cargo-reactivate-confirmation-{Guid.NewGuid():N}.cjs");

        await File.WriteAllTextAsync(harnessPath, $$"""
const { wireCargoReactivateConfirmation } = require({{JsonSerializer.Serialize(scriptPath)}});

let clickHandler = null;
let submitCount = 0;
let preventDefaultCalled = false;
let swalConfig = null;

const button = {
  getAttribute(name) {
    if (name === 'data-cargo-item-name') {
      return 'Analista Eliminado';
    }

    if (name === 'data-cargo-item-code') {
      return 'C-001';
    }

    return null;
  },
  addEventListener(type, handler) {
    if (type === 'click') {
      clickHandler = handler;
    }
  }
};

const form = {
  querySelector(selector) {
    return selector === '[data-cargo-reactivate-button]' ? button : null;
  },
  submit() {
    submitCount += 1;
  }
};

const root = {
  querySelectorAll(selector) {
    return selector === '[data-cargo-reactivate-form]' ? [form] : [];
  }
};

const Swal = {
  fire(config) {
    swalConfig = config;
    return Promise.resolve({ isConfirmed: {{(isConfirmed ? "true" : "false")}} });
  }
};

async function main() {
  wireCargoReactivateConfirmation(root, Swal);

  if (!clickHandler) {
    throw new Error('Reactivate confirmation click handler was not wired.');
  }

  clickHandler({
    preventDefault() {
      preventDefaultCalled = true;
    }
  });

  await Promise.resolve();
  await Promise.resolve();

  process.stdout.write(JSON.stringify({
    submitCount,
    preventDefaultCalled,
    showCancelButton: Boolean(swalConfig && swalConfig.showCancelButton),
    reverseButtons: Boolean(swalConfig && swalConfig.reverseButtons),
    confirmButtonText: swalConfig ? swalConfig.confirmButtonText : null,
    cancelButtonText: swalConfig ? swalConfig.cancelButtonText : null,
    title: swalConfig ? swalConfig.title : null,
    icon: swalConfig ? swalConfig.icon : null
  }));
}

main().catch(error => {
  process.stderr.write(error.stack || String(error));
  process.exit(1);
});
""");

        try
        {
            var startInfo = new ProcessStartInfo("node", $"\"{harnessPath}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
                UseShellExecute = false
            };

            using var process = Process.Start(startInfo);
            Assert.NotNull(process);

            var standardOutput = await process.StandardOutput.ReadToEndAsync();
            var standardError = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            Assert.True(process.ExitCode == 0, $"Node harness failed with exit code {process.ExitCode}: {standardError}");

            var result = JsonSerializer.Deserialize<ReactivateScriptExecutionResult>(standardOutput, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            Assert.NotNull(result);
            return result!;
        }
        finally
        {
            if (File.Exists(harnessPath))
            {
                File.Delete(harnessPath);
            }
        }
    }

    private sealed record ReactivateScriptExecutionResult(
        int SubmitCount,
        bool PreventDefaultCalled,
        bool ShowCancelButton,
        bool ReverseButtons,
        string? ConfirmButtonText,
        string? CancelButtonText,
        string? Title,
        string? Icon);
}
