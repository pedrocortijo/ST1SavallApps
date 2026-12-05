using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.Shared.Data;
using ST1Savall.API.Services;
using System.Data;
using System.Globalization;

namespace ST1Savall.API.Controllers;

[ApiController, Authorize, Route("api/cambio-servicios-obra")]
public sealed class CambioServiciosObraController(ApplicationDbContext app, SageComunDbContext comun, SageGestionDbContext gestion, SageConnectionProvider conexion) : ControllerBase
{
    [HttpGet("clientes")]
    public async Task<ActionResult<List<ClienteCambioObra>>> Clientes(CancellationToken ct)
    {
        var codigos = await comun.Obras.AsNoTracking().Where(o => o.Terminada != true && o.Cliente != "")
            .Select(o => o.Cliente.Trim()).Distinct().ToListAsync(ct);
        var clientes = await gestion.Clientes.AsNoTracking().Where(c => codigos.Contains(c.Codigo.Trim()))
            .Select(c => new { c.Codigo, c.Nombre }).ToListAsync(ct);
        return clientes.GroupBy(c => c.Codigo.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1).Select(g => new ClienteCambioObra { Codigo = g.Key, Nombre = g.First().Nombre?.Trim() ?? "" })
            .OrderBy(c => c.Nombre).ThenBy(c => c.Codigo).ToList();
    }

