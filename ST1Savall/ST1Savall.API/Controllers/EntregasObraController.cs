using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/entregas-obra")]
public sealed class EntregasObraController(ApplicationDbContext context, ControlEntregasObraService control, SageComunDbContext sageComun, SageGestionDbContext sageGestion) : ControllerBase
{
    [HttpGet("comprobar-solicitud/{obraCodigo}")]
    public async Task<ActionResult<ComprobacionSaldoObra>> ComprobarSolicitud(string obraCodigo, CancellationToken ct)
    {
        var codigo = Normalizar(obraCodigo);
        var obra = await sageComun.Obras.AsNoTracking().FirstOrDefaultAsync(o => o.Codigo.Trim() == codigo, ct);
        if (obra is null) return NotFound(new { message = "No se encuentra la obra." });
        await control.AsegurarEsquemaAsync(ct);
        var tieneControl = await context.MovimientosEntregaObra.AsNoTracking().AnyAsync(m =>
            m.ObraCodigo.Trim() == codigo && m.Tipo == "Entrega" && !m.Anulado, ct);
        decimal? saldo = null;
        if (tieneControl)
        {
            await control.SincronizarObraAsync(codigo, User.Identity?.Name, ct);
            saldo = await context.MovimientosEntregaObra.AsNoTracking()
                .Where(m => m.ObraCodigo.Trim() == codigo && !m.Anulado && m.Activo)
                .SumAsync(m => m.Haber - m.Debe, ct);
        }
        var resultado = new ComprobacionSaldoObra { Saldo = saldo };
        if (string.IsNullOrWhiteSpace(obra.Fpag))
        {
            resultado.Aviso = "La obra no tiene una forma de pago asignada. Indíquela en la ficha de la obra.";
            return Ok(resultado);
        }
        if (obra.Fpag?.Trim() != "09") return Ok(resultado);
        if (saldo.GetValueOrDefault() <= 0)
        {
            resultado.Aviso = "La obra tiene forma de pago 09 (transferencia anticipada) y no dispone de saldo en las entregas.";
            return Ok(resultado);
        }

        var articulos = await sageGestion.Articulos.AsNoTracking().Select(a => new { a.Codigo, a.Nombre }).ToListAsync(ct);
        var codigos = articulos.Where(a => System.Text.RegularExpressions.Regex.IsMatch(a.Nombre ?? "", @"(?<!\d)17\s*[-./ ]\s*01\s*[-./ ]\s*07(?!\d)"))
            .Select(a => a.Codigo.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var fecha = DateTime.Today;
        var tarifa = obra.Tarifa?.Trim() ?? "";
        var lineas = await context.TarifasLineas.AsNoTracking()
            .Where(l => l.Tarifa.Trim() == tarifa && l.Cabecera != null && l.Cabecera.Desde <= fecha && l.Cabecera.Hasta >= fecha)
            .Select(l => new { l.Articulo, l.Precio }).ToListAsync(ct);
        var cabeceraId = await context.PreciosEspecialesCabeceras.AsNoTracking()
            .Where(c => c.ObraSage.Trim() == codigo && (!c.VigenteDesde.HasValue || c.VigenteDesde <= fecha) && (!c.VigenteHasta.HasValue || c.VigenteHasta >= fecha))
            .Select(c => (int?)c.IdPrecioEspecialCabecera).FirstOrDefaultAsync(ct);
        var especiales = cabeceraId.HasValue
            ? await context.PreciosEspecialesDetalles.AsNoTracking().Where(d => d.IdPrecioEspecialCabecera == cabeceraId.Value)
                .Select(d => new { Articulo = d.ArticuloSage, d.Precio }).ToListAsync(ct)
            : [];
        var precios = codigos.Select(c => new
        {
            Codigo = c,
            Precio = especiales.Where(l => string.Equals(l.Articulo.Trim(), c, StringComparison.OrdinalIgnoreCase)).Select(l => (decimal?)l.Precio).FirstOrDefault()
                ?? lineas.Where(l => string.Equals(l.Articulo.Trim(), c, StringComparison.OrdinalIgnoreCase)).Select(l => (decimal?)l.Precio).FirstOrDefault()
        }).Where(x => x.Precio.HasValue).ToList();
        if (precios.Count != 1)
        {
            resultado.Aviso = precios.Count == 0
                ? "No se ha encontrado un precio vigente para el artículo con LER 17 01 07 en la tarifa de la obra. Compruebe el saldo antes de continuar."
                : "Hay varios artículos con LER 17 01 07 y precio vigente en la obra. Compruebe cuál corresponde antes de continuar.";
            return Ok(resultado);
        }
        var clienteCodigo = obra.Cliente?.Trim() ?? string.Empty;
        var cliente = string.IsNullOrWhiteSpace(clienteCodigo) ? null : await sageGestion.Clientes.AsNoTracking()
            .OrderBy(c => c.Clienteerp).FirstOrDefaultAsync(c => c.Codigo.Trim() == clienteCodigo, ct);
        if (cliente is null)
        {
            resultado.Aviso = "No se ha encontrado el cliente de la obra para consultar su IVA. Compruebe el saldo antes de continuar.";
            return Ok(resultado);
        }
        var codigoIva = cliente.TipoIva?.Trim() ?? string.Empty;
        var tipoIva = string.IsNullOrWhiteSpace(codigoIva) ? null : await sageGestion.TipoIva.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Codigo.Trim() == codigoIva, ct);
        if (tipoIva is null)
        {
            resultado.Aviso = "No se ha encontrado el tipo de IVA asignado al cliente. Compruebe el saldo antes de continuar.";
            return Ok(resultado);
        }
        resultado.PrecioReferencia = Math.Round(precios[0].Precio!.Value * (1m + tipoIva.Iva / 100m), 2, MidpointRounding.AwayFromZero);
        if (saldo < resultado.PrecioReferencia)
            resultado.Aviso = $"El saldo de entregas ({saldo.Value:N2} €) es inferior al precio del artículo {precios[0].Codigo} con LER 17 01 07, incluido el IVA del {tipoIva.Iva:N2} % ({resultado.PrecioReferencia.Value:N2} €).";
        return Ok(resultado);
    }

