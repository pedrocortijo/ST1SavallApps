using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Controllers;

[ApiController, Authorize, Route("api/revision-formas-pago")]
public sealed class RevisionFormasPagoController(SageComunDbContext comun, SageGestionDbContext gestion, SageConnectionProvider conexion) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<RevisionFormasPagoResultado>> Consultar(CancellationToken ct)
    {
        var empresa = conexion.ObtenerEmpresa();
        if (empresa is null || string.IsNullOrWhiteSpace(empresa.CodEmpresa)) return BadRequest(new { message = "Seleccione una empresa de Sage." });
        return Ok(new RevisionFormasPagoResultado { Empresa = empresa.CodEmpresa, BaseComun = empresa.BdComun, BaseGestion = empresa.BdEmpresa, Filas = await CalcularAsync(ct) });
    }

    [HttpPost("aplicar")]
    public async Task<ActionResult<RevisionFormasPagoResultado>> Aplicar(RevisionFormasPagoSolicitud solicitud, CancellationToken ct)
    {
        var empresa = conexion.ObtenerEmpresa();
        if (empresa is null || !Iguales(empresa.CodEmpresa, solicitud.Empresa) || !Iguales(empresa.BdComun, solicitud.BaseComun) || !Iguales(empresa.BdEmpresa, solicitud.BaseGestion))
            return Conflict(new { message = "La empresa de Sage ha cambiado. Vuelva a consultar." });
        if (solicitud.Cambios is null || solicitud.Cambios.Count == 0 || solicitud.Cambios.Any(c => string.IsNullOrWhiteSpace(c.CodigoObra)) || solicitud.Cambios.Select(c => c.CodigoObra.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != solicitud.Cambios.Count)
            return BadRequest(new { message = "La selección de obras no es válida." });
        await using var tx = await comun.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var filas = await CalcularAsync(ct);
        var actuales = filas.ToDictionary(f => f.CodigoObra, StringComparer.OrdinalIgnoreCase);
        foreach (var anterior in solicitud.Cambios)
        {
            if (!actuales.TryGetValue(anterior.CodigoObra.Trim(), out var actual) || !actual.Cambia || !Iguales(actual.CodigoCliente, anterior.CodigoCliente)
                || !Iguales(actual.FormaActual, anterior.FormaActual) || !Iguales(actual.FormaCliente, anterior.FormaCliente) || !Iguales(actual.FormaPropuesta, anterior.FormaPropuesta))
                return Conflict(new { message = $"Los datos de la obra {anterior.CodigoObra} han cambiado. Vuelva a consultar antes de aplicar." });
        }
        foreach (var anterior in solicitud.Cambios)
        {
            var codigo = anterior.CodigoObra.Trim(); var cliente = anterior.CodigoCliente.Trim();
            var formaActual = anterior.FormaActual.Trim(); var nueva = anterior.FormaPropuesta.Trim();
            var modificadas = await comun.Obras.Where(o => o.Codigo.Trim() == codigo && (o.Cliente ?? "").Trim() == cliente && (o.Fpag ?? "").Trim() == formaActual)
                .ExecuteUpdateAsync(setters => setters.SetProperty(o => o.Fpag, nueva), ct);
            if (modificadas != 1) return Conflict(new { message = $"La obra {codigo} ha cambiado. Vuelva a consultar." });
        }
        await tx.CommitAsync(ct);
        return Ok(new RevisionFormasPagoResultado { Actualizadas = solicitud.Cambios.Count });
    }

    private async Task<List<FilaRevisionFormaPago>> CalcularAsync(CancellationToken ct)
    {
        var obras = await comun.Obras.AsNoTracking().Where(o => o.Fpag == null || o.Fpag.Trim() == "" || o.Fpag.Trim() == "00")
            .Select(o => new { o.Codigo, o.Nombre, o.Cliente, o.Fpag }).ToListAsync(ct);
        var clientes = await gestion.Clientes.AsNoTracking().Select(c => new { c.Codigo, c.Nombre, c.Fpag }).ToListAsync(ct);
        var porCodigo = clientes.Where(c => !string.IsNullOrWhiteSpace(c.Codigo)).GroupBy(c => c.Codigo.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var resultado = new List<FilaRevisionFormaPago>();
        foreach (var obra in obras.OrderBy(o => o.Codigo))
        {
            var codigoCliente = obra.Cliente?.Trim() ?? "";
            var actual = obra.Fpag?.Trim() ?? "";
            porCodigo.TryGetValue(codigoCliente, out var opciones);
            var cliente = opciones?.Count == 1 ? opciones[0] : null;
            var formaCliente = cliente?.Fpag?.Trim() ?? "";
            var propuesta = cliente is not null && formaCliente != "00" ? formaCliente : "";
            var motivo = opciones?.Count > 1 ? "Cliente duplicado: revisar" : cliente is null ? "Cliente no encontrado: revisar" : formaCliente == "00" ? "Cliente con 00: dejar en blanco" : formaCliente.Length == 0 ? "Cliente sin forma de pago" : "Usar forma de pago del cliente";
            resultado.Add(new FilaRevisionFormaPago { CodigoObra = obra.Codigo.Trim(), Obra = obra.Nombre?.Trim() ?? "", CodigoCliente = codigoCliente, Cliente = cliente?.Nombre?.Trim() ?? "", FormaActual = actual, FormaCliente = formaCliente, FormaPropuesta = propuesta, Resultado = motivo, Cambia = !Iguales(actual, propuesta) });
        }
        return resultado;
    }

    private static bool Iguales(string? a, string? b) => string.Equals(a?.Trim() ?? "", b?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);
}