    [HttpGet("obras")]
    public async Task<ActionResult<List<ObraCambioServicio>>> Obras([FromQuery] string cliente, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cliente)) return BadRequest(new { message = "Seleccione un cliente." });
        var codigo = cliente.Trim();
        var obras = await comun.Obras.AsNoTracking().Where(o => o.Terminada != true && o.Cliente.Trim() == codigo)
            .Select(o => new { o.Codigo, o.Nombre }).ToListAsync(ct);
        return obras.Where(o => int.TryParse(o.Codigo.Trim(), out var id) && id > 0)
            .Select(o => new ObraCambioServicio { Id = int.Parse(o.Codigo.Trim()), Codigo = o.Codigo.Trim(), Nombre = o.Nombre?.Trim() ?? "" })
            .OrderBy(o => o.Nombre).ThenBy(o => o.Codigo).ToList();
    }

    [HttpPost("consultar")]
    public async Task<ActionResult<ResultadoCambioServiciosObra>> Consultar(ConsultaCambioServiciosObra consulta, CancellationToken ct)
    {
        var empresa = conexion.ObtenerEmpresa();
        if (empresa is null || string.IsNullOrWhiteSpace(empresa.CodEmpresa)) return BadRequest(new { message = "Seleccione una empresa de Sage." });
        var error = await ValidarObrasAsync(consulta, ct);
        if (error is not null) return BadRequest(new { message = error });
        var destino = await ObtenerDestinoAsync(consulta.ObraDestino, ct);
        if (destino is null) return Conflict(new { message = "No se encuentra la obra de destino." });
        return Ok(new ResultadoCambioServiciosObra { Empresa = empresa.CodEmpresa, BaseComun = empresa.BdComun, BaseGestion = empresa.BdEmpresa, DestinoSello = SelloDestino(destino), Filas = await PrepararFilasAsync(consulta, ct) });
    }

    [HttpPost("aplicar")]
    public async Task<IActionResult> Aplicar(ConsultaCambioServiciosObra consulta, CancellationToken ct)
    {
        var empresa = conexion.ObtenerEmpresa();
        if (empresa is null || !Iguales(empresa.CodEmpresa, consulta.Empresa) || !Iguales(empresa.BdComun, consulta.BaseComun) || !Iguales(empresa.BdEmpresa, consulta.BaseGestion))
            return Conflict(new { message = "La empresa de Sage ha cambiado. Vuelva a consultar." });
        if (consulta.Solicitudes is null || consulta.Solicitudes.Count == 0 || consulta.Solicitudes.Select(s => s.IdSolicitud).Distinct().Count() != consulta.Solicitudes.Count)
            return BadRequest(new { message = "Seleccione solicitudes distintas para cambiar." });
        var error = await ValidarObrasAsync(consulta, ct);
        if (error is not null) return BadRequest(new { message = error });
        var codigoDestino = consulta.ObraDestino.ToString("D5");
        var obra = await ObtenerDestinoAsync(consulta.ObraDestino, ct);
        if (obra is null || obra.Terminada == true || !string.Equals(obra.Cliente.Trim(), consulta.Cliente.Trim(), StringComparison.OrdinalIgnoreCase))
            return Conflict(new { message = "La obra de destino ha cambiado. Vuelva a consultar." });
        if (!string.Equals(consulta.DestinoSello, SelloDestino(obra), StringComparison.Ordinal))
            return Conflict(new { message = "Los datos de la obra de destino han cambiado. Vuelva a consultar." });

        if (consulta.SoloAlbaranSage)
            return await AplicarSoloAlbaranAsync(consulta, empresa.CodEmpresa.Trim(), ct);

        await using var tx = await app.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var filas = await PrepararFilasAsync(consulta, ct);
        var actuales = filas.ToDictionary(f => f.IdSolicitud);
        foreach (var anterior in consulta.Solicitudes)
            if (!actuales.TryGetValue(anterior.IdSolicitud, out var actual) || !actual.PuedeCambiar || actual.IdObraOrigen != anterior.IdObraOrigen
                || actual.IdEstado != anterior.IdEstado || actual.Fecha != anterior.Fecha || actual.FechaActualizacion != anterior.FechaActualizacion)
                return Conflict(new { message = $"La solicitud {anterior.IdSolicitud} ha cambiado o requiere revisión. Vuelva a consultar." });

        var ids = consulta.Solicitudes.Select(s => s.IdSolicitud).ToArray();
        var solicitudes = await app.Solicitudes.Where(s => ids.Contains(s.IdSolicitud)).ToListAsync(ct);
        foreach (var s in solicitudes)
        {
            s.IdCliente = consulta.ObraDestino;
            s.NombreObra = obra.Nombre?.Trim();
            s.DireccionCliente = obra.Direccion?.Trim();
            s.PoblacionCliente = obra.Poblacion?.Trim();
            s.TelefonoCliente = obra.Telefono?.Trim();
            s.Encargado = obra.Encargado?.Trim();
            s.Movil = obra.Movil?.Trim();
            if (obra.Bloqueada) s.Bloqueado = true;
            s.TarifaAplicada = string.IsNullOrWhiteSpace(obra.Tarifa) ? null : obra.Tarifa.Trim();
            var lat = ParsearCoordenada(obra.Libre1, -90, 90);
            var lon = ParsearCoordenada(obra.Libre2, -180, 180);
            if (!lat.HasValue || !lon.HasValue || (lat == 0 && lon == 0)) { lat = null; lon = null; }
            s.Latitud = lat; s.Longitud = lon; s.LatitudObra = lat; s.LongitudObra = lon;
            s.CoordenadasGPS = lat.HasValue && lon.HasValue ? $"{lat.Value.ToString("0.######", CultureInfo.InvariantCulture)},{lon.Value.ToString("0.######", CultureInfo.InvariantCulture)}" : null;
            s.LatitudOrigen = null; s.LongitudOrigen = null; s.LatitudDescarga = null; s.LongitudDescarga = null; s.LatitudRegreso = null; s.LongitudRegreso = null;
            s.DistanciaOrigenObraMetros = null; s.DistanciaObraDescargaMetros = null; s.DistanciaDescargaRegresoMetros = null; s.DistanciaTotalMetros = null;
            s.MinutosOrigenObra = null; s.MinutosObraDescarga = null; s.MinutosDescargaRegreso = null;
            s.DuracionViajeMinutos = null; s.DuracionPlanificadaMinutos = null; s.DuracionModificadaManualmente = false;
            s.FechaHoraFinPlanificada = null; s.FechaCalculoRuta = null; s.ProveedorCalculoRuta = null;
            s.FechaActualizacion = DateTime.Now;
        }
        await app.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { actualizadas = solicitudes.Count });
    }

    private static decimal? ParsearCoordenada(string? texto, decimal min, decimal max)
    {
        if ((decimal.TryParse(texto?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var valor)
             || decimal.TryParse(texto?.Trim(), NumberStyles.Float, CultureInfo.GetCultureInfo("es-ES"), out valor)) && valor >= min && valor <= max)
            return valor;
        return null;
    }

    private static bool Iguales(string? a, string? b) => string.Equals(a?.Trim() ?? "", b?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);

    private async Task<IActionResult> AplicarSoloAlbaranAsync(ConsultaCambioServiciosObra consulta, string empresa, CancellationToken ct)
    {
        await using var tx = await gestion.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var filas = await PrepararFilasAsync(consulta, ct);
        var actuales = filas.ToDictionary(f => f.IdSolicitud);
        foreach (var anterior in consulta.Solicitudes)
            if (!actuales.TryGetValue(anterior.IdSolicitud, out var actual) || !actual.PuedeCambiar || actual.IdObraOrigen != anterior.IdObraOrigen
                || actual.IdEstado != anterior.IdEstado || actual.Fecha != anterior.Fecha || actual.FechaActualizacion != anterior.FechaActualizacion || actual.AlbaranSage != anterior.AlbaranSage)
                return Conflict(new { message = $"La solicitud {anterior.IdSolicitud} o su albarán ha cambiado o requiere revisión. Vuelva a consultar." });

        var ids = consulta.Solicitudes.Select(s => s.IdSolicitud).ToArray();
        var solicitudes = await app.Solicitudes.AsNoTracking().Where(s => ids.Contains(s.IdSolicitud)).ToListAsync(ct);
        var claves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in solicitudes)
        {
            var serie = s.AlbaranSerieSage?.Trim() ?? "";
            var numero = s.AlbaranNumeroSage?.Trim() ?? "";
            if (serie.Length == 0 || numero.Length == 0 || !claves.Add(serie + "\u001f" + numero))
                return Conflict(new { message = "Hay albaranes incompletos o repetidos en la selección. Vuelva a consultar." });
            var vinculadas = await app.Solicitudes.AsNoTracking().CountAsync(x => x.AlbaranSerieSage != null && x.AlbaranNumeroSage != null && x.AlbaranSerieSage.Trim() == serie && x.AlbaranNumeroSage.Trim() == numero, ct);
            var albaranes = await gestion.AlbaranesVenta.Where(a => a.EMPRESA.Trim() == empresa && a.LETRA.Trim() == serie && a.NUMERO.Trim() == numero).ToListAsync(ct);
            if (vinculadas != 1 || albaranes.Count != 1 || !Iguales(albaranes[0].OBRA, s.IdCliente.ToString("D5")) || !string.IsNullOrWhiteSpace(albaranes[0].FACTURA) || albaranes[0].FECHA_FAC.HasValue)
                return Conflict(new { message = $"El albarán {serie}-{numero} no es único, está facturado o no corresponde a la obra de origen. Vuelva a consultar." });
            albaranes[0].OBRA = consulta.ObraDestino.ToString("D5");
        }
        await gestion.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { actualizadas = solicitudes.Count });
    }

    private Task<ObraComunSage50?> ObtenerDestinoAsync(int id, CancellationToken ct)
    {
        var codigo = id.ToString("D5");
        return comun.Obras.AsNoTracking().FirstOrDefaultAsync(o => o.Codigo.Trim() == codigo, ct);
    }

    private static string SelloDestino(ObraComunSage50 o)
    {
        var datos = System.Text.Json.JsonSerializer.Serialize(new { o.Codigo, o.Cliente, o.Terminada, o.Nombre, o.Direccion, o.Poblacion, o.Telefono, o.Encargado, o.Movil, o.Libre1, o.Libre2, o.Tarifa, o.Fpag, o.Posicion });
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(datos)));
    }

    private async Task<string?> ValidarObrasAsync(ConsultaCambioServiciosObra consulta, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(consulta.Cliente) || consulta.ObraDestino <= 0 || consulta.ObrasOrigen is null || consulta.ObrasOrigen.Count == 0
            || consulta.ObrasOrigen.Any(id => id <= 0 || id == consulta.ObraDestino) || consulta.ObrasOrigen.Distinct().Count() != consulta.ObrasOrigen.Count)
            return "Seleccione un cliente, una obra de destino y obras de origen diferentes.";
        var cliente = consulta.Cliente.Trim();
        if (await gestion.Clientes.AsNoTracking().CountAsync(c => c.Codigo.Trim() == cliente, ct) != 1)
            return "No se puede identificar de forma inequívoca al cliente en Sage.";
        var ids = consulta.ObrasOrigen.Append(consulta.ObraDestino).Select(i => i.ToString("D5")).ToArray();
        var obras = await comun.Obras.AsNoTracking().Where(o => ids.Contains(o.Codigo.Trim()) && o.Terminada != true && o.Cliente.Trim() == cliente)
            .Select(o => o.Codigo).ToListAsync(ct);
        return obras.Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == ids.Length
            ? null : "Las obras seleccionadas deben estar activas y pertenecer al mismo cliente.";
    }

    private async Task<List<FilaCambioServicioObra>> PrepararFilasAsync(ConsultaCambioServiciosObra consulta, CancellationToken ct)
    {
        var parametro = await app.Parametros.AsNoTracking().FirstOrDefaultAsync(ct);
        var estadoFinalizado = parametro?.EstadoFinalizado ?? await app.EstadosSolicitud.AsNoTracking()
            .Where(e => e.Descripcion.Contains("finalizado"))
            .Select(e => (int?)e.IdEstado).FirstOrDefaultAsync(ct);
        var solicitudes = await app.Solicitudes.AsNoTracking()
            .Where(s => estadoFinalizado.HasValue && s.Estado == estadoFinalizado.Value && consulta.ObrasOrigen.Contains(s.IdCliente))
            .ToListAsync(ct);
        var ids = solicitudes.Select(s => s.IdSolicitud).ToArray();
        var di = (await app.DocumentosDi.AsNoTracking().Where(d => ids.Contains(d.IdSolicitud)).Select(d => d.IdSolicitud).ToListAsync(ct)).ToHashSet();
        var deca = (await app.DocumentosDeCa.AsNoTracking().Where(d => ids.Contains(d.IdSolicitud)).Select(d => d.IdSolicitud).ToListAsync(ct)).ToHashSet();
        var tiques = (await app.SolicitudTiquesPesaje.AsNoTracking().Where(t => ids.Contains(t.IdSolicitud)).Select(t => t.IdSolicitud).ToListAsync(ct)).ToHashSet();
        var fotos = (await app.SolicitudFotos.AsNoTracking().Where(f => ids.Contains(f.IdSolicitud)).Select(f => f.IdSolicitud).ToListAsync(ct)).ToHashSet();
        var siguientes = (await app.Solicitudes.AsNoTracking().Where(s => s.IdSolicitudAnteriorViaje.HasValue && ids.Contains(s.IdSolicitudAnteriorViaje.Value))
            .Select(s => s.IdSolicitudAnteriorViaje!.Value).ToListAsync(ct)).ToHashSet();
        var reprogramadas = (await app.Solicitudes.AsNoTracking().Where(s => s.IdSolicitudReprogramada.HasValue && ids.Contains(s.IdSolicitudReprogramada.Value))
            .Select(s => s.IdSolicitudReprogramada!.Value).ToListAsync(ct)).ToHashSet();
        var estados = await app.EstadosSolicitud.AsNoTracking().ToDictionaryAsync(e => e.IdEstado, ct);
        var contenedores = await app.Contenedores.AsNoTracking().Where(c => c.IdObraAsignada.HasValue && consulta.ObrasOrigen.Contains(c.IdObraAsignada.Value))
            .Select(c => new { c.NumSerie, c.IdObraAsignada }).ToListAsync(ct);
        var destinoCodigo = consulta.ObraDestino.ToString("D5");
        var hoy = DateTime.Today;
        var destinoConOvp = await app.ObrasOVP.AsNoTracking().AnyAsync(o => o.IdObra.Trim() == destinoCodigo && o.RequiereOVP && o.FechaInicioOVP.HasValue && o.FechaInicioOVP.Value.Date <= hoy && (!o.FechaFinOVP.HasValue || o.FechaFinOVP.Value.Date >= hoy), ct);
        var destino = await ObtenerDestinoAsync(consulta.ObraDestino, ct);
        var codigosOrigen = consulta.ObrasOrigen.Select(id => id.ToString("D5")).ToArray();
        var tarifasOrigen = (await comun.Obras.AsNoTracking().Where(o => codigosOrigen.Contains(o.Codigo.Trim()))
            .Select(o => new { o.Codigo, o.Tarifa }).ToListAsync(ct)).ToDictionary(o => o.Codigo.Trim(), o => o.Tarifa?.Trim() ?? "", StringComparer.OrdinalIgnoreCase);
        var numerosAlbaran = solicitudes.Where(s => !string.IsNullOrWhiteSpace(s.AlbaranNumeroSage))
            .Select(s => s.AlbaranNumeroSage!.Trim()).Distinct().ToArray();
        var empresa = conexion.ObtenerEmpresa()?.CodEmpresa?.Trim() ?? "";
        var albaranes = await gestion.AlbaranesVenta.AsNoTracking()
            .Where(a => a.EMPRESA.Trim() == empresa && numerosAlbaran.Contains(a.NUMERO.Trim()))
            .Select(a => new { a.NUMERO, a.LETRA, a.FACTURA, a.FECHA_FAC, a.OBRA }).ToListAsync(ct);
        var resultado = new List<FilaCambioServicioObra>();
        foreach (var s in solicitudes.OrderByDescending(s => s.FechaTarea ?? s.FechaSolicitud).ThenBy(s => s.IdSolicitud))
        {
            estados.TryGetValue(s.Estado, out var estado);
            var serie = new[] { s.CodigoEntrega, s.CodigoAmbosEntrega, s.Codigo3Entrega, s.Codigo4Entrega, s.CodigoRecogida, s.CodigoAmbosRecogida }
                .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var contenedorEnObra = contenedores.Any(c => c.IdObraAsignada == s.IdCliente && serie.Contains(c.NumSerie.Trim()));
            var albaranFacturado = albaranes.Any(a => Iguales(a.NUMERO, s.AlbaranNumeroSage) && Iguales(a.LETRA, s.AlbaranSerieSage)
                && (!string.IsNullOrWhiteSpace(a.FACTURA) || a.FECHA_FAC.HasValue));
            var coincidentes = albaranes.Where(a => Iguales(a.NUMERO, s.AlbaranNumeroSage) && Iguales(a.LETRA, s.AlbaranSerieSage)).ToList();
            var duplicado = solicitudes.Count(x => !string.IsNullOrWhiteSpace(x.AlbaranNumeroSage) && Iguales(x.AlbaranNumeroSage, s.AlbaranNumeroSage) && Iguales(x.AlbaranSerieSage, s.AlbaranSerieSage)) > 1;
            var motivo = consulta.SoloAlbaranSage
                ? string.IsNullOrWhiteSpace(s.AlbaranSerieSage) || string.IsNullOrWhiteSpace(s.AlbaranNumeroSage) ? "Sin albarán Sage: revisar" :
                  coincidentes.Count == 1 && Iguales(coincidentes[0].OBRA, destinoCodigo) ? "Obra ya asignada" :
                  albaranFacturado ? "Albarán facturado: no se modificará" :
                  duplicado || coincidentes.Count != 1 ? "Albarán no encontrado o vinculado varias veces: revisar" :
                  !Iguales(coincidentes[0].OBRA, s.IdCliente.ToString("D5")) ? "La obra del albarán no coincide con la solicitud: revisar" : "Disponible para cambiar albarán"
                : albaranFacturado ? "Albarán facturado: no se modificará la solicitud ni el albarán" :
                destinoConOvp ? "La obra destino tiene OVP vigente: revisar individualmente" :
                s.FechaAnulacion.HasValue || estado?.Descripcion?.Contains("anulad", StringComparison.OrdinalIgnoreCase) == true ? "Solicitud anulada: revisar" :
                s.IdPeriodicidadObraEjecucion.HasValue || s.IdSolicitudReprogramada.HasValue || reprogramadas.Contains(s.IdSolicitud) ? "Servicio recurrente o reprogramado: revisar" :
                s.IdSolicitudAnteriorViaje.HasValue || siguientes.Contains(s.IdSolicitud) ? "Servicio enlazado a una cadena: revisar" :
                di.Contains(s.IdSolicitud) || deca.Contains(s.IdSolicitud) || !string.IsNullOrWhiteSpace(s.GuidDeCa) || !string.IsNullOrWhiteSpace(s.AlbaranSerieSage) || !string.IsNullOrWhiteSpace(s.AlbaranNumeroSage)
                    ? "Pendiente de implementar: " + string.Join(", ", new[] {
                        di.Contains(s.IdSolicitud) ? "regenerar DI" : null,
                        deca.Contains(s.IdSolicitud) || !string.IsNullOrWhiteSpace(s.GuidDeCa) ? "regenerar DeCA" : null,
                        !string.IsNullOrWhiteSpace(s.AlbaranSerieSage) || !string.IsNullOrWhiteSpace(s.AlbaranNumeroSage) ? "recalcular albarán Sage" : null
                    }.Where(x => x is not null)) :
                !string.IsNullOrWhiteSpace(s.FirmaPath) || !string.IsNullOrWhiteSpace(s.FirmaNombre) || !string.IsNullOrWhiteSpace(s.FirmaDni) ? "Tiene firma: revisar" :
                !string.IsNullOrWhiteSpace(s.AlbaranPlanta) || s.KgAlbaran.HasValue || tiques.Contains(s.IdSolicitud) ? "Tiene datos de pesaje: revisar" :
                fotos.Contains(s.IdSolicitud) ? "Tiene fotos asociadas: revisar" :
                s.RequiereOVP || !string.IsNullOrWhiteSpace(s.NumLicenciaOVP) || s.FechaInicioOVP.HasValue || s.FechaFinOVP.HasValue ? "Tiene datos OVP: revisar" :
                s.LatitudEntrega1.HasValue || s.LongitudEntrega1.HasValue || s.LatitudEntrega2.HasValue || s.LongitudEntrega2.HasValue || s.LatitudEntrega3.HasValue || s.LongitudEntrega3.HasValue || s.LatitudEntrega4.HasValue || s.LongitudEntrega4.HasValue ? "Tiene ubicaciones de contenedor: revisar" :
                contenedorEnObra ? "Contenedor asignado a la obra de origen: revisar" :
                estado?.EstadoServicio is EstadoServicio.RutaObra or EstadoServicio.RutaPlanta or EstadoServicio.ObraTerminadaPendientePlanta
                    || (estado?.EstadoServicio is null && (estado?.Descripcion?.Contains("iniciado", StringComparison.OrdinalIgnoreCase) == true || estado?.Descripcion?.Contains("ruta a", StringComparison.OrdinalIgnoreCase) == true)) ? "Servicio en curso: revisar" :
                destino?.Bloqueada == true ? "Disponible: la obra destino está bloqueada" :
                string.IsNullOrWhiteSpace(destino?.Fpag) || destino.Fpag.Trim() == "09" ? "Disponible: revise forma de pago o saldo de destino" : "Disponible para cambiar";
            tarifasOrigen.TryGetValue(s.IdCliente.ToString("D5"), out var tarifaOrigen);
            var albaran = string.IsNullOrWhiteSpace(s.AlbaranSerieSage) && string.IsNullOrWhiteSpace(s.AlbaranNumeroSage) ? "" : $"{s.AlbaranSerieSage?.Trim()}-{s.AlbaranNumeroSage?.Trim()}";
            resultado.Add(new FilaCambioServicioObra { IdSolicitud = s.IdSolicitud, IdObraOrigen = s.IdCliente, ObraOrigen = $"{s.IdCliente:D5} - {s.NombreObra}", TarifaOrigen = tarifaOrigen ?? "", TarifaDestino = destino?.Tarifa?.Trim() ?? "", AlbaranSage = albaran, Fecha = s.FechaTarea ?? s.FechaSolicitud, FechaActualizacion = s.FechaActualizacion, IdEstado = s.Estado, Estado = estado?.Descripcion ?? s.Estado.ToString(), Diagnostico = motivo, PuedeCambiar = motivo.StartsWith("Disponible", StringComparison.Ordinal) });
        }
        return resultado;
    }
}
