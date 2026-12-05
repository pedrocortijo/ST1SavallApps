using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Controllers;

[ApiController]
[Authorize]
[Route("api/conciliacion-albaranes")]
public sealed class ConciliacionAlbaranesController(ApplicationDbContext app, SageGestionDbContext sage, SageComunDbContext comun, SageConnectionProvider conexion) : ControllerBase
{
    [HttpPost("consultar")]
    public async Task<ActionResult<ResultadoConciliacionAlbaranes>> Consultar(ConsultaConciliacionAlbaranes consulta, CancellationToken ct)
    {
        if (consulta.Desde == default || consulta.Hasta == default || consulta.Desde.Date > consulta.Hasta.Date || consulta.Hasta.Date == DateTime.MaxValue.Date)
            return BadRequest(new { message = "Indique un intervalo de fechas válido." });
        if (string.IsNullOrWhiteSpace(conexion.ObtenerEmpresa()?.CodEmpresa))
            return BadRequest(new { message = "Seleccione una empresa de Sage antes de consultar." });
        var empresa = conexion.ObtenerEmpresa()!;
        return Ok(new ResultadoConciliacionAlbaranes { Empresa = empresa.CodEmpresa, BaseDatos = empresa.BdEmpresa, Filas = await BuscarAsync(consulta.Desde, consulta.Hasta, ct) });
    }

