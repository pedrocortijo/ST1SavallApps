using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.Shared.Data;
using ST1Savall.API.Services;
using System.Collections.Generic;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SolicitudesController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly SageComunDbContext _comunContext;
    private readonly SageGestionDbContext _gestionContext;
    private readonly PlanificacionService _planificacionService;
    private readonly CalculoRutaSolicitudService _calculoRutaService;
    private readonly ArticulosSage50Service _articulosSage50Service;
    private readonly GeneracionAlbaranServicioService _generacionAlbaranServicioService;
    private readonly PeriodicidadObraService _periodicidadObraService;
    private readonly DeCaEmisionService _deCaService;
    internal static readonly SemaphoreSlim GeneracionAlbaranesPendientesLock = new(1, 1);

    public SolicitudesController(
        ApplicationDbContext context,
        SageComunDbContext comunContext,
        SageGestionDbContext gestionContext,
        PlanificacionService planificacionService,
        CalculoRutaSolicitudService calculoRutaService,
        ArticulosSage50Service articulosSage50Service,
        GeneracionAlbaranServicioService generacionAlbaranServicioService,
        PeriodicidadObraService periodicidadObraService,
        DeCaEmisionService deCaService)
    {
        _context = context;
        _comunContext = comunContext;
        _gestionContext = gestionContext;
        _planificacionService = planificacionService;
        _calculoRutaService = calculoRutaService;
        _articulosSage50Service = articulosSage50Service;
        _generacionAlbaranServicioService = generacionAlbaranServicioService;
        _periodicidadObraService = periodicidadObraService;
        _deCaService = deCaService;
    }

    [HttpPost("calcular-ruta")]
    public async Task<ActionResult<CalculoRutaSolicitudResultado>> CalcularRuta(
        Solicitud solicitud,
        bool forzarActualizacion = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await _calculoRutaService.CalcularYAplicarAsync(
                solicitud, forzarActualizacion, cancellationToken));
        }
        catch (ProveedorRutasException ex)
        {
            return UnprocessableEntity(new { message = ex.Message });
        }
    }

    public sealed record TramoCadenaRequest(int IdSolicitud, int? IdSolicitudAnteriorViaje);

    [HttpPost("calcular-cadena-rutas")]
    public async Task<IActionResult> CalcularCadenaRutas([FromBody] List<TramoCadenaRequest> tramos, CancellationToken ct)
    {
        if (tramos is null || tramos.Count == 0 || tramos.Select(t => t.IdSolicitud).Distinct().Count() != tramos.Count)
            return BadRequest(new { message = "La secuencia de servicios no es válida." });
        var ids = tramos.Select(t => t.IdSolicitud).ToArray();
        var registros = await _context.Solicitudes.AsNoTracking().Where(s => ids.Contains(s.IdSolicitud)).ToDictionaryAsync(s => s.IdSolicitud, ct);
        if (registros.Count != ids.Length) return NotFound(new { message = "Uno o varios servicios no existen." });
        var orden = tramos.Select(t => { var s = registros[t.IdSolicitud]; s.IdSolicitudAnteriorViaje = t.IdSolicitudAnteriorViaje; return s; }).ToList();
        if (orden.Any(s => s.IdConductor != orden[0].IdConductor || !s.IdConductor.HasValue || s.FechaAnulacion.HasValue))
            return BadRequest(new { message = "Todos los servicios deben estar asignados al mismo conductor y no estar anulados." });
        try { await _calculoRutaService.CalcularCadenaAsync(orden, ct); return Ok(orden); }
        catch (ProveedorRutasException ex) { return UnprocessableEntity(new { message = ex.Message }); }
    }

    [HttpGet("siguiente-hueco")]
    public async Task<ActionResult<PlanificacionHueco>> GetSiguienteHueco(
        int idConductor,
        DateTime fecha,
        int duracionMinutos,
        int excluirSolicitudId = 0)
    {
        return Ok(await _planificacionService.BuscarSiguienteHuecoAsync(
            idConductor, fecha, duracionMinutos, excluirSolicitudId));
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Solicitud>>> GetSolicitudes()
    {
        return await _context.Solicitudes.ToListAsync();
    }

    [HttpGet("informe")]
    public async Task<ActionResult<IEnumerable<SolicitudInforme>>> GetInforme()
    {
        var datos = await (
            from solicitud in _context.Solicitudes.AsNoTracking()
            join estado in _context.EstadosSolicitud.AsNoTracking()
                on solicitud.Estado equals estado.IdEstado into estados
            from estado in estados.DefaultIfEmpty()
            join conductor in _context.Operarios.AsNoTracking()
                on solicitud.IdConductor equals conductor.IdOperario into conductores
            from conductor in conductores.DefaultIfEmpty()
            join tarea in _context.Tareas.AsNoTracking()
                on solicitud.IdTipoTarea equals tarea.IdTarea into tareas
            from tarea in tareas.DefaultIfEmpty()
            join prioridad in _context.Prioridades.AsNoTracking()
                on solicitud.Prioridad equals prioridad.Codigo into prioridades
            from prioridad in prioridades.DefaultIfEmpty()
            select new SolicitudInforme
            {
                IdSolicitud = solicitud.IdSolicitud,
                FechaServicio = solicitud.FechaTarea ?? solicitud.FechaSolicitud,
                Estado = estado != null && estado.Descripcion != null ? estado.Descripcion : "Sin estado",
                Conductor = conductor != null && conductor.Nombre != null ? conductor.Nombre : "Sin asignar",
                TipoTarea = tarea != null ? tarea.NombreTarea : $"Tarea #{solicitud.IdTipoTarea}",
                Prioridad = prioridad != null && prioridad.Descripcion != null
                    ? prioridad.Descripcion
                    : solicitud.Prioridad.HasValue ? solicitud.Prioridad.Value.ToString() : "Sin prioridad",
                Poblacion = solicitud.PoblacionCliente ?? "Sin población",
                KgAlbaran = solicitud.KgAlbaran
            }).ToListAsync();

        return Ok(datos);
    }

    [HttpGet("con-contenedores")]
    public async Task<ActionResult<IEnumerable<Solicitud>>> GetSolicitudesConContenedores()
    {
        var solicitudes = await _context.Solicitudes
            .AsNoTracking()
            .Where(s => s.Estado != 6 && (
                !string.IsNullOrEmpty(s.CodigoEntrega) ||
                !string.IsNullOrEmpty(s.CodigoAmbosEntrega) || !string.IsNullOrEmpty(s.Codigo3Entrega) || !string.IsNullOrEmpty(s.Codigo4Entrega) ||
                !string.IsNullOrEmpty(s.CodigoRecogida) ||
                !string.IsNullOrEmpty(s.CodigoAmbosRecogida)))
            .ToListAsync();

        return Ok(solicitudes);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Solicitud>> GetSolicitud(int id)
    {
        var solicitud = await _context.Solicitudes
            .FirstOrDefaultAsync(s => s.IdSolicitud == id);
            
        if (solicitud == null) return NotFound();
        return solicitud;
    }

    [HttpPost]
    public async Task<ActionResult<Solicitud>> PostSolicitud(Solicitud solicitud, [FromQuery] bool aceptarAvisosHorario = false)
    {
        if (!CoordenadasEntregaValidas(solicitud)) return BadRequest(new { message = "Las coordenadas de entrega deben estar completas y ser válidas." });
        if (solicitud.IdCliente <= 0 && string.IsNullOrWhiteSpace(solicitud.NombreCliente))
            return BadRequest(new { message = "Debe seleccionar un cliente manual antes de dar de alta la solicitud." });

        if (solicitud.IdTipoTarea <= 0)
            return BadRequest(new { message = "El tipo de tarea es obligatorio." });

        if (await ContenedorEnEntregaYRetiradaNoPermitidoAsync(solicitud))
            return BadRequest(new { message = "Un contenedor no puede entregarse y retirarse en la misma solicitud." });
        if (TieneEntregasDuplicadas(solicitud)) return BadRequest(new { message = "No se puede seleccionar el mismo contenedor más de una vez para entrega." });

        if (!solicitud.Prioridad.HasValue || solicitud.Prioridad == 0)
        {
            solicitud.Prioridad = 3; // Baja por defecto
        }
        solicitud.NotificacionInicioVisualizada = false;
        var errorRuta = await CalcularRutaAutomaticamenteAsync(solicitud);
        if (errorRuta != null) return errorRuta;

        var errorPlanificacion = await _planificacionService.PrepararYValidarAsync(solicitud, omitirAvisosHorario: true);
        if (errorPlanificacion != null)
            return Conflict(new { message = errorPlanificacion });
        var avisosHorario = await _planificacionService.ObtenerAvisosHorarioAsync(solicitud);
        if (!aceptarAvisosHorario && avisosHorario.Count > 0)
            return Conflict(new { message = string.Join("\n", avisosHorario), avisosHorario = true });

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var estados = await _context.EstadosSolicitud.AsNoTracking().ToListAsync();
        var validEstadoIds = estados.Select(e => e.IdEstado).ToHashSet();
        SolicitudEstadoEvaluator.EvaluarYAplicarEstado(solicitud, parametro, validEstadoIds, estados);
        if (validEstadoIds.Count > 0 && !validEstadoIds.Contains(solicitud.Estado))
        {
            solicitud.Estado = validEstadoIds.First();
        }

        var idsIniciado = (await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.Descripcion.Contains("iniciado"))
            .Select(e => e.IdEstado)
            .ToListAsync()).ToHashSet();
        if (parametro?.EstadoIniciado.HasValue == true)
            idsIniciado.Add(parametro.EstadoIniciado.Value);

        if (idsIniciado.Contains(solicitud.Estado) && solicitud.IdConductor.HasValue)
        {
            var idsEstadosEnCurso = await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.EstadoServicio == EstadoServicio.RutaObra
                     || e.EstadoServicio == EstadoServicio.RutaPlanta
                     // Compatibilidad con instalaciones aún no normalizadas.
                     || (e.EstadoServicio == null
                         && (e.Descripcion!.Contains("iniciado")
                             || e.Descripcion.Contains("ruta a planta"))))
            .Select(e => e.IdEstado)
            .ToListAsync();

        var servicioIniciadoExistente = await _context.Solicitudes
                .AsNoTracking()
                .Where(s => s.IdConductor == solicitud.IdConductor.Value
                         && idsEstadosEnCurso.Contains(s.Estado)
                         && (solicitud.IdCliente <= 0 || s.IdCliente != solicitud.IdCliente))
                .Select(s => new { s.IdSolicitud })
                .FirstOrDefaultAsync();

            if (servicioIniciadoExistente != null)
            {
                return Conflict(new { message = $"El conductor ya tiene el servicio #{servicioIniciadoExistente.IdSolicitud} en curso y sin finalizar." });
            }
        }

        if (solicitud.KgAlbaran.HasValue && !solicitud.HoraPesaje.HasValue)
        {
            solicitud.HoraPesaje = new TimeSpan(DateTime.Now.Hour, DateTime.Now.Minute, 0);
        }

        _context.Solicitudes.Add(solicitud);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetSolicitud), new { id = solicitud.IdSolicitud }, solicitud);
    }

    public sealed record NuevoAvisoRequest(string? Texto);
    [HttpPost("{id}/avisos")]
    public async Task<IActionResult> AgregarAviso(int id, NuevoAvisoRequest datos)
    {
        var texto = datos.Texto?.Trim();
        if (string.IsNullOrWhiteSpace(texto)) return BadRequest();
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud is null) return NotFound();
        var parametroAviso = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var estadoFinalizadoAviso = await _context.EstadosSolicitud.AsNoTracking().Where(e => e.Descripcion.Contains("Finalizado")).Select(e => (int?)e.IdEstado).FirstOrDefaultAsync() ?? parametroAviso?.EstadoFinalizado ?? 5;
        var adminAviso = User.IsInRole("Admin") || string.Equals(User.Identity?.Name, "admin@savall.com", StringComparison.OrdinalIgnoreCase) || (User.Identity?.Name?.StartsWith("admin", StringComparison.OrdinalIgnoreCase) ?? false);
        if (solicitud.Estado == estadoFinalizadoAviso && !adminAviso) return StatusCode(StatusCodes.Status403Forbidden, new { message = "La solicitud está finalizada." });
        var aviso = $"[Aviso-Inicio]\n{texto}\n[Aviso - Fin]";
        solicitud.Observaciones = string.IsNullOrEmpty(solicitud.Observaciones) ? aviso : solicitud.Observaciones + Environment.NewLine + aviso;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> PutSolicitud(int id, Solicitud solicitud, [FromQuery] bool aceptarAvisosHorario = false)
    {
        if (!CoordenadasEntregaValidas(solicitud)) return BadRequest(new { message = "Las coordenadas de entrega deben estar completas y ser válidas." });
        if (id != solicitud.IdSolicitud) return BadRequest();
        if (solicitud.IdCliente <= 0 && string.IsNullOrWhiteSpace(solicitud.NombreCliente))
            return BadRequest(new { message = "Debe seleccionar un cliente manual antes de guardar la solicitud." });
        if (solicitud.IdTipoTarea <= 0)
            return BadRequest(new { message = "El tipo de tarea es obligatorio." });

        if (await ContenedorEnEntregaYRetiradaNoPermitidoAsync(solicitud))
            return BadRequest(new { message = "Un contenedor no puede entregarse y retirarse en la misma solicitud." });
        if (TieneEntregasDuplicadas(solicitud)) return BadRequest(new { message = "No se puede seleccionar el mismo contenedor más de una vez para entrega." });

        var solicitudAnterior = await _context.Solicitudes
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.IdSolicitud == id);
        if (solicitudAnterior == null) return NotFound();
        // Los clientes anteriores no envían estos campos; conservarlos si la línea sigue igual.
        if (string.Equals(solicitud.CodigoEntrega?.Trim(), solicitudAnterior.CodigoEntrega?.Trim(), StringComparison.OrdinalIgnoreCase) && !solicitud.LatitudEntrega1.HasValue) { solicitud.LatitudEntrega1 = solicitudAnterior.LatitudEntrega1; solicitud.LongitudEntrega1 = solicitudAnterior.LongitudEntrega1; }
        if (string.Equals(solicitud.CodigoAmbosEntrega?.Trim(), solicitudAnterior.CodigoAmbosEntrega?.Trim(), StringComparison.OrdinalIgnoreCase) && !solicitud.LatitudEntrega2.HasValue) { solicitud.LatitudEntrega2 = solicitudAnterior.LatitudEntrega2; solicitud.LongitudEntrega2 = solicitudAnterior.LongitudEntrega2; }
        if (string.Equals(solicitud.Codigo3Entrega?.Trim(), solicitudAnterior.Codigo3Entrega?.Trim(), StringComparison.OrdinalIgnoreCase) && !solicitud.LatitudEntrega3.HasValue) { solicitud.LatitudEntrega3 = solicitudAnterior.LatitudEntrega3; solicitud.LongitudEntrega3 = solicitudAnterior.LongitudEntrega3; }
        if (string.Equals(solicitud.Codigo4Entrega?.Trim(), solicitudAnterior.Codigo4Entrega?.Trim(), StringComparison.OrdinalIgnoreCase) && !solicitud.LatitudEntrega4.HasValue) { solicitud.LatitudEntrega4 = solicitudAnterior.LatitudEntrega4; solicitud.LongitudEntrega4 = solicitudAnterior.LongitudEntrega4; }
        solicitud.IdSolicitudAnteriorViaje = solicitudAnterior.IdSolicitudAnteriorViaje;

        var perteneceACadena = solicitudAnterior.IdSolicitudAnteriorViaje.HasValue ||
            await _context.Solicitudes.AsNoTracking().AnyAsync(s => s.IdSolicitudAnteriorViaje == id);
        if (perteneceACadena)
        {
            if (solicitud.IdCliente != solicitudAnterior.IdCliente || solicitud.IdTipoTarea != solicitudAnterior.IdTipoTarea ||
                solicitud.IdConductor != solicitudAnterior.IdConductor || solicitud.IdPlantaOrigen != solicitudAnterior.IdPlantaOrigen ||
                solicitud.IdPlantaDescarga != solicitudAnterior.IdPlantaDescarga || solicitud.IdPlantaRegreso != solicitudAnterior.IdPlantaRegreso ||
                solicitud.Latitud != solicitudAnterior.Latitud || solicitud.Longitud != solicitudAnterior.Longitud ||
                solicitud.FechaHoraInicioPlanificada != solicitudAnterior.FechaHoraInicioPlanificada || solicitud.FechaHoraFinPlanificada != solicitudAnterior.FechaHoraFinPlanificada ||
                solicitud.FechaTarea != solicitudAnterior.FechaTarea || solicitud.FechaAnulacion != solicitudAnterior.FechaAnulacion)
                return Conflict(new { message = "Este servicio pertenece a una cadena. Desvincúlelo y vuelva a calcularla en Programación de servicios antes de modificar su ruta, conductor u horario." });
            solicitud.IdSolicitudAnteriorViaje = solicitudAnterior.IdSolicitudAnteriorViaje;
            solicitud.DistanciaOrigenObraMetros = solicitudAnterior.DistanciaOrigenObraMetros; solicitud.DistanciaObraDescargaMetros = solicitudAnterior.DistanciaObraDescargaMetros; solicitud.DistanciaDescargaRegresoMetros = solicitudAnterior.DistanciaDescargaRegresoMetros;
            solicitud.MinutosOrigenObra = solicitudAnterior.MinutosOrigenObra; solicitud.MinutosObraDescarga = solicitudAnterior.MinutosObraDescarga; solicitud.MinutosDescargaRegreso = solicitudAnterior.MinutosDescargaRegreso;
            solicitud.DistanciaTotalMetros = solicitudAnterior.DistanciaTotalMetros; solicitud.DuracionViajeMinutos = solicitudAnterior.DuracionViajeMinutos; solicitud.DuracionOperacionMinutos = solicitudAnterior.DuracionOperacionMinutos;
            solicitud.DuracionPlanificadaMinutos = solicitudAnterior.DuracionPlanificadaMinutos; solicitud.DuracionModificadaManualmente = solicitudAnterior.DuracionModificadaManualmente;
            solicitud.LatitudOrigen = solicitudAnterior.LatitudOrigen; solicitud.LongitudOrigen = solicitudAnterior.LongitudOrigen; solicitud.LatitudObra = solicitudAnterior.LatitudObra; solicitud.LongitudObra = solicitudAnterior.LongitudObra;
            solicitud.LatitudDescarga = solicitudAnterior.LatitudDescarga; solicitud.LongitudDescarga = solicitudAnterior.LongitudDescarga; solicitud.LatitudRegreso = solicitudAnterior.LatitudRegreso; solicitud.LongitudRegreso = solicitudAnterior.LongitudRegreso;
            solicitud.FechaCalculoRuta = solicitudAnterior.FechaCalculoRuta; solicitud.ProveedorCalculoRuta = solicitudAnterior.ProveedorCalculoRuta;
        }

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var idEstadoFinalizadoPorDescripcion = await _context.EstadosSolicitud
            .AsNoTracking()
            .Where(e => e.Descripcion.Contains("Finalizado"))
            .Select(e => (int?)e.IdEstado)
            .FirstOrDefaultAsync();
        var idFinalizado = idEstadoFinalizadoPorDescripcion ?? parametro?.EstadoFinalizado ?? 5;
        if (solicitudAnterior.Estado == idFinalizado && solicitud.Estado == idFinalizado)
        {
            var isUserAdmin = User.IsInRole("Admin")
                || string.Equals(User.Identity?.Name, "admin@savall.com", StringComparison.OrdinalIgnoreCase)
                || (User.Identity?.Name != null && User.Identity.Name.StartsWith("admin", StringComparison.OrdinalIgnoreCase));

            if (!isUserAdmin)
            {
                if (!Request.Headers.TryGetValue("X-Finalized-Service-Password", out var password)
                    || string.IsNullOrWhiteSpace(password))
                    return StatusCode(StatusCodes.Status403Forbidden,
                        new { message = "La solicitud está finalizada. Debe confirmar su contraseña para modificarla." });

                var adminPassword = parametro?.AdminPassword;
                var isAdminPassValid = !string.IsNullOrEmpty(adminPassword) && password == adminPassword;

                if (!isAdminPassValid)
                    return StatusCode(StatusCodes.Status403Forbidden,
                        new { message = "La contraseña indicada no es correcta." });
            }
        }

        if (solicitudAnterior.FechaHoraInicioPlanificada != solicitud.FechaHoraInicioPlanificada)
            solicitud.NotificacionInicioVisualizada = false;

        if (!string.Equals(NormalizarObservacionesConductor(solicitudAnterior.ObservacionesConductor), NormalizarObservacionesConductor(solicitud.ObservacionesConductor), StringComparison.Ordinal))
        {
            solicitud.NotificacionInicioVisualizada = false;
            solicitud.ObservacionesConductorLeidas = false;
        }

        // La ruta de un servicio finalizado es histórica. Al editarlo no se debe
        // consultar Mapbox ni sustituir sus datos de planificación.
        if (!perteneceACadena && solicitudAnterior.Estado != idFinalizado && solicitud.Estado != idFinalizado)
        {
            var errorRuta = await CalcularRutaAutomaticamenteAsync(solicitud);
            if (errorRuta != null) return errorRuta;
        }

        var errorPlanificacion = await _planificacionService.PrepararYValidarAsync(solicitud, omitirAvisosHorario: true);
        if (errorPlanificacion != null)
            return Conflict(new { message = errorPlanificacion });
        var avisosHorario = await _planificacionService.ObtenerAvisosHorarioAsync(solicitud);
        if (!aceptarAvisosHorario && avisosHorario.Count > 0)
            return Conflict(new { message = string.Join("\n", avisosHorario), avisosHorario = true });

        var validEstadoIds = (await _context.EstadosSolicitud.Select(e => e.IdEstado).ToListAsync()).ToHashSet();
        var idsIniciado = (await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.Descripcion.Contains("iniciado"))
            .Select(e => e.IdEstado)
            .ToListAsync()).ToHashSet();
        if (parametro?.EstadoIniciado.HasValue == true)
            idsIniciado.Add(parametro.EstadoIniciado.Value);

        var idAdjudicado = parametro?.EstadoAdjudicado ?? 9;
        int idNoSeguir = 4;
        var idReprogramado = parametro?.EstadoReprogramacion ?? 6;

        if (solicitudAnterior.Estado == idAdjudicado && solicitud.Estado != idAdjudicado && solicitud.Estado != idNoSeguir && solicitud.Estado != idReprogramado && !solicitud.FechaAnulacion.HasValue && solicitud.MotivoReprogramacion is not > 0)
        {
            solicitud.FechaPrevista = null;
            solicitud.FechaTarea = null;
            solicitud.FechaHoraInicioPlanificada = null;
            solicitud.FechaHoraFinPlanificada = null;
        }

        var estados = await _context.EstadosSolicitud.AsNoTracking().ToListAsync();
        SolicitudEstadoEvaluator.EvaluarYAplicarEstado(solicitud, parametro, validEstadoIds, estados);
        if (validEstadoIds.Count > 0 && !validEstadoIds.Contains(solicitud.Estado))
        {
            solicitud.Estado = validEstadoIds.First();
        }

        if (idsIniciado.Contains(solicitud.Estado) && solicitud.IdConductor.HasValue)
        {
            var idsEstadosEnCurso = await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.EstadoServicio == EstadoServicio.RutaObra
                     || e.EstadoServicio == EstadoServicio.RutaPlanta
                     // Compatibilidad con instalaciones aún no normalizadas.
                     || (e.EstadoServicio == null
                         && (e.Descripcion!.Contains("iniciado")
                             || e.Descripcion.Contains("ruta a planta"))))
            .Select(e => e.IdEstado)
            .ToListAsync();

        var servicioIniciadoExistente = await _context.Solicitudes
                .AsNoTracking()
                .Where(s => s.IdConductor == solicitud.IdConductor.Value
                         && s.IdSolicitud != id
                         && idsEstadosEnCurso.Contains(s.Estado)
                         && (solicitud.IdCliente <= 0 || s.IdCliente != solicitud.IdCliente))
                .Select(s => new { s.IdSolicitud })
                .FirstOrDefaultAsync();

            if (servicioIniciadoExistente != null)
            {
                return Conflict(new { message = $"El conductor ya tiene el servicio #{servicioIniciadoExistente.IdSolicitud} en curso y sin finalizar." });
            }
        }

        if (solicitud.KgAlbaran.HasValue && !solicitud.HoraPesaje.HasValue)
        {
            solicitud.HoraPesaje = new TimeSpan(DateTime.Now.Hour, DateTime.Now.Minute, 0);
        }

        _context.Entry(solicitud).State = EntityState.Modified;
        if (solicitudAnterior.Estado != idFinalizado && solicitud.Estado == idFinalizado)
            await ActualizarEstadosContenedores(solicitud);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!SolicitudExists(id)) return NotFound();
            throw;
        }
        return NoContent();
    }

    private static string NormalizarObservacionesConductor(string? texto) =>
        (texto ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    public sealed record LecturaObservacionesRequest(bool Leidas, string? Observaciones);

    [HttpPut("{id}/lectura-observaciones-conductor")]
    public async Task<IActionResult> ActualizarLecturaObservaciones(int id, LecturaObservacionesRequest datos)
    {
        var solicitud = await _context.Solicitudes.FirstOrDefaultAsync(s => s.IdSolicitud == id);
        if (solicitud is null) return NotFound();
        if (!string.Equals(NormalizarObservacionesConductor(solicitud.ObservacionesConductor), NormalizarObservacionesConductor(datos.Observaciones), StringComparison.Ordinal))
            return Conflict(new { message = "Las observaciones han cambiado. Actualice la solicitud antes de marcarlas como leídas." });

        solicitud.ObservacionesConductorLeidas = datos.Leidas;
        await _context.SaveChangesAsync();
        return Ok(new { leidas = solicitud.ObservacionesConductorLeidas });
    }

    [HttpPut("planificacion-lote")]
    public async Task<IActionResult> GuardarPlanificacionLote(
        [FromBody] List<ActualizacionPlanificacionSolicitud> cambios, [FromQuery] bool aceptarAvisosHorario = false)
    {
        if (cambios.Count == 0)
            return BadRequest(new { message = "No hay servicios para guardar." });

        await using var transaccion = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);

        var ids = cambios.Select(c => c.IdSolicitud).ToList();
        if (ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Count)
            return BadRequest(new { message = "La lista de servicios no es válida." });

        var solicitudes = await _context.Solicitudes
            .Where(s => ids.Contains(s.IdSolicitud))
            .ToListAsync();
        if (solicitudes.Count != ids.Count)
            return NotFound(new { message = "Uno o varios servicios ya no existen." });

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var idEstadoFinalizadoPorDescripcion = await _context.EstadosSolicitud
            .AsNoTracking()
            .Where(e => e.Descripcion.Contains("Finalizado"))
            .Select(e => (int?)e.IdEstado)
            .FirstOrDefaultAsync();
        var idFinalizado = idEstadoFinalizadoPorDescripcion ?? parametro?.EstadoFinalizado ?? 5;
        if (solicitudes.Any(s => s.Estado == idFinalizado))
            return Conflict(new { message = "No se puede reprogramar un servicio finalizado." });

        var cambiosPorId = cambios.ToDictionary(c => c.IdSolicitud);
        foreach (var solicitud in solicitudes)
        {
            var cambio = cambiosPorId[solicitud.IdSolicitud];
            solicitud.IdConductor = cambio.IdConductor;
            solicitud.FechaTarea = cambio.FechaTarea;
            solicitud.FechaPrevista = cambio.FechaPrevista;
            solicitud.FechaHoraInicioPlanificada = cambio.FechaHoraInicioPlanificada;
            solicitud.FechaHoraFinPlanificada = cambio.FechaHoraFinPlanificada;
            solicitud.DuracionPlanificadaMinutos = cambio.DuracionPlanificadaMinutos;
            solicitud.Estado = cambio.Estado;
            solicitud.FechaActualizacion = DateTime.Now;
            solicitud.NotificacionInicioVisualizada = false;
            if (cambio.RutaCalculada is { } ruta)
            {
                if (ruta.IdSolicitud != solicitud.IdSolicitud) return BadRequest(new { message = "La ruta no corresponde al servicio." });
                solicitud.IdSolicitudAnteriorViaje = ruta.IdSolicitudAnteriorViaje;
                solicitud.DistanciaOrigenObraMetros = ruta.DistanciaOrigenObraMetros; solicitud.DistanciaObraDescargaMetros = ruta.DistanciaObraDescargaMetros; solicitud.DistanciaDescargaRegresoMetros = ruta.DistanciaDescargaRegresoMetros;
                solicitud.MinutosOrigenObra = ruta.MinutosOrigenObra; solicitud.MinutosObraDescarga = ruta.MinutosObraDescarga; solicitud.MinutosDescargaRegreso = ruta.MinutosDescargaRegreso;
                solicitud.DistanciaTotalMetros = ruta.DistanciaTotalMetros; solicitud.DuracionViajeMinutos = ruta.DuracionViajeMinutos; solicitud.DuracionOperacionMinutos = ruta.DuracionOperacionMinutos;
                solicitud.LatitudOrigen = ruta.LatitudOrigen; solicitud.LongitudOrigen = ruta.LongitudOrigen; solicitud.LatitudObra = ruta.LatitudObra; solicitud.LongitudObra = ruta.LongitudObra;
                solicitud.LatitudDescarga = ruta.LatitudDescarga; solicitud.LongitudDescarga = ruta.LongitudDescarga; solicitud.LatitudRegreso = ruta.LatitudRegreso; solicitud.LongitudRegreso = ruta.LongitudRegreso;
                solicitud.FechaCalculoRuta = ruta.FechaCalculoRuta; solicitud.ProveedorCalculoRuta = ruta.ProveedorCalculoRuta; solicitud.DuracionModificadaManualmente = ruta.DuracionModificadaManualmente;
            }
        }

        if (solicitudes.Where(s => s.IdSolicitudAnteriorViaje.HasValue).GroupBy(s => s.IdSolicitudAnteriorViaje).Any(g => g.Count() > 1))
            return Conflict(new { message = "Un servicio no puede ser el anterior de dos servicios de la misma cadena." });
        foreach (var solicitud in solicitudes.Where(s => s.IdSolicitudAnteriorViaje.HasValue))
        {
            var anterior = solicitudes.FirstOrDefault(s => s.IdSolicitud == solicitud.IdSolicitudAnteriorViaje);
            if (anterior is null || anterior.IdSolicitud == solicitud.IdSolicitud || anterior.IdConductor != solicitud.IdConductor ||
                !anterior.FechaHoraFinPlanificada.HasValue || !solicitud.FechaHoraInicioPlanificada.HasValue ||
                anterior.FechaHoraFinPlanificada.Value > solicitud.FechaHoraInicioPlanificada.Value ||
                anterior.FechaHoraFinPlanificada.Value.Date != solicitud.FechaHoraInicioPlanificada.Value.Date)
                return Conflict(new { message = $"El enlace del servicio #{solicitud.IdSolicitud} no coincide con el servicio anterior del lote." });
        }

        var errorPlanificacion = await _planificacionService.PrepararYValidarLoteAsync(solicitudes);
        if (errorPlanificacion != null)
            return Conflict(new { message = errorPlanificacion });

        var avisosHorario = new List<string>();
        foreach (var solicitud in solicitudes)
            avisosHorario.AddRange((await _planificacionService.ObtenerAvisosHorarioAsync(solicitud))
                .Select(aviso => $"Servicio #{solicitud.IdSolicitud}: {aviso}"));
        if (!aceptarAvisosHorario && avisosHorario.Count > 0)
            return Conflict(new { message = string.Join("\n", avisosHorario), avisosHorario = true });

        var estados = await _context.EstadosSolicitud.AsNoTracking().ToListAsync();
        var validEstadoIds = estados.Select(e => e.IdEstado).ToHashSet();
        foreach (var solicitud in solicitudes)
            SolicitudEstadoEvaluator.EvaluarYAplicarEstado(solicitud, parametro, validEstadoIds, estados);

        await _context.SaveChangesAsync();
        await transaccion.CommitAsync();
        return NoContent();
    }

    [HttpPut("asignar-conductor-lote")]
    public async Task<IActionResult> AsignarConductorLote([FromBody] AsignacionConductorLoteRequest solicitud)
    {
        if (!solicitud.IdConductor.HasValue || solicitud.IdsSolicitudes.Count == 0)
            return BadRequest(new { message = "Debe indicar un conductor y al menos un servicio." });

        var ids = solicitud.IdsSolicitudes.Distinct().ToList();
        if (ids.Any(id => id <= 0) || ids.Count != solicitud.IdsSolicitudes.Count)
            return BadRequest(new { message = "La lista de servicios no es válida." });

        var servicios = await _context.Solicitudes.Where(s => ids.Contains(s.IdSolicitud) && !s.IdConductor.HasValue).ToListAsync();
        if (servicios.Count != ids.Count)
            return Conflict(new { message = "Uno o varios servicios ya están asignados a un conductor o no existen. Recargue la lista antes de continuar." });

        var conductor = await _context.Operarios.AsNoTracking()
            .FirstOrDefaultAsync(o => o.IdOperario == solicitud.IdConductor.Value);
        if (conductor?.IdPlanta is not > 0)
            return BadRequest(new { message = "El conductor seleccionado no tiene una planta asignada." });

        var duracionOperacionPorDefecto = await _context.Parametros.AsNoTracking()
            .Select(p => (int?)p.DuracionOperacionServicioMinutos)
            .FirstOrDefaultAsync() ?? 60;
        if (duracionOperacionPorDefecto <= 0)
            duracionOperacionPorDefecto = 60;

        var rutasRecalculadas = 0;
        foreach (var servicio in servicios)
        {
            servicio.IdConductor = solicitud.IdConductor.Value;
            // La planta del conductor se propone como central de origen, reciclaje y regreso.
            servicio.IdPlantaOrigen = conductor.IdPlanta;
            servicio.IdPlantaDescarga = conductor.IdPlanta;
            servicio.IdPlantaRegreso = conductor.IdPlanta;
            servicio.DuracionOperacionMinutos ??= duracionOperacionPorDefecto;
            if (servicio.DuracionPlanificadaMinutos.GetValueOrDefault() <= 0)
                servicio.DuracionPlanificadaMinutos = servicio.DuracionOperacionMinutos;
            servicio.FechaActualizacion = DateTime.Now;
            servicio.NotificacionInicioVisualizada = false;

            // Cada solicitud conserva sus propias plantas. Recalculamos sus tramos
            // individualmente para no reutilizar la ruta de otra planta.
            if (CalculoRutaSolicitudService.TieneDatosCompletos(servicio))
            {
                try
                {
                    await _calculoRutaService.CalcularYAplicarAsync(servicio, forzarActualizacion: true);
                    rutasRecalculadas++;
                }
                catch (ProveedorRutasException)
                {
                    // La asignación no debe impedirse si una solicitud carece de datos
                    // geográficos válidos; podrá completarse desde su edición.
                }
            }
        }

        await _context.SaveChangesAsync();
        return Ok(new { rutasRecalculadas });
    }
    [HttpPut("{id:int}/liberar-programacion")]
    public async Task<IActionResult> LiberarProgramacion(int id)
    {
        var servicio = await _context.Solicitudes.FindAsync(id);
        if (servicio == null)
            return NotFound();
        if (servicio.IdSolicitudAnteriorViaje.HasValue || await _context.Solicitudes.AnyAsync(s => s.IdSolicitudAnteriorViaje == id))
            return Conflict(new { message = "Desvincule el servicio de la cadena y vuelva a calcularla antes de liberarlo." });

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var estadoPendiente = parametro?.EstadoPendiente
            ?? await _context.EstadosSolicitud.AsNoTracking()
                .Where(e => e.Descripcion.Contains("pendiente"))
                .Select(e => (int?)e.IdEstado)
                .FirstOrDefaultAsync()
            ?? 1;

        servicio.IdConductor = null;
        servicio.FechaTarea = null;
        servicio.FechaPrevista = null;
        servicio.FechaHoraInicioPlanificada = null;
        servicio.FechaHoraFinPlanificada = null;
        servicio.Estado = estadoPendiente;
        servicio.FechaActualizacion = DateTime.Now;
        servicio.NotificacionInicioVisualizada = false;

        await _context.SaveChangesAsync();
        return NoContent();
    }
    [HttpPost("marcar-notificaciones-inicio-visualizadas")]
    public async Task<IActionResult> MarcarNotificacionesInicioVisualizadas([FromBody] List<int> idsSolicitudes)
    {
        if (idsSolicitudes.Count == 0) return NoContent();

        var solicitudes = await _context.Solicitudes
            .Where(s => idsSolicitudes.Contains(s.IdSolicitud))
            .ToListAsync();
        foreach (var solicitud in solicitudes)
            solicitud.NotificacionInicioVisualizada = true;

        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id}/iniciar")]
    public async Task<IActionResult> IniciarSolicitud(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var idsIniciado = await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.Descripcion.Contains("iniciado"))
            .Select(e => e.IdEstado)
            .ToListAsync();
        if (parametro?.EstadoIniciado.HasValue == true && !idsIniciado.Contains(parametro.EstadoIniciado.Value))
            idsIniciado.Add(parametro.EstadoIniciado.Value);

        if (idsIniciado.Count == 0)
            return BadRequest(new { message = "No hay un estado de servicio iniciado configurado." });

        if (!solicitud.IdConductor.HasValue)
            return BadRequest(new { message = "El servicio no tiene un conductor asignado." });

        if (solicitud.IdSolicitudAnteriorViaje.HasValue)
        {
            var anterior = await _context.Solicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.IdSolicitud == solicitud.IdSolicitudAnteriorViaje.Value);
            var estadoAnterior = anterior == null ? null : await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.IdEstado == anterior.Estado);
            var anteriorFinalizado = estadoAnterior?.EstadoServicio == EstadoServicio.RutaFinalizada
                || (estadoAnterior?.EstadoServicio == null && estadoAnterior?.Descripcion?.Contains("finalizado", StringComparison.OrdinalIgnoreCase) == true);
            var anteriorEnMismaObra = anterior != null && solicitud.IdCliente > 0 && anterior.IdCliente == solicitud.IdCliente
                && (estadoAnterior?.EstadoServicio == EstadoServicio.RutaObra || (estadoAnterior?.EstadoServicio == null && estadoAnterior?.Descripcion?.Contains("iniciado", StringComparison.OrdinalIgnoreCase) == true));
            if (anterior == null || anterior.IdConductor != solicitud.IdConductor ||
                (estadoAnterior?.EstadoServicio != EstadoServicio.ObraTerminadaPendientePlanta && !anteriorFinalizado && !anteriorEnMismaObra))
                return Conflict(new { message = "Primero debe terminar la obra del servicio anterior enlazado." });
        }

        var tareaInicio = await _context.Tareas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTarea == solicitud.IdTipoTarea);
        if (tareaInicio == null)
            return BadRequest(new { message = "No se ha encontrado el tipo de tarea del servicio." });

        var entregasPendientes = new List<string>();
        if (tareaInicio.Entrega1 && string.IsNullOrWhiteSpace(solicitud.CodigoEntrega)) entregasPendientes.Add(" • Número de serie de Entrega [1]");
        if (tareaInicio.Entrega2 && string.IsNullOrWhiteSpace(solicitud.CodigoAmbosEntrega)) entregasPendientes.Add(" • Número de serie de Entrega [2]");
        if (tareaInicio.Entrega3 && string.IsNullOrWhiteSpace(solicitud.Codigo3Entrega)) entregasPendientes.Add(" • Número de serie de Entrega [3]");
        if (tareaInicio.Entrega4 && string.IsNullOrWhiteSpace(solicitud.Codigo4Entrega)) entregasPendientes.Add(" • Número de serie de Entrega [4]");
        if (entregasPendientes.Count > 0)
            return BadRequest(new { message = $"Debe indicar el contenedor antes de iniciar la ruta a obra:{Environment.NewLine}{string.Join(Environment.NewLine, entregasPendientes)}." });

        var idsEstadosEnCurso = await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.EstadoServicio == EstadoServicio.RutaObra
                     || e.EstadoServicio == EstadoServicio.RutaPlanta
                     // Compatibilidad con instalaciones aún no normalizadas.
                     || (e.EstadoServicio == null
                         && (e.Descripcion!.Contains("iniciado")
                             || e.Descripcion.Contains("ruta a planta"))))
            .Select(e => e.IdEstado)
            .ToListAsync();

        var servicioIniciadoExistente = await _context.Solicitudes
            .AsNoTracking()
            .Where(s => s.IdConductor == solicitud.IdConductor.Value
                     && s.IdSolicitud != id
                     && idsEstadosEnCurso.Contains(s.Estado)
                     && (solicitud.IdCliente <= 0 || s.IdCliente != solicitud.IdCliente))
            .Select(s => new { s.IdSolicitud })
            .FirstOrDefaultAsync();

        if (servicioIniciadoExistente != null)
        {
            return Conflict(new { message = $"El conductor ya tiene el servicio #{servicioIniciadoExistente.IdSolicitud} en curso y sin finalizar." });
        }

        var estadoIniciado = parametro?.EstadoIniciado ?? idsIniciado.First();
        solicitud.Estado = estadoIniciado;
        await _context.SaveChangesAsync();

        // Normativa DeCA: Si la tarea incluye entrega/colocación de contenedor,
        // generar el documento de control previo a salir de la base hacia la obra.
        if (tareaInicio.Entrega1 || tareaInicio.Entrega2 || tareaInicio.Entrega3 || tareaInicio.Entrega4)
        {
            var urlBase = $"{Request.Scheme}://{Request.Host}";
            await _deCaService.EmitirDeCaAsync(solicitud.IdSolicitud, "ENTREGA", urlBase);
        }

        return NoContent();
    }

    [HttpPost("{id}/cancelar-inicio")]
    public async Task<IActionResult> CancelarInicioSolicitud(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var estadoIniciado = parametro?.EstadoIniciado
            ?? await _context.EstadosSolicitud.AsNoTracking()
                .Where(e => e.Descripcion.Contains("iniciado"))
                .Select(e => (int?)e.IdEstado)
                .FirstOrDefaultAsync();
        var estadoAsignado = parametro?.EstadoAdjudicado
            ?? await _context.EstadosSolicitud.AsNoTracking()
                .Where(e => e.Descripcion.Contains("asignad") || e.Descripcion.Contains("adjudicad"))
                .Select(e => (int?)e.IdEstado)
                .FirstOrDefaultAsync();

        if (!estadoIniciado.HasValue || !estadoAsignado.HasValue)
            return BadRequest(new { message = "No hay estados de servicio iniciado y asignado configurados." });
        if (solicitud.Estado != estadoIniciado.Value)
            return Conflict(new { message = "Solo se puede cancelar el inicio de un servicio iniciado." });

        solicitud.Estado = estadoAsignado.Value;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id}/regresar-planta")]
    public Task<IActionResult> RegresarAPlanta(int id) => TerminarObraAsync(id, false);

    [HttpPost("{id}/continuar-siguiente-obra")]
    public Task<IActionResult> ContinuarSiguienteObra(int id) => TerminarObraAsync(id, true);

    private async Task<IActionResult> TerminarObraAsync(int id, bool continuar)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();
        var siguientes = await _context.Solicitudes.AsNoTracking().Where(s => s.IdSolicitudAnteriorViaje == id && !s.FechaAnulacion.HasValue).ToListAsync();
        if (continuar && (siguientes.Count != 1 || siguientes[0].IdConductor != solicitud.IdConductor))
            return Conflict(new { message = "No existe un único servicio siguiente válido para este conductor. Revise la programación." });
        if (!continuar && siguientes.Count > 0)
            return Conflict(new { message = "Este servicio continúa en otra obra; utilice Continuar a la siguiente obra." });
        var estadoActual = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.IdEstado == solicitud.Estado);
        var estadoPlanta = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e =>
            e.EstadoServicio == EstadoServicio.RutaPlanta || e.Descripcion!.Contains("ruta a planta"));
        if (estadoActual?.EstadoServicio != EstadoServicio.RutaObra
            && estadoActual?.Descripcion?.Contains("iniciado", StringComparison.OrdinalIgnoreCase) != true)
            return Conflict(new { message = "Solo se puede iniciar el regreso a planta desde una ruta a obra." });
        if (estadoPlanta == null)
        {
            var siguienteIdEstado = (await _context.EstadosSolicitud
                .Select(e => (int?)e.IdEstado)
                .MaxAsync() ?? 0) + 1;
            estadoPlanta = new EstadoSolicitud
            {
                IdEstado = siguienteIdEstado,
                Descripcion = "Ruta a Planta",
                BgColor = "#f58220",
                TextColor = "#ffffff",
                EstadoServicio = EstadoServicio.RutaPlanta
            };
            _context.EstadosSolicitud.Add(estadoPlanta);
            await _context.SaveChangesAsync();
        }

        var tarea = await _context.Tareas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTarea == solicitud.IdTipoTarea);
        if (tarea == null) return BadRequest(new { message = "No se ha encontrado el tipo de tarea del servicio." });
        var datosPendientes = new List<string>();
        if (!tarea.NoSavall)
        {
            if (string.IsNullOrWhiteSpace(solicitud.FirmaPath) || !System.IO.File.Exists(solicitud.FirmaPath)) datosPendientes.Add(" • Firma");
            if (string.IsNullOrWhiteSpace(solicitud.FirmaNombre)) datosPendientes.Add(" • Nombre del firmante");
            if (string.IsNullOrWhiteSpace(solicitud.FirmaDni)) datosPendientes.Add(" • DNI del firmante");
            if (!await TieneFotoEntregaORecogidaAsync(solicitud.IdSolicitud)) datosPendientes.Add(" • Foto de la entrega o recogida");
        }
        if ((tarea.Recoger1 || tarea.Recoger2) && string.IsNullOrWhiteSpace(solicitud.TipoResiduo)) datosPendientes.Add(" • Tipo de residuo");
        if (tarea.Entrega1 && string.IsNullOrWhiteSpace(solicitud.CodigoEntrega)) datosPendientes.Add(" • Número de serie de Entrega [1]");
        if (tarea.Entrega2 && string.IsNullOrWhiteSpace(solicitud.CodigoAmbosEntrega)) datosPendientes.Add(" • Número de serie de Entrega [2]");
        if (tarea.Entrega3 && string.IsNullOrWhiteSpace(solicitud.Codigo3Entrega)) datosPendientes.Add(" • Número de serie de Entrega [3]");
        if (tarea.Entrega4 && string.IsNullOrWhiteSpace(solicitud.Codigo4Entrega)) datosPendientes.Add(" • Número de serie de Entrega [4]");
        if (tarea.Recoger1 && string.IsNullOrWhiteSpace(solicitud.CodigoRecogida)) datosPendientes.Add(" • Número de serie de Retirada [1]");
        if (tarea.Recoger2 && string.IsNullOrWhiteSpace(solicitud.CodigoAmbosRecogida)) datosPendientes.Add(" • Número de serie de Retirada [2]");
        if (datosPendientes.Count > 0) return BadRequest(new { message = $"Debe cumplimentar:{Environment.NewLine}{string.Join(Environment.NewLine, datosPendientes)}." });

        // KgAlbaran y los datos propios de planta se completan posteriormente en planta.
        if (continuar)
        {
            if (!tarea.Recoger1 && !tarea.Recoger2 && (tarea.Entrega1 || tarea.Entrega2 || tarea.Entrega3 || tarea.Entrega4))
            {
                var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
                var finalizado = parametro?.EstadoFinalizado ?? await _context.EstadosSolicitud.AsNoTracking()
                    .Where(e => e.EstadoServicio == EstadoServicio.RutaFinalizada || e.Descripcion!.Contains("finalizado"))
                    .Select(e => (int?)e.IdEstado).FirstOrDefaultAsync();
                if (!finalizado.HasValue) return BadRequest(new { message = "No hay un estado finalizado configurado." });
                solicitud.Estado = finalizado.Value;
                await ActualizarEstadosContenedores(solicitud);
            }
            else
            {
                await DbInitializer.AsegurarEstadoObraTerminadaAsync(_context);
                var pendiente = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.EstadoServicio == EstadoServicio.ObraTerminadaPendientePlanta);
                if (pendiente == null) return BadRequest(new { message = "No está configurado el estado de obra terminada pendiente de planta." });
                solicitud.Estado = pendiente.IdEstado;
            }
        }
        else solicitud.Estado = estadoPlanta.IdEstado;
        await _context.SaveChangesAsync();

        if (continuar && !tarea.Recoger1 && !tarea.Recoger2 && (tarea.Entrega1 || tarea.Entrega2 || tarea.Entrega3 || tarea.Entrega4))
            await _periodicidadObraService.RegistrarServicioRealizadoAsync(solicitud);

        // Solo los servicios que recogen contenedor transportan residuos hacia planta.
        // Una entrega pura puede cerrar su ruta, pero no debe generar un DeCA de retirada.
        if (tarea.Recoger1 || tarea.Recoger2)
        {
            var urlBase = $"{Request.Scheme}://{Request.Host}";
            await _deCaService.EmitirDeCaAsync(solicitud.IdSolicitud, "RETIRADA", urlBase);
        }

        return NoContent();
    }

    [HttpPost("{id}/volver-servicio-anterior")]
    public async Task<IActionResult> VolverServicioAnterior(int id)
    {
        await using var transaccion = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var actual = await _context.Solicitudes.FindAsync(id);
        if (actual?.IdSolicitudAnteriorViaje is not int idAnterior) return NotFound(new { message = "Este servicio no tiene un servicio anterior enlazado." });
        var anterior = await _context.Solicitudes.FindAsync(idAnterior);
        if (anterior is null || actual.FechaAnulacion.HasValue || anterior.FechaAnulacion.HasValue || anterior.IdConductor != actual.IdConductor || !actual.IdConductor.HasValue)
            return Conflict(new { message = "La cadena de servicios ya no es válida." });
        var estados = await _context.EstadosSolicitud.AsNoTracking().ToListAsync();
        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var estadoActual = estados.FirstOrDefault(e => e.IdEstado == actual.Estado);
        var estadoAnterior = estados.FirstOrDefault(e => e.IdEstado == anterior.Estado);
        var asignado = parametro?.EstadoAdjudicado ?? estados.FirstOrDefault(e => e.EstadoServicio == EstadoServicio.RutaSinIniciar || e.Descripcion?.Contains("asignad", StringComparison.OrdinalIgnoreCase) == true)?.IdEstado;
        var iniciado = parametro?.EstadoIniciado ?? estados.FirstOrDefault(e => e.EstadoServicio == EstadoServicio.RutaObra || e.Descripcion?.Contains("iniciado", StringComparison.OrdinalIgnoreCase) == true)?.IdEstado;
        if (!asignado.HasValue || !iniciado.HasValue) return BadRequest(new { message = "No están configurados los estados de servicio asignado e iniciado." });
        if (actual.Estado != asignado && actual.Estado != iniciado)
            return Conflict(new { message = "Solo se puede volver al anterior mientras el servicio actual está sin iniciar o en ruta a obra." });
        var tareaAnterior = await _context.Tareas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTarea == anterior.IdTipoTarea);
        var anteriorFinalizado = estadoAnterior?.EstadoServicio == EstadoServicio.RutaFinalizada
            || (estadoAnterior?.EstadoServicio == null && estadoAnterior?.Descripcion?.Contains("finalizado", StringComparison.OrdinalIgnoreCase) == true);
        var entregaFinalizada = anteriorFinalizado && tareaAnterior != null
            && (tareaAnterior.Entrega1 || tareaAnterior.Entrega2 || tareaAnterior.Entrega3 || tareaAnterior.Entrega4) && !tareaAnterior.Recoger1 && !tareaAnterior.Recoger2;
        if (estadoAnterior?.EstadoServicio != EstadoServicio.ObraTerminadaPendientePlanta && !entregaFinalizada)
            return Conflict(new { message = "El servicio anterior no está en un estado que permita regresar." });
        var idsEnCurso = estados.Where(e => e.EstadoServicio == EstadoServicio.RutaObra || e.EstadoServicio == EstadoServicio.RutaPlanta).Select(e => e.IdEstado).ToArray();
        if (await _context.Solicitudes.AnyAsync(s => s.IdConductor == actual.IdConductor && s.IdSolicitud != actual.IdSolicitud && s.IdSolicitud != anterior.IdSolicitud && idsEnCurso.Contains(s.Estado)))
            return Conflict(new { message = "El conductor tiene otro servicio en curso." });
        actual.Estado = asignado.Value;
        anterior.Estado = iniciado.Value;
        await _context.SaveChangesAsync();
        await transaccion.CommitAsync();
        return NoContent();
    }
    [HttpPost("{id}/cancelar-planta")]
    public async Task<IActionResult> CancelarRutaPlanta(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();
        var actual = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.IdEstado == solicitud.Estado);
        if (actual?.EstadoServicio != EstadoServicio.RutaPlanta && actual?.Descripcion?.Contains("ruta a planta", StringComparison.OrdinalIgnoreCase) != true)
            return Conflict(new { message = "Solo se puede cancelar una ruta a planta." });
        var rutaObra = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.EstadoServicio == EstadoServicio.RutaObra || e.Descripcion!.Contains("iniciado"));
        if (rutaObra == null) return BadRequest(new { message = "No hay un estado configurado para Ruta a Obra." });
        solicitud.Estado = rutaObra.IdEstado;
        await _context.SaveChangesAsync();
        return NoContent();
    }
    [HttpPost("{id}/finalizar")]
    public async Task<ActionResult<ResultadoFinalizacionServicio>> FinalizarSolicitud(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var estadoIniciado = parametro?.EstadoIniciado
            ?? await _context.EstadosSolicitud.AsNoTracking()
                .Where(e => e.Descripcion.Contains("iniciado"))
                .Select(e => (int?)e.IdEstado)
                .FirstOrDefaultAsync();
        var estadoFinalizado = parametro?.EstadoFinalizado
            ?? await _context.EstadosSolicitud.AsNoTracking()
                .Where(e => e.Descripcion.Contains("finalizado"))
                .Select(e => (int?)e.IdEstado)
                .FirstOrDefaultAsync();

        if (!estadoIniciado.HasValue || !estadoFinalizado.HasValue)
            return BadRequest(new { message = "No hay estados de servicio iniciado y finalizado configurados." });
        var estadoRutaActual = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.IdEstado == solicitud.Estado);
        if (estadoRutaActual?.EstadoServicio == EstadoServicio.ObraTerminadaPendientePlanta)
        {
            var actualId = solicitud.IdSolicitud;
            var visitados = new HashSet<int> { actualId };
            Solicitud? ultimo = null;
            while (true)
            {
                var siguientes = await _context.Solicitudes.AsNoTracking().Where(s => s.IdSolicitudAnteriorViaje == actualId && !s.FechaAnulacion.HasValue).ToListAsync();
                if (siguientes.Count != 1 || siguientes[0].IdConductor != solicitud.IdConductor || !visitados.Add(siguientes[0].IdSolicitud))
                    return Conflict(new { message = "La cadena de servicios no es válida. Revise la programación." });
                ultimo = siguientes[0];
                actualId = ultimo.IdSolicitud;
                if (!await _context.Solicitudes.AsNoTracking().AnyAsync(s => s.IdSolicitudAnteriorViaje == actualId && !s.FechaAnulacion.HasValue)) break;
            }
            var estadoUltimo = await _context.EstadosSolicitud.AsNoTracking().FirstOrDefaultAsync(e => e.IdEstado == ultimo.Estado);
            if (estadoUltimo?.EstadoServicio != EstadoServicio.RutaPlanta && estadoUltimo?.EstadoServicio != EstadoServicio.RutaFinalizada)
                return Conflict(new { message = "El último servicio de la cadena aún no está en ruta a planta." });
        }
        else if (estadoRutaActual?.EstadoServicio != EstadoServicio.RutaPlanta
            && estadoRutaActual?.Descripcion?.Contains("ruta a planta", StringComparison.OrdinalIgnoreCase) != true)
            return Conflict(new { message = "Solo se puede finalizar un servicio en ruta a planta." });
        var tarea = await _context.Tareas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTarea == solicitud.IdTipoTarea);
        if (tarea == null)
            return BadRequest(new { message = "No se ha encontrado el tipo de tarea del servicio." });
        var datosPendientes = new List<string>();
        if (!tarea.NoSavall)
        {
            if (string.IsNullOrWhiteSpace(solicitud.FirmaPath) || !System.IO.File.Exists(solicitud.FirmaPath)) datosPendientes.Add(" • Firma");
            if (string.IsNullOrWhiteSpace(solicitud.FirmaNombre)) datosPendientes.Add(" • Nombre del firmante");
            if (string.IsNullOrWhiteSpace(solicitud.FirmaDni)) datosPendientes.Add(" • DNI del firmante");
            if (!await TieneFotoEntregaORecogidaAsync(solicitud.IdSolicitud)) datosPendientes.Add(" • Foto de la entrega o recogida");
        }

        var requiereBascula = (tarea.Recoger1 || tarea.Recoger2) && tarea.CreaAlbaran;
        if (requiereBascula)
        {
            if (string.IsNullOrWhiteSpace(solicitud.TipoResiduo)) datosPendientes.Add(" • Tipo de residuo");
            if (string.IsNullOrWhiteSpace(solicitud.AlbaranPlanta)) datosPendientes.Add(" • número de albarán de planta");
            if (!solicitud.FechaPesaje.HasValue) datosPendientes.Add(" • Fecha de pesaje");
            if (!solicitud.KgAlbaran.HasValue || solicitud.KgAlbaran.Value <= 0) datosPendientes.Add(" • Kg neto");
            if (!solicitud.HoraPesaje.HasValue) datosPendientes.Add(" • Hora de pesaje");
        }

        if (tarea.Entrega1 && string.IsNullOrWhiteSpace(solicitud.CodigoEntrega)) datosPendientes.Add(" • Número de serie de Entrega [1]");
        if (tarea.Entrega2 && string.IsNullOrWhiteSpace(solicitud.CodigoAmbosEntrega)) datosPendientes.Add(" • Número de serie de Entrega [2]");
        if (tarea.Entrega3 && string.IsNullOrWhiteSpace(solicitud.Codigo3Entrega)) datosPendientes.Add(" • Número de serie de Entrega [3]");
        if (tarea.Entrega4 && string.IsNullOrWhiteSpace(solicitud.Codigo4Entrega)) datosPendientes.Add(" • Número de serie de Entrega [4]");
        if (tarea.Recoger1 && string.IsNullOrWhiteSpace(solicitud.CodigoRecogida)) datosPendientes.Add(" • Número de serie de Retirada [1]");
        if (tarea.Recoger2 && string.IsNullOrWhiteSpace(solicitud.CodigoAmbosRecogida)) datosPendientes.Add(" • Número de serie de Retirada [2]");
        if (datosPendientes.Count > 0)
            return BadRequest(new { message = $"Debe cumplimentar:{Environment.NewLine}{string.Join(Environment.NewLine, datosPendientes)}." });


        solicitud.Estado = estadoFinalizado.Value;
        await ActualizarEstadosContenedores(solicitud);
        await _context.SaveChangesAsync();
        await _periodicidadObraService.RegistrarServicioRealizadoAsync(solicitud);
        return Ok(new ResultadoFinalizacionServicio
        {
            AlbaranGenerado = string.IsNullOrWhiteSpace(solicitud.AlbaranSerieSage) == false
                && string.IsNullOrWhiteSpace(solicitud.AlbaranNumeroSage) == false,
            Serie = solicitud.AlbaranSerieSage,
            Numero = solicitud.AlbaranNumeroSage,
            Aviso = null
        });
    }

    private async Task<bool> TieneFotoEntregaORecogidaAsync(int idSolicitud)
    {
        var rutasFotos = await _context.SolicitudFotos
            .AsNoTracking()
            .Where(foto => foto.IdSolicitud == idSolicitud)
            .Select(foto => foto.RutaArchivo)
            .ToListAsync();

        return rutasFotos.Any(ruta => !string.IsNullOrWhiteSpace(ruta) && System.IO.File.Exists(ruta));
    }

    [HttpPost("generar-albaranes-pendientes")]
    public async Task<IActionResult> GenerarAlbaranesPendientes()
    {
        if (!await GeneracionAlbaranesPendientesLock.WaitAsync(0))
            return Ok(new { revisados = 0, generados = 0, pendientes = 0, enProceso = true });

        try
        {
            var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
            var estadoFinalizado = parametro?.EstadoFinalizado
                ?? await _context.EstadosSolicitud.AsNoTracking()
                    .Where(e => e.Descripcion.Contains("finalizado"))
                    .Select(e => (int?)e.IdEstado)
                    .FirstOrDefaultAsync();

            if (!estadoFinalizado.HasValue)
                return BadRequest(new { message = "No hay un estado finalizado configurado." });

            var tareasConAlbaran = await _context.Tareas.AsNoTracking()
                .Where(t => t.CreaAlbaran)
                .Select(t => t.IdTarea)
                .ToListAsync();
            if (tareasConAlbaran.Count == 0)
                return Ok(new { revisados = 0, generados = 0, pendientes = 0 });

            // Se limita cada ejecución para que el refresco de Inicio siga siendo ágil.
            var solicitudesPendientes = await _context.Solicitudes
                .Where(s => s.Estado == estadoFinalizado.Value
                    && tareasConAlbaran.Contains(s.IdTipoTarea)
                    && !string.IsNullOrWhiteSpace(s.AlbaranPlanta)
                    && (string.IsNullOrWhiteSpace(s.AlbaranSerieSage)
                        || string.IsNullOrWhiteSpace(s.AlbaranNumeroSage)))
                .OrderBy(s => s.FechaTarea ?? s.FechaSolicitud)
                .ThenBy(s => s.IdSolicitud)
                .Take(10)
                .ToListAsync();

            var generados = 0;
            foreach (var solicitud in solicitudesPendientes)
            {
                var resultado = await _generacionAlbaranServicioService.GenerarAsync(solicitud);
                if (!resultado.Generado)
                    continue;

                solicitud.AlbaranSerieSage = resultado.Serie;
                solicitud.AlbaranNumeroSage = resultado.Numero;
                await _context.SaveChangesAsync();
                generados++;
            }

            return Ok(new
            {
                revisados = solicitudesPendientes.Count,
                generados,
                pendientes = solicitudesPendientes.Count - generados
            });
        }
        finally
        {
            GeneracionAlbaranesPendientesLock.Release();
        }
    }
    [HttpPost("{id}/cancelar-finalizacion")]
    public async Task<IActionResult> CancelarFinalizacionSolicitud(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var idsIniciado = await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.Descripcion.Contains("iniciado"))
            .Select(e => e.IdEstado)
            .ToListAsync();
        if (parametro?.EstadoIniciado.HasValue == true && !idsIniciado.Contains(parametro.EstadoIniciado.Value))
            idsIniciado.Add(parametro.EstadoIniciado.Value);

        var estadoFinalizado = parametro?.EstadoFinalizado
            ?? await _context.EstadosSolicitud.AsNoTracking()
                .Where(e => e.Descripcion.Contains("finalizado"))
                .Select(e => (int?)e.IdEstado)
                .FirstOrDefaultAsync();

        if (idsIniciado.Count == 0 || !estadoFinalizado.HasValue)
            return BadRequest(new { message = "No hay estados de servicio iniciado y finalizado configurados." });
        if (solicitud.Estado != estadoFinalizado.Value)
            return Conflict(new { message = "Solo se puede cancelar la finalización de un servicio finalizado." });

        if (solicitud.IdConductor.HasValue)
        {
            var idsEstadosEnCurso = await _context.EstadosSolicitud.AsNoTracking()
            .Where(e => e.EstadoServicio == EstadoServicio.RutaObra
                     || e.EstadoServicio == EstadoServicio.RutaPlanta
                     // Compatibilidad con instalaciones aún no normalizadas.
                     || (e.EstadoServicio == null
                         && (e.Descripcion!.Contains("iniciado")
                             || e.Descripcion.Contains("ruta a planta"))))
            .Select(e => e.IdEstado)
            .ToListAsync();

        var servicioIniciadoExistente = await _context.Solicitudes
                .AsNoTracking()
                .Where(s => s.IdConductor == solicitud.IdConductor.Value
                         && s.IdSolicitud != id
                         && idsEstadosEnCurso.Contains(s.Estado)
                         && (solicitud.IdCliente <= 0 || s.IdCliente != solicitud.IdCliente))
                .Select(s => new { s.IdSolicitud })
                .FirstOrDefaultAsync();

            if (servicioIniciadoExistente != null)
            {
                return Conflict(new { message = $"No se puede reanudar el servicio porque el conductor ya tiene el servicio #{servicioIniciadoExistente.IdSolicitud} en curso y sin finalizar." });
            }
        }

        var estadoIniciado = parametro?.EstadoIniciado ?? idsIniciado.First();
        solicitud.Estado = estadoIniciado;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id}/generar-albaran-sage")]
    public async Task<ActionResult<ResultadoFinalizacionServicio>> GenerarAlbaranSage(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(solicitud.AlbaranSerieSage)
            && !string.IsNullOrWhiteSpace(solicitud.AlbaranNumeroSage))
            return Conflict(new { message = "El servicio ya tiene un albarán Sage asociado." });

        var resultado = await _generacionAlbaranServicioService.GenerarAsync(solicitud);
        if (resultado.Generado)
        {
            solicitud.AlbaranSerieSage = resultado.Serie;
            solicitud.AlbaranNumeroSage = resultado.Numero;
            await _context.SaveChangesAsync();
        }

        return Ok(new ResultadoFinalizacionServicio
        {
            AlbaranGenerado = resultado.Generado,
            Serie = resultado.Serie,
            Numero = resultado.Numero,
            Aviso = resultado.Error
        });
    }

    [HttpPut("{id}/datos-firma")]
    public async Task<IActionResult> ActualizarDatosFirma(int id, [FromBody] DatosFirmaSolicitudRequest datos)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        var solicitudAnterior = new Solicitud
        {
            CodigoEntrega = solicitud.CodigoEntrega,
            CodigoAmbosEntrega = solicitud.CodigoAmbosEntrega,
            Codigo3Entrega = solicitud.Codigo3Entrega,
            Codigo4Entrega = solicitud.Codigo4Entrega,
            CodigoRecogida = solicitud.CodigoRecogida,
            CodigoAmbosRecogida = solicitud.CodigoAmbosRecogida
        };

        if (datos.GuardarCoordenadas)
        {
            if (datos.Latitud is < -90 or > 90 || datos.Longitud is < -180 or > 180)
                return BadRequest(new { message = "Las coordenadas GPS no son válidas." });
            solicitud.Latitud = datos.Latitud;
            solicitud.Longitud = datos.Longitud;
            solicitud.LatitudObra = datos.Latitud;
            solicitud.LongitudObra = datos.Longitud;
            solicitud.CoordenadasGPS = datos.Latitud.HasValue && datos.Longitud.HasValue
                ? $"{datos.Latitud.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)},{datos.Longitud.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)}"
                : null;
        }
        solicitud.AlbaranPlanta = datos.AlbaranPlanta?.Trim();
        solicitud.KgAlbaran = datos.KgAlbaran;
        solicitud.FechaPesaje = datos.FechaPesaje?.Date;
        if (datos.HoraPesaje.HasValue)
        {
            solicitud.HoraPesaje = datos.HoraPesaje;
        }
        else if (solicitud.KgAlbaran.HasValue && !solicitud.HoraPesaje.HasValue)
        {
            solicitud.HoraPesaje = new TimeSpan(DateTime.Now.Hour, DateTime.Now.Minute, 0);
        }
        solicitud.TipoResiduo = datos.TipoResiduo?.Trim();
        if (!string.IsNullOrWhiteSpace(solicitud.TipoResiduo)
            && !await _articulosSage50Service.EsArticuloContenedorAsync(solicitud.TipoResiduo))
            return BadRequest(new { message = "El tipo de residuo seleccionado no corresponde a un artículo válido de Sage 50." });
        solicitud.FirmaNombre = datos.FirmaNombre?.Trim();
        solicitud.FirmaDni = datos.FirmaDni?.Trim();
        var observacionesConductor = datos.ObservacionesConductor?.Trim();
        if (!string.Equals(NormalizarObservacionesConductor(solicitud.ObservacionesConductor), NormalizarObservacionesConductor(observacionesConductor), StringComparison.Ordinal))
            solicitud.ObservacionesConductorLeidas = false;
        solicitud.ObservacionesConductor = observacionesConductor;
        solicitud.CodigoEntrega = datos.CodigoEntrega?.Trim();
        solicitud.CodigoAmbosEntrega = datos.CodigoAmbosEntrega?.Trim();
        solicitud.Codigo3Entrega = datos.Codigo3Entrega?.Trim();
        solicitud.Codigo4Entrega = datos.Codigo4Entrega?.Trim();
        solicitud.CodigoRecogida = datos.CodigoRecogida?.Trim();
        solicitud.CodigoAmbosRecogida = datos.CodigoAmbosRecogida?.Trim();
        if (!string.Equals(solicitudAnterior.CodigoEntrega?.Trim(), solicitud.CodigoEntrega, StringComparison.OrdinalIgnoreCase)) { solicitud.LatitudEntrega1 = null; solicitud.LongitudEntrega1 = null; }
        if (!string.Equals(solicitudAnterior.CodigoAmbosEntrega?.Trim(), solicitud.CodigoAmbosEntrega, StringComparison.OrdinalIgnoreCase)) { solicitud.LatitudEntrega2 = null; solicitud.LongitudEntrega2 = null; }
        if (!string.Equals(solicitudAnterior.Codigo3Entrega?.Trim(), solicitud.Codigo3Entrega, StringComparison.OrdinalIgnoreCase)) { solicitud.LatitudEntrega3 = null; solicitud.LongitudEntrega3 = null; }
        if (!string.Equals(solicitudAnterior.Codigo4Entrega?.Trim(), solicitud.Codigo4Entrega, StringComparison.OrdinalIgnoreCase)) { solicitud.LatitudEntrega4 = null; solicitud.LongitudEntrega4 = null; }
        if (datos.GuardarCoordenadasEntrega)
        {
            solicitud.LatitudEntrega1 = datos.LatitudEntrega1; solicitud.LongitudEntrega1 = datos.LongitudEntrega1;
            solicitud.LatitudEntrega2 = datos.LatitudEntrega2; solicitud.LongitudEntrega2 = datos.LongitudEntrega2;
            solicitud.LatitudEntrega3 = datos.LatitudEntrega3; solicitud.LongitudEntrega3 = datos.LongitudEntrega3;
            solicitud.LatitudEntrega4 = datos.LatitudEntrega4; solicitud.LongitudEntrega4 = datos.LongitudEntrega4;
            if (!CoordenadasEntregaValidas(solicitud)) return BadRequest(new { message = "Las coordenadas de entrega deben estar completas y ser válidas." });
        }
        if (await ContenedorEnEntregaYRetiradaNoPermitidoAsync(solicitud)) return BadRequest(new { message = "Un contenedor no puede entregarse y retirarse en la misma solicitud." });
        if (TieneEntregasDuplicadas(solicitud)) return BadRequest(new { message = "No se puede seleccionar el mismo contenedor más de una vez para entrega." });
        if (solicitud.IdCliente > 0)
        {
            var seriesEntrega = new[] { solicitud.CodigoEntrega, solicitud.CodigoAmbosEntrega, solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }
                .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var serie in seriesEntrega)
            {
                var contenedor = await _context.Contenedores.FirstOrDefaultAsync(c => c.NumSerie == serie);
                if (contenedor is null)
                    return BadRequest(new { message = $"No se encuentra el contenedor {serie}." });
                if (contenedor.IdSolicitudAsignada.HasValue && contenedor.IdSolicitudAsignada != solicitud.IdSolicitud)
                    return Conflict(new { message = $"El contenedor {serie} está asignado a otra solicitud." });
                if (!string.Equals(contenedor.EstadoFisico, "Disponible", StringComparison.OrdinalIgnoreCase) &&
                    (contenedor.IdObraAsignada.HasValue || contenedor.IdSolicitudAsignada.HasValue) &&
                    !(solicitud.IdCliente > 0 ? contenedor.IdObraAsignada == solicitud.IdCliente : contenedor.IdSolicitudAsignada == solicitud.IdSolicitud))
                    return Conflict(new { message = $"El contenedor {serie} está asignado a otra obra o solicitud." });
                if (!contenedor.IdObraAsignada.HasValue && !contenedor.IdSolicitudAsignada.HasValue && !string.Equals(contenedor.EstadoFisico, "Disponible", StringComparison.OrdinalIgnoreCase))
                    return Conflict(new { message = $"No se puede asignar el contenedor {serie}: no está disponible y su ubicación no está confirmada." });
                contenedor.IdObraAsignada = solicitud.IdCliente > 0 ? solicitud.IdCliente : null;
                contenedor.IdSolicitudAsignada = solicitud.IdCliente > 0 ? null : solicitud.IdSolicitud;
                contenedor.EstadoFisico = "Entregado";
            }
        }
        else
        {
            var seriesEntrega = new[] { solicitud.CodigoEntrega, solicitud.CodigoAmbosEntrega, solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }
                .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var serie in seriesEntrega)
            {
                var contenedor = await _context.Contenedores.FirstOrDefaultAsync(c => c.NumSerie == serie);
                if (contenedor?.IdSolicitudAsignada is int idAsignada && idAsignada != solicitud.IdSolicitud)
                    return Conflict(new { message = $"El contenedor {serie} está asignado a otra solicitud." });
            }
        }
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id}/di-asociado")]
    public async Task<IActionResult> ObtenerDiAsociado(int id)
    {
        if (!await _context.Solicitudes.AnyAsync(s => s.IdSolicitud == id)) return NotFound();
        var documento = await _context.DocumentosDi.AsNoTracking()
            .Where(d => d.IdSolicitud == id).Select(d => new { d.Id, d.Numero }).FirstOrDefaultAsync();
        return Ok(new { existe = documento != null, id = documento?.Id, numero = documento?.Numero });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteSolicitud(int id, [FromQuery] int? confirmarIdDi = null)
    {
        await using var transaccion = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();
        if (solicitud.IdSolicitudAnteriorViaje.HasValue || await _context.Solicitudes.AnyAsync(s => s.IdSolicitudAnteriorViaje == id))
            return Conflict(new { message = "Desvincule el servicio y vuelva a calcular la cadena antes de eliminarlo." });
        var documento = await _context.DocumentosDi.FirstOrDefaultAsync(d => d.IdSolicitud == id);
        if (documento != null && confirmarIdDi != documento.Id)
            return Conflict(new { message = "El servicio tiene un DI asociado. Confirme su eliminación junto con el servicio.", diAsociado = true });
        if (documento == null && confirmarIdDi.HasValue)
            return Conflict(new { message = "El DI asociado ha cambiado. Vuelva a comprobar antes de eliminar." });
        if (documento != null)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM DocumentosDiHistorial WHERE IdDocumentoDi = {documento.Id}");
            _context.DocumentosDi.Remove(documento);
            await _context.SaveChangesAsync();
        }
        _context.Solicitudes.Remove(solicitud);
        await _context.SaveChangesAsync();
        await transaccion.CommitAsync();
        return NoContent();
    }

    [HttpGet("firmantes-obra/{idObra:int}")]
    public async Task<IActionResult> ObtenerFirmantesObra(int idObra)
    {
        if (idObra <= 0) return BadRequest();
        var firmantes = await _context.FirmantesObra.AsNoTracking().Where(f => f.IdObra == idObra)
            .OrderBy(f => f.Nombre).Select(f => new { f.Nombre, f.Dni }).ToListAsync();
        return Ok(firmantes);
    }

    [HttpPost("{id}/firma")]
    public async Task<IActionResult> GuardarFirma(int id, [FromBody] FirmaSolicitudRequest firma)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        if (string.IsNullOrWhiteSpace(firma.ImagenBase64))
            return BadRequest(new { message = "No se ha recibido la imagen de la firma." });
        var nombreFirmante = firma.Nombre?.Trim();
        var dniFirmante = firma.Dni?.Trim();
        if (string.IsNullOrWhiteSpace(nombreFirmante) || nombreFirmante.Length > 50 || dniFirmante?.Length > 25)
            return BadRequest(new { message = "Indique un nombre de firmante válido y un DNI de hasta 25 caracteres." });

        var pathFirmas = await _context.Parametros.AsNoTracking()
            .Select(p => p.PathFirmas)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(pathFirmas))
            return BadRequest(new { message = "Configure la ruta de firmas en Parámetros antes de guardar una firma." });

        byte[] imagen;
        try
        {
            var contenidoBase64 = firma.ImagenBase64.Contains(',')
                ? firma.ImagenBase64[(firma.ImagenBase64.IndexOf(',') + 1)..]
                : firma.ImagenBase64;
            imagen = Convert.FromBase64String(contenidoBase64);
        }
        catch (FormatException)
        {
            return BadRequest(new { message = "El formato de la imagen de firma no es válido." });
        }

        try
        {
            Directory.CreateDirectory(pathFirmas);
            var rutaFirma = Path.Combine(pathFirmas, $"{solicitud.IdSolicitud}.png");
            await System.IO.File.WriteAllBytesAsync(rutaFirma, imagen);

            solicitud.FirmaNombre = nombreFirmante;
            solicitud.FirmaDni = dniFirmante;
            solicitud.FirmaPath = rutaFirma;
            if (solicitud.IdCliente > 0)
            {
                var nombreNormalizado = nombreFirmante.ToUpperInvariant();
                var firmante = await _context.FirmantesObra.FirstOrDefaultAsync(f => f.IdObra == solicitud.IdCliente && f.NombreNormalizado == nombreNormalizado);
                if (firmante is null)
                    _context.FirmantesObra.Add(new FirmanteObra { IdObra = solicitud.IdCliente, Nombre = nombreFirmante, NombreNormalizado = nombreNormalizado, Dni = dniFirmante });
                else { firmante.Nombre = nombreFirmante; firmante.Dni = dniFirmante; }
            }
            await _context.SaveChangesAsync();
            return NoContent();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = $"No se ha podido guardar la firma en la ruta configurada: {ex.Message}" });
        }
    }

    [HttpGet("{id}/firma")]
    public async Task<IActionResult> ObtenerFirma(int id)
    {
        var firmaPath = await _context.Solicitudes.AsNoTracking()
            .Where(s => s.IdSolicitud == id)
            .Select(s => s.FirmaPath)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(firmaPath) || !System.IO.File.Exists(firmaPath)) return NotFound();

        return File(await System.IO.File.ReadAllBytesAsync(firmaPath), "image/png");
    }

    [HttpDelete("{id}/firma")]
    public async Task<IActionResult> EliminarFirma(int id)
    {
        var solicitud = await _context.Solicitudes.FindAsync(id);
        if (solicitud == null) return NotFound();

        if (!string.IsNullOrWhiteSpace(solicitud.FirmaPath) && System.IO.File.Exists(solicitud.FirmaPath))
            System.IO.File.Delete(solicitud.FirmaPath);

        solicitud.FirmaNombre = null;
        solicitud.FirmaDni = null;
        solicitud.FirmaPath = null;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id}/fotos")]
    public async Task<ActionResult<IEnumerable<SolicitudFoto>>> ObtenerFotos(int id)
    {
        if (!await _context.Solicitudes.AnyAsync(s => s.IdSolicitud == id)) return NotFound();
        return await _context.SolicitudFotos.AsNoTracking()
            .Where(f => f.IdSolicitud == id)
            .OrderByDescending(f => f.FechaCreacion)
            .ToListAsync();
    }

    [HttpGet("{id}/fotos/{idFoto}")]
    public async Task<IActionResult> ObtenerFoto(int id, int idFoto)
    {
        var foto = await _context.SolicitudFotos.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == idFoto && f.IdSolicitud == id);
        if (foto == null || !System.IO.File.Exists(foto.RutaArchivo)) return NotFound();

        return File(await System.IO.File.ReadAllBytesAsync(foto.RutaArchivo), "image/jpeg");
    }

    [HttpGet("{id}/fotos/{idFoto}/miniatura")]
    public async Task<IActionResult> ObtenerMiniaturaFoto(int id, int idFoto)
    {
        var foto = await _context.SolicitudFotos.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == idFoto && f.IdSolicitud == id);
        if (foto == null || !System.IO.File.Exists(foto.RutaArchivo)) return NotFound();

        await using var input = System.IO.File.OpenRead(foto.RutaArchivo);
        using var imagen = await Image.LoadAsync(input);
        imagen.Mutate(context => context.Resize(new ResizeOptions
        {
            Size = new Size(360, 360),
            Mode = ResizeMode.Max
        }));

        await using var output = new MemoryStream();
        await imagen.SaveAsJpegAsync(output, new JpegEncoder { Quality = 75 });
        return File(output.ToArray(), "image/jpeg");
    }

    [HttpPost("{id}/fotos")]
    public async Task<ActionResult<SolicitudFoto>> GuardarFoto(int id, [FromBody] FotoSolicitudRequest foto)
    {
        if (!await _context.Solicitudes.AnyAsync(s => s.IdSolicitud == id)) return NotFound();
        if (string.IsNullOrWhiteSpace(foto.ImagenBase64))
            return BadRequest(new { message = "No se ha recibido ninguna foto." });

        byte[] imagen;
        try
        {
            var contenidoBase64 = foto.ImagenBase64.Contains(',')
                ? foto.ImagenBase64[(foto.ImagenBase64.IndexOf(',') + 1)..]
                : foto.ImagenBase64;
            imagen = Convert.FromBase64String(contenidoBase64);
        }
        catch (FormatException)
        {
            return BadRequest(new { message = "El formato de la foto no es válido." });
        }

        if (imagen.Length == 0 || imagen.Length > 10 * 1024 * 1024)
            return BadRequest(new { message = "La foto debe tener un tamaño máximo de 10 MB." });

        var parametro = await _context.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var rutaBaseFotos = !string.IsNullOrWhiteSpace(parametro?.PathImagenes)
            ? parametro.PathImagenes
            : parametro?.PathFirmas;

        if (string.IsNullOrWhiteSpace(rutaBaseFotos))
            return BadRequest(new { message = "Configure la ruta de imágenes en Parámetros antes de guardar fotos." });

        try
        {
            var carpetaFotos = Path.Combine(rutaBaseFotos, id.ToString());
            Directory.CreateDirectory(carpetaFotos);
            var rutaArchivo = Path.Combine(carpetaFotos, $"{Guid.NewGuid():N}.jpg");
            await System.IO.File.WriteAllBytesAsync(rutaArchivo, imagen);

            var nuevaFoto = new SolicitudFoto
            {
                IdSolicitud = id,
                RutaArchivo = rutaArchivo,
                NombreArchivo = foto.NombreArchivo?.Trim(),
                FechaCreacion = DateTime.Now
            };
            _context.SolicitudFotos.Add(nuevaFoto);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(ObtenerFoto), new { id, idFoto = nuevaFoto.Id }, nuevaFoto);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = $"No se ha podido guardar la foto en la ruta configurada: {ex.Message}" });
        }
    }

    [HttpDelete("{id}/fotos/{idFoto}")]
    public async Task<IActionResult> EliminarFoto(int id, int idFoto)
    {
        var foto = await _context.SolicitudFotos.FirstOrDefaultAsync(f => f.Id == idFoto && f.IdSolicitud == id);
        if (foto == null) return NotFound();

        if (System.IO.File.Exists(foto.RutaArchivo)) System.IO.File.Delete(foto.RutaArchivo);
        _context.SolicitudFotos.Remove(foto);
        await _context.SaveChangesAsync();
        return NoContent();
    }

    private async Task ActualizarEstadosContenedores(Solicitud solicitud)
    {
        foreach (var codigo in new[] { solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var contenedor = await _context.Contenedores.FirstOrDefaultAsync(c => c.NumSerie == codigo);
            if (contenedor != null) { contenedor.EstadoFisico = "Entregado"; contenedor.IdObraAsignada = solicitud.IdCliente > 0 ? solicitud.IdCliente : null; contenedor.IdSolicitudAsignada = solicitud.IdCliente > 0 ? null : solicitud.IdSolicitud; }
        }
        if (!string.IsNullOrEmpty(solicitud.CodigoEntrega))
        {
            var contenedorEntrega = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitud.CodigoEntrega);
            if (contenedorEntrega != null)
            {
                contenedorEntrega.EstadoFisico = "Entregado";
                contenedorEntrega.IdObraAsignada = solicitud.IdCliente > 0 ? solicitud.IdCliente : null;
                contenedorEntrega.IdSolicitudAsignada = solicitud.IdCliente > 0 ? null : solicitud.IdSolicitud;
                _context.Entry(contenedorEntrega).State = EntityState.Modified;
            }
        }

        if (!string.IsNullOrEmpty(solicitud.CodigoRecogida))
        {
            var contenedorRecogida = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitud.CodigoRecogida);
            if (contenedorRecogida != null)
            {
                contenedorRecogida.EstadoFisico = "Disponible";
                contenedorRecogida.IdObraAsignada = null;
                contenedorRecogida.IdSolicitudAsignada = null;
                _context.Entry(contenedorRecogida).State = EntityState.Modified;
            }
        }

        if (!string.IsNullOrEmpty(solicitud.CodigoAmbosEntrega))
        {
            var contenedorEntrega = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitud.CodigoAmbosEntrega);
            if (contenedorEntrega != null)
            {
                contenedorEntrega.EstadoFisico = "Entregado";
                contenedorEntrega.IdObraAsignada = solicitud.IdCliente > 0 ? solicitud.IdCliente : null;
                contenedorEntrega.IdSolicitudAsignada = solicitud.IdCliente > 0 ? null : solicitud.IdSolicitud;
                _context.Entry(contenedorEntrega).State = EntityState.Modified;
            }
        }

        if (!string.IsNullOrEmpty(solicitud.CodigoAmbosRecogida))
        {
            var contenedorRecogida = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitud.CodigoAmbosRecogida);
            if (contenedorRecogida != null)
            {
                contenedorRecogida.EstadoFisico = "Disponible";
                contenedorRecogida.IdObraAsignada = null;
                contenedorRecogida.IdSolicitudAsignada = null;
                _context.Entry(contenedorRecogida).State = EntityState.Modified;
            }
        }
        // La retirada es el último movimiento cuando el mismo contenedor figura en ambos.
        var entregas = new[] { solicitud.CodigoEntrega, solicitud.CodigoAmbosEntrega, solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var codigo in new[] { solicitud.CodigoRecogida, solicitud.CodigoAmbosRecogida }
            .Where(c => !string.IsNullOrWhiteSpace(c) && entregas.Contains(c.Trim())).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var contenedor = await _context.Contenedores.FirstOrDefaultAsync(c => c.NumSerie == codigo);
            if (contenedor is null) continue;
            contenedor.EstadoFisico = "Disponible";
            contenedor.IdObraAsignada = null;
            contenedor.IdSolicitudAsignada = null;
        }
    }

    public sealed class AsignacionConductorLoteRequest
    {
        public int? IdConductor { get; init; }
        public List<int> IdsSolicitudes { get; init; } = [];
    }
    public sealed class FirmaSolicitudRequest
    {
        public string? Nombre { get; init; }
        public string? Dni { get; init; }
        public string? ImagenBase64 { get; init; }
    }

    public sealed class DatosFirmaSolicitudRequest
    {
        public bool GuardarCoordenadasEntrega { get; init; }
        public decimal? LatitudEntrega1 { get; init; } public decimal? LongitudEntrega1 { get; init; }
        public decimal? LatitudEntrega2 { get; init; } public decimal? LongitudEntrega2 { get; init; }
        public decimal? LatitudEntrega3 { get; init; } public decimal? LongitudEntrega3 { get; init; }
        public decimal? LatitudEntrega4 { get; init; } public decimal? LongitudEntrega4 { get; init; }
        public bool GuardarCoordenadas { get; init; }
        public decimal? Latitud { get; init; }
        public decimal? Longitud { get; init; }
        public string? AlbaranPlanta { get; init; }
        public int? KgAlbaran { get; init; }
        public DateTime? FechaPesaje { get; init; }
        public TimeSpan? HoraPesaje { get; init; }
        public string? TipoResiduo { get; init; }
        public string? FirmaNombre { get; init; }
        public string? FirmaDni { get; init; }
        public string? ObservacionesConductor { get; init; }
        public string? CodigoEntrega { get; init; }
        public string? CodigoAmbosEntrega { get; init; }
        public string? Codigo3Entrega { get; init; }
        public string? Codigo4Entrega { get; init; }
        public string? CodigoRecogida { get; init; }
        public string? CodigoAmbosRecogida { get; init; }
    }

    public sealed class FotoSolicitudRequest
    {
        public string? NombreArchivo { get; init; }
        public string? ImagenBase64 { get; init; }
    }

    private async Task RestaurarEstadosContenedoresEliminados(Solicitud solicitudAnterior, Solicitud solicitudActual)
    {
        var entregasActuales = new[] { solicitudActual.CodigoEntrega, solicitudActual.CodigoAmbosEntrega, solicitudActual.Codigo3Entrega, solicitudActual.Codigo4Entrega };
        foreach (var codigo in new[] { solicitudAnterior.Codigo3Entrega, solicitudAnterior.Codigo4Entrega }.Where(c => !string.IsNullOrWhiteSpace(c) && !entregasActuales.Contains(c, StringComparer.OrdinalIgnoreCase)))
        {
            var contenedor = await _context.Contenedores.FirstOrDefaultAsync(c => c.NumSerie == codigo);
            if (contenedor != null) { contenedor.EstadoFisico = "Disponible"; contenedor.IdObraAsignada = null; contenedor.IdSolicitudAsignada = null; }
        }
        if (!string.IsNullOrWhiteSpace(solicitudAnterior.CodigoEntrega)
            && !entregasActuales.Contains(solicitudAnterior.CodigoEntrega, StringComparer.OrdinalIgnoreCase))
        {
            var contenedorEntrega = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitudAnterior.CodigoEntrega);
            if (contenedorEntrega != null)
            {
                contenedorEntrega.EstadoFisico = "Disponible";
                contenedorEntrega.IdObraAsignada = null;
                contenedorEntrega.IdSolicitudAsignada = null;
            }
        }

        if (!string.IsNullOrWhiteSpace(solicitudAnterior.CodigoRecogida)
            && !string.Equals(solicitudAnterior.CodigoRecogida, solicitudActual.CodigoRecogida, StringComparison.OrdinalIgnoreCase))
        {
            var contenedorRecogida = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitudAnterior.CodigoRecogida);
            if (contenedorRecogida != null)
            {
                contenedorRecogida.EstadoFisico = "Entregado";
                contenedorRecogida.IdObraAsignada = solicitudActual.IdCliente > 0 ? solicitudActual.IdCliente : null;
                contenedorRecogida.IdSolicitudAsignada = solicitudActual.IdCliente > 0 ? null : solicitudActual.IdSolicitud;
            }
        }

        if (!string.IsNullOrWhiteSpace(solicitudAnterior.CodigoAmbosEntrega)
            && !entregasActuales.Contains(solicitudAnterior.CodigoAmbosEntrega, StringComparer.OrdinalIgnoreCase))
        {
            var contenedorEntrega = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitudAnterior.CodigoAmbosEntrega);
            if (contenedorEntrega != null)
            {
                contenedorEntrega.EstadoFisico = "Disponible";
                contenedorEntrega.IdObraAsignada = null;
                contenedorEntrega.IdSolicitudAsignada = null;
            }
        }

        if (!string.IsNullOrWhiteSpace(solicitudAnterior.CodigoAmbosRecogida)
            && !string.Equals(solicitudAnterior.CodigoAmbosRecogida, solicitudActual.CodigoAmbosRecogida, StringComparison.OrdinalIgnoreCase))
        {
            var contenedorRecogida = await _context.Contenedores
                .FirstOrDefaultAsync(c => c.NumSerie == solicitudAnterior.CodigoAmbosRecogida);
            if (contenedorRecogida != null)
            {
                contenedorRecogida.EstadoFisico = "Entregado";
                contenedorRecogida.IdObraAsignada = solicitudActual.IdCliente > 0 ? solicitudActual.IdCliente : null;
                contenedorRecogida.IdSolicitudAsignada = solicitudActual.IdCliente > 0 ? null : solicitudActual.IdSolicitud;
            }
        }
    }

    private bool SolicitudExists(int id)
    {
        return _context.Solicitudes.Any(e => e.IdSolicitud == id);
    }

    private static bool CoordenadasEntregaValidas(Solicitud s)
    {
        static bool Validas(decimal? lat, decimal? lon) => lat.HasValue == lon.HasValue
            && (!lat.HasValue || (lat.Value >= -90 && lat.Value <= 90 && lon!.Value >= -180 && lon.Value <= 180));
        return Validas(s.LatitudEntrega1, s.LongitudEntrega1) && Validas(s.LatitudEntrega2, s.LongitudEntrega2)
            && Validas(s.LatitudEntrega3, s.LongitudEntrega3) && Validas(s.LatitudEntrega4, s.LongitudEntrega4);
    }

    private static bool TieneEntregasDuplicadas(Solicitud solicitud)
    {
        var codigos = new[] { solicitud.CodigoEntrega, solicitud.CodigoAmbosEntrega, solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).ToArray();
        return codigos.Distinct(StringComparer.OrdinalIgnoreCase).Count() != codigos.Length;
    }

    private async Task<bool> ContenedorEnEntregaYRetiradaNoPermitidoAsync(Solicitud solicitud)
    {
        if (!TieneContenedorEnEntregaYRetirada(solicitud)) return false;
        var tarea = await _context.Tareas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTarea == solicitud.IdTipoTarea);
        return tarea is null || !(tarea.Entrega1 || tarea.Entrega2 || tarea.Entrega3 || tarea.Entrega4)
            || !(tarea.Recoger1 || tarea.Recoger2);
    }

    private static bool TieneContenedorEnEntregaYRetirada(Solicitud solicitud)
    {
        var entregas = new[] { solicitud.CodigoEntrega, solicitud.CodigoAmbosEntrega, solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }
            .Where(codigo => !string.IsNullOrWhiteSpace(codigo))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return entregas.Overlaps(new[] { solicitud.CodigoRecogida, solicitud.CodigoAmbosRecogida }
            .Where(codigo => !string.IsNullOrWhiteSpace(codigo)));
    }

    private async Task<ObjectResult?> CalcularRutaAutomaticamenteAsync(Solicitud solicitud)
    {
        if (!CalculoRutaSolicitudService.TieneDatosCompletos(solicitud))
            return null;

        try
        {
            await _calculoRutaService.CalcularYAplicarAsync(solicitud);
            return null;
        }
        catch (ProveedorRutasException ex)
        {
            return UnprocessableEntity(new { message = ex.Message });
        }
    }

    [HttpPost("seed-servicios-conductores")]
    public async Task<ActionResult> SeedServiciosConductores()
    {
        var conductores = await _context.Operarios
            .Where(o => o.Activo != false && (o.EstadoLaboral == null || o.EstadoLaboral != "Inactivo"))
            .ToListAsync();

        if (!conductores.Any())
        {
            return BadRequest(new { message = "No hay conductores activos." });
        }

        var sageObras = await _comunContext.Obras
            .Where(o => o.Terminada == false && o.Posicion == 0)
            .ToListAsync();

        if (!sageObras.Any())
        {
            sageObras = await _comunContext.Obras.ToListAsync();
        }

        if (!sageObras.Any())
        {
            return BadRequest(new { message = "No hay obras disponibles para asignar." });
        }

        var clientCodes = sageObras
            .Select(o => (o.Cliente ?? "").Trim())
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct()
            .ToList();

        var clients = await _gestionContext.Clientes
            .Where(c => clientCodes.Contains(c.Codigo.Trim()))
            .ToListAsync();

        var clientMap = clients
            .GroupBy(c => c.Codigo.Trim())
            .ToDictionary(g => g.Key, g => g.First());

        var defaultTarea = await _context.Tareas.FirstOrDefaultAsync();
        int idTipoTarea = defaultTarea?.IdTarea ?? 1;

        var random = new Random();
        var hoy = DateTime.Today;
        var creados = 0;

        foreach (var conductor in conductores)
        {
            for (int i = 0; i < 5; i++)
            {
                var obra = sageObras[random.Next(sageObras.Count)];
                var clienteCodigo = (obra.Cliente ?? "").Trim();
                clientMap.TryGetValue(clienteCodigo, out var clientObj);

                int idObraInt = 0;
                int.TryParse(obra.Codigo?.Trim(), out idObraInt);

                var sol = new Solicitud
                {
                    IdConductor = conductor.IdOperario,
                    IdTipoTarea = idTipoTarea,
                    FechaSolicitud = hoy,
                    FechaTarea = hoy,
                    FechaPrevista = hoy,
                    FechaInicial = hoy,
                    IdUsuario = 1,
                    IdCliente = idObraInt,
                    NombreObra = obra.Nombre?.Trim(),
                    NombreCliente = clientObj?.Nombre?.Trim(),
                    DireccionCliente = obra.Direccion?.Trim(),
                    PoblacionCliente = obra.Poblacion?.Trim(),
                    TelefonoCliente = !string.IsNullOrWhiteSpace(obra.Telefono) ? obra.Telefono.Trim() : obra.Movil?.Trim(),
                    Encargado = obra.Encargado?.Trim(),
                    Movil = obra.Movil?.Trim(),
                    Prioridad = 3,
                    Estado = 1,
                    Bloqueado = false
                };

                _context.Solicitudes.Add(sol);
                creados++;
            }
        }

        await _context.SaveChangesAsync();

        return Ok(new { message = $"Se han creado {creados} servicios para {conductores.Count} conductores con fecha de hoy ({hoy:yyyy-MM-dd}).", conductoresCount = conductores.Count, totalCreados = creados });
    }
}