    [HttpGet("saldo-control/{obraCodigo}")]
    public async Task<ActionResult<decimal>> GetSaldoControl(string obraCodigo, CancellationToken ct)
    {
        await control.AsegurarEsquemaAsync(ct);
        var codigo = Normalizar(obraCodigo);
        if (string.IsNullOrEmpty(codigo)) return NoContent();

        // Una obra entra en el control únicamente al registrar una entrega a cuenta.
        // Los albaranes por sí solos no deben hacer aparecer el saldo en Solicitudes.
        var tieneControl = await context.MovimientosEntregaObra.AsNoTracking().AnyAsync(m =>
            m.ObraCodigo.Trim() == codigo && m.Tipo == "Entrega" && !m.Anulado, ct);
        if (!tieneControl) return NoContent();

        await control.SincronizarObraAsync(codigo, User.Identity?.Name, ct);
        var saldo = await context.MovimientosEntregaObra.AsNoTracking()
            .Where(m => m.ObraCodigo.Trim() == codigo && !m.Anulado && m.Activo)
            .SumAsync(m => m.Haber - m.Debe, ct);
        return Ok(saldo);
    }

    [HttpGet("por-obra/{obraCodigo}")]
    public async Task<ActionResult<ResumenEntregasObra>> Get(string obraCodigo, CancellationToken ct)
    {
        await control.AsegurarEsquemaAsync(ct);
        var codigo = Normalizar(obraCodigo);
        await control.SincronizarObraAsync(codigo, User.Identity?.Name, ct);
        var movimientos = await context.MovimientosEntregaObra.AsNoTracking().Where(m => m.ObraCodigo.Trim() == codigo)
            .OrderBy(m => m.Fecha).ThenBy(m => m.CreadoEn).ThenBy(m => m.IdMovimientoEntregaObra).ToListAsync(ct);
        // Las entregas anuladas y los albaranes facturados se conservan internamente
        // para auditoría, pero no forman parte del extracto visible.
        movimientos = movimientos.Where(m =>
            !(m.Tipo == "Entrega" && m.Anulado)
            && !m.Concepto.Contains("Facturado", StringComparison.OrdinalIgnoreCase)
            && !m.Concepto.Contains("Forma de pago distinta de 09", StringComparison.OrdinalIgnoreCase)).ToList();
        var vigentes = movimientos.Where(m => !m.Anulado && m.Activo).ToList();
        return Ok(new ResumenEntregasObra { Movimientos = movimientos, TotalEntregado = vigentes.Sum(m => m.Haber), TotalConsumido = vigentes.Sum(m => m.Debe), Saldo = vigentes.Sum(m => m.Haber - m.Debe) });
    }