    [HttpPost("aplicar")]
    public async Task<ActionResult<ResultadoConciliacionAlbaranes>> Aplicar(ConsultaConciliacionAlbaranes consulta, CancellationToken ct)
    {
        if (consulta.Desde == default || consulta.Hasta == default || consulta.Desde.Date > consulta.Hasta.Date || consulta.Hasta.Date == DateTime.MaxValue.Date || consulta.Asignaciones is null || consulta.Asignaciones.Count == 0)
            return BadRequest(new { message = "Indique fechas válidas y las asignaciones revisadas." });
        if (consulta.Asignaciones.Select(x => x.IdSolicitud).Distinct().Count() != consulta.Asignaciones.Count)
            return BadRequest(new { message = "Una solicitud aparece más de una vez en la selección." });
        if (string.IsNullOrWhiteSpace(conexion.ObtenerEmpresa()?.CodEmpresa))
            return BadRequest(new { message = "Seleccione una empresa de Sage antes de aplicar." });
        var empresa = conexion.ObtenerEmpresa()!;
        if (!string.Equals(consulta.Empresa?.Trim(), empresa.CodEmpresa?.Trim(), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(consulta.BaseDatos?.Trim(), empresa.BdEmpresa?.Trim(), StringComparison.OrdinalIgnoreCase))
            return Conflict(new { message = "La empresa de Sage ha cambiado. Vuelva a consultar antes de aplicar." });
        await SolicitudesController.GeneracionAlbaranesPendientesLock.WaitAsync(ct);
        try
        {
            await using var tx = await app.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var filas = await BuscarAsync(consulta.Desde, consulta.Hasta, ct);
            var seleccion = consulta.Asignaciones.ToDictionary(x => x.IdSolicitud);
            var validas = filas.Where(f => f.PuedeAsignar && seleccion.TryGetValue(f.IdSolicitud, out var a)
                && string.Equals(a.AlbaranPlanta?.Trim(), f.AlbaranPlanta, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Serie?.Trim(), f.Serie, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Numero?.Trim(), f.Numero, StringComparison.OrdinalIgnoreCase)).ToList();
            if (validas.Count != seleccion.Count)
                return Conflict(new { message = "Los datos han cambiado desde la consulta. Vuelva a consultar antes de aplicar." });
            var ids = validas.Select(f => f.IdSolicitud).ToArray();
            var solicitudes = await app.Solicitudes.Where(s => ids.Contains(s.IdSolicitud)).ToListAsync(ct);
            foreach (var s in solicitudes)
            {
                var fila = validas.Single(f => f.IdSolicitud == s.IdSolicitud);
                s.AlbaranSerieSage = fila.Serie;
                s.AlbaranNumeroSage = fila.Numero;
            }
            await app.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Ok(new ResultadoConciliacionAlbaranes { Actualizadas = solicitudes.Count, Filas = validas });
        }
        finally { SolicitudesController.GeneracionAlbaranesPendientesLock.Release(); }
    }

    private async Task<List<FilaConciliacionAlbaran>> BuscarAsync(DateTime desde, DateTime hasta, CancellationToken ct)
    {
        var estado = await app.Parametros.AsNoTracking().Select(p => p.EstadoFinalizado).FirstOrDefaultAsync(ct)
            ?? await app.EstadosSolicitud.AsNoTracking().Where(e => e.Descripcion.Contains("finalizado")).Select(e => (int?)e.IdEstado).FirstOrDefaultAsync(ct);
        if (!estado.HasValue) throw new InvalidOperationException("No hay un estado finalizado configurado.");
        var tareas = await app.Tareas.AsNoTracking().Where(t => t.CreaAlbaran).Select(t => t.IdTarea).ToListAsync(ct);
        var pendientes = await app.Solicitudes.AsNoTracking().Where(s => s.Estado == estado && tareas.Contains(s.IdTipoTarea)
            && ((s.AlbaranSerieSage == null || s.AlbaranSerieSage.Trim() == "") || (s.AlbaranNumeroSage == null || s.AlbaranNumeroSage.Trim() == "")))
            .Select(s => new { s.IdSolicitud, s.FechaTarea, s.FechaSolicitud, s.NombreCliente, s.NombreObra, s.AlbaranPlanta, s.AlbaranSerieSage, s.AlbaranNumeroSage, s.IdCliente, s.TipoResiduo, s.TarifaAplicada }).ToListAsync(ct);
        var vinculados = await app.Solicitudes.AsNoTracking().Where(s => s.AlbaranSerieSage != null && s.AlbaranNumeroSage != null)
            .Select(s => new { s.IdSolicitud, s.AlbaranSerieSage, s.AlbaranNumeroSage }).ToListAsync(ct);
        var empresa = conexion.ObtenerEmpresa()!.CodEmpresa!.Trim();
        var coincidencias = new Dictionary<string, List<(string Serie, string Numero, DateTime Fecha, string Observaciones)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var numero in pendientes.Where(s => !string.IsNullOrWhiteSpace(s.AlbaranPlanta)).Select(s => s.AlbaranPlanta!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var encontrados = await sage.AlbaranesVenta.AsNoTracking().Where(a => a.EMPRESA.Trim() == empresa && a.OBSERVACIO.Contains(numero))
                .Select(a => new { a.LETRA, a.NUMERO, a.FECHA, a.OBSERVACIO }).ToListAsync(ct);
            coincidencias[numero] = encontrados.Select(a => (a.LETRA.Trim(), a.NUMERO.Trim(), a.FECHA, a.OBSERVACIO.Trim())).ToList();
        }
        var uso = pendientes.Where(s => !string.IsNullOrWhiteSpace(s.AlbaranPlanta)).SelectMany(s => coincidencias[s.AlbaranPlanta!.Trim()].Select(a => (s.IdSolicitud, a.Serie, a.Numero)))
            .GroupBy(a => (a.Serie.ToUpperInvariant(), a.Numero.ToUpperInvariant())).ToDictionary(g => g.Key, g => g.Select(x => x.IdSolicitud).Distinct().Count());
        var fin = hasta.Date.AddDays(1);
        var filas = new List<FilaConciliacionAlbaran>();
        foreach (var s in pendientes.Where(s => (s.FechaTarea ?? s.FechaSolicitud) >= desde.Date && (s.FechaTarea ?? s.FechaSolicitud) < fin).OrderBy(s => s.FechaTarea ?? s.FechaSolicitud).ThenBy(s => s.IdSolicitud))
        {
            var numeroPlanta = s.AlbaranPlanta?.Trim() ?? "";
            var encontrados = string.IsNullOrWhiteSpace(numeroPlanta) ? [] : coincidencias[numeroPlanta];
            var diagnostico = await DiagnosticarGeneracionAsync(s.IdSolicitud, s.IdCliente, s.TipoResiduo, s.TarifaAplicada, numeroPlanta, ct);
            var baseFila = new FilaConciliacionAlbaran { IdSolicitud = s.IdSolicitud, FechaServicio = s.FechaTarea ?? s.FechaSolicitud, Cliente = s.NombreCliente, Obra = s.NombreObra, AlbaranPlanta = numeroPlanta, DiagnosticoGeneracion = diagnostico };
            if (string.IsNullOrWhiteSpace(numeroPlanta)) { baseFila.Estado = "Sin albarán de planta"; filas.Add(baseFila); continue; }
            if (encontrados.Count == 0) { baseFila.Estado = "Sin coincidencia"; filas.Add(baseFila); continue; }
            foreach (var a in encontrados)
            {
                var parcial = !string.IsNullOrWhiteSpace(s.AlbaranSerieSage) || !string.IsNullOrWhiteSpace(s.AlbaranNumeroSage);
                var duplicado = uso[(a.Serie.ToUpperInvariant(), a.Numero.ToUpperInvariant())] > 1 || vinculados.Any(v => v.IdSolicitud != s.IdSolicitud && string.Equals(v.AlbaranSerieSage?.Trim(), a.Serie, StringComparison.OrdinalIgnoreCase) && string.Equals(v.AlbaranNumeroSage?.Trim(), a.Numero, StringComparison.OrdinalIgnoreCase));
                var coincidenciaEntera = System.Text.RegularExpressions.Regex.IsMatch(a.Observaciones, $@"(?<!\d){System.Text.RegularExpressions.Regex.Escape(baseFila.AlbaranPlanta)}(?!\d)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var estadoFila = parcial ? "Datos Sage incompletos: revisar" : encontrados.Count > 1 ? "Varias coincidencias: revisar" : duplicado ? "Albarán asociado a varias solicitudes: revisar" : !coincidenciaEntera ? "Coincidencia parcial: revisar" : string.IsNullOrWhiteSpace(a.Serie) || string.IsNullOrWhiteSpace(a.Numero) ? "Albarán sin serie o número: revisar" : "Lista para asignar";
                filas.Add(new FilaConciliacionAlbaran { IdSolicitud = baseFila.IdSolicitud, FechaServicio = baseFila.FechaServicio, Cliente = baseFila.Cliente, Obra = baseFila.Obra, AlbaranPlanta = baseFila.AlbaranPlanta, Serie = a.Serie, Numero = a.Numero, FechaAlbaran = a.Fecha, Observaciones = a.Observaciones, Estado = estadoFila, PuedeAsignar = estadoFila == "Lista para asignar", DiagnosticoGeneracion = diagnostico });
            }
        }
        return filas;
    }

    private async Task<string> DiagnosticarGeneracionAsync(int id, int idObra, string? tipoResiduo, string? tarifaAplicada, string numeroPlanta, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(numeroPlanta)) return "Falta el albarán de planta; no entra en el proceso automático.";
        var parametros = await app.Parametros.AsNoTracking().FirstOrDefaultAsync(ct);
        if (parametros is null || string.IsNullOrWhiteSpace(parametros.EmpresaAlbaranes) || string.IsNullOrWhiteSpace(parametros.SerieAlbaranes) || string.IsNullOrWhiteSpace(parametros.AlmacenAlbaranes) || string.IsNullOrWhiteSpace(parametros.UsuarioAlbaranes))
            return "Faltan parámetros Sage de empresa, serie, almacén o usuario.";
        var codigoObra = idObra.ToString("D5");
        var obra = await comun.Obras.AsNoTracking().Where(o => o.Codigo.Trim() == codigoObra).Select(o => new { o.Cliente, o.Tarifa }).FirstOrDefaultAsync(ct);
        if (obra is null) return $"No se encuentra la obra Sage {codigoObra}.";
        var cliente = obra.Cliente?.Trim();
        if (string.IsNullOrWhiteSpace(cliente)) return $"La obra Sage {codigoObra} no tiene cliente asignado.";
        if (string.IsNullOrWhiteSpace(tipoResiduo)) return "Falta el tipo de residuo (artículo Sage).";
        if (!await sage.Clientes.AsNoTracking().AnyAsync(c => c.Codigo.Trim() == cliente, ct)) return $"No existe el cliente Sage {cliente}.";
        var articulo = tipoResiduo.Trim().ToUpperInvariant();
        if (!await sage.Articulos.AsNoTracking().AnyAsync(a => a.Codigo.Trim() == articulo, ct)) return $"No existe el artículo Sage {articulo}.";
        var existente = await sage.CamposAdicionalesDocumentosVenta.AsNoTracking().Where(c => c.FICHERO == 1 && c.CAMPO == "002" && c.VALOR.Trim() == numeroPlanta)
            .Select(c => new { c.EMPRESA, c.LETRA, c.NUMERO }).FirstOrDefaultAsync(ct);
        if (existente is not null) return $"Albarán de planta ya registrado en Sage {existente.EMPRESA.Trim()}/{existente.LETRA.Trim()}/{existente.NUMERO.Trim()}.";
        var tarifa = (tarifaAplicada ?? obra.Tarifa)?.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(tarifa) && !await app.TarifasCabeceras.AsNoTracking().AnyAsync(t => t.Codigo.Trim() == tarifa, ct)) return $"La tarifa {tarifa} no existe en la aplicación.";
        var empresa = parametros.EmpresaAlbaranes.Trim().ToUpperInvariant();
        var serie = parametros.SerieAlbaranes.Trim().ToUpperInvariant();
        var numero = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (await sage.AlbaranesVenta.AsNoTracking().AnyAsync(a => a.EMPRESA.Trim() == empresa && a.LETRA.Trim() == serie && a.NUMERO.Trim() == numero, ct))
            return $"Ya existe el albarán Sage {empresa}/{serie}/{numero}.";
        return "Comprobaciones básicas correctas; generación y saldo pendientes de verificar.";
    }
}