    [HttpPost("por-obra/{obraCodigo}")]
    public async Task<ActionResult<MovimientoEntregaObra>> CrearEntrega(string obraCodigo, NuevaEntregaObra datos, CancellationToken ct)
    {
        await control.AsegurarEsquemaAsync(ct);
        var codigo = Normalizar(obraCodigo);
        if (codigo.Length != 5) return BadRequest(new { message = "El código de obra debe tener 5 caracteres." });
        if (datos.Importe <= 0 || string.IsNullOrWhiteSpace(datos.Concepto)) return BadRequest(new { message = "Indique un importe positivo y un concepto." });
        var movimiento = new MovimientoEntregaObra { ObraCodigo = codigo, Fecha = datos.Fecha.Date, Tipo = "Entrega", Haber = Math.Round(datos.Importe, 2, MidpointRounding.AwayFromZero), Concepto = datos.Concepto.Trim(), CreadoEn = DateTime.Now, CreadoPor = User.Identity?.Name };
        context.MovimientosEntregaObra.Add(movimiento);
        await context.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { obraCodigo = codigo }, movimiento);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> ActualizarEntrega(int id, NuevaEntregaObra datos, CancellationToken ct)
    {
        await control.AsegurarEsquemaAsync(ct);
        var movimiento = await context.MovimientosEntregaObra.FindAsync([id], ct);
        if (movimiento is null) return NotFound();
        if (movimiento.Tipo != "Entrega" || movimiento.Anulado)
            return BadRequest(new { message = "Solo se pueden editar entregas manuales vigentes." });
        if (datos.Importe <= 0 || string.IsNullOrWhiteSpace(datos.Concepto))
            return BadRequest(new { message = "Indique un importe positivo y un concepto." });
        movimiento.Fecha = datos.Fecha.Date;
        movimiento.Haber = Math.Round(datos.Importe, 2, MidpointRounding.AwayFromZero);
        movimiento.Concepto = datos.Concepto.Trim();
        movimiento.ModificadoEn = DateTime.Now;
        movimiento.ModificadoPor = User.Identity?.Name;
        await context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> EliminarEntrega(int id, CancellationToken ct)
    {
        await control.AsegurarEsquemaAsync(ct);
        var movimiento = await context.MovimientosEntregaObra.FindAsync([id], ct);
        if (movimiento is null) return NotFound();
        if (movimiento.Tipo != "Entrega")
            return BadRequest(new { message = "Solo se pueden borrar entregas manuales." });
        context.MovimientosEntregaObra.Remove(movimiento);
        await context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("{id:int}/activo")]
    public async Task<IActionResult> CambiarEstado(int id, EstadoMovimientoEntregaObra datos, CancellationToken ct)
    {
        await control.AsegurarEsquemaAsync(ct);
        var movimiento = await context.MovimientosEntregaObra.FindAsync([id], ct);
        if (movimiento is null) return NotFound();
        if (movimiento.Tipo != "Entrega" || movimiento.Anulado)
            return BadRequest(new { message = "Solo se pueden activar o desactivar entregas manuales vigentes." });
        movimiento.Activo = datos.Activo;
        movimiento.ModificadoEn = DateTime.Now;
        movimiento.ModificadoPor = User.Identity?.Name;
        await context.SaveChangesAsync(ct);
        return NoContent();
    }

    private static string Normalizar(string? valor) => valor?.Trim().ToUpperInvariant() ?? string.Empty;

}
