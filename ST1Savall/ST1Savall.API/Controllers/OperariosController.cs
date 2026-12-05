using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OperariosController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly EstadoOperariosAusenciasService _estadoOperariosAusenciasService;

    public OperariosController(ApplicationDbContext context, EstadoOperariosAusenciasService estadoOperariosAusenciasService)
    {
        _context = context;
        _estadoOperariosAusenciasService = estadoOperariosAusenciasService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Operario>>> GetOperarios()
    {
        return await _context.Operarios
            .AsNoTracking()
            .Include(o => o.Cargo)
            .Include(o => o.Camion)
            .OrderBy(o => o.Nombre)
            .ToListAsync();
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Operario>> GetOperario(int id)
    {
        var operario = await _context.Operarios.Include(o => o.Cargo).Include(o => o.Planta).Include(o => o.Camion).FirstOrDefaultAsync(o => o.IdOperario == id);
        if (operario == null) return NotFound();
        return operario;
    }

    [HttpPost]
    public async Task<ActionResult<Operario>> PostOperario(Operario operario)
    {
        operario.Cargo = null;
        operario.Planta = null;
        operario.Camion = null;

        var validationError = NormalizarYValidarDisponibilidad(operario);
        if (validationError != null) return BadRequest(new { message = validationError });

        _context.Operarios.Add(operario);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetOperario), new { id = operario.IdOperario }, operario);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> PutOperario(int id, Operario operario)
    {
        if (id != operario.IdOperario) return BadRequest();

        operario.Cargo = null;
        operario.Planta = null;
        operario.Camion = null;

        var validationError = NormalizarYValidarDisponibilidad(operario);
        if (validationError != null) return BadRequest(new { message = validationError });

        _context.Entry(operario).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!OperarioExists(id)) return NotFound();
            throw;
        }
        return NoContent();
    }

    public sealed record CambioPlantaRequest(Operario Operario, int PlantaAnterior, List<int> Contenedores);
    [HttpPut("{id}/cambio-planta")]
    public async Task<IActionResult> CambiarPlanta(int id, CambioPlantaRequest datos)
    {
        var operario = datos.Operario;
        if (operario is null || id != operario.IdOperario || !operario.IdPlanta.HasValue || operario.IdPlanta == datos.PlantaAnterior || datos.Contenedores is null) return BadRequest(new { message = "El cambio de planta no es válido." });
        var error = NormalizarYValidarDisponibilidad(operario);
        if (error is not null) return BadRequest(new { message = error });
        if (datos.Contenedores.Distinct().Count() != datos.Contenedores.Count) return BadRequest(new { message = "Hay contenedores duplicados." });
        await using var transaccion = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var actual = await _context.Operarios.FindAsync(id);
        if (actual is null) return NotFound();
        if (actual.IdPlanta != datos.PlantaAnterior) return Conflict(new { message = "La planta del conductor ha cambiado. Actualice los datos." });
        if (!await _context.Plantas.AnyAsync(p => p.IdPlanta == operario.IdPlanta)) return BadRequest(new { message = "La planta de destino no existe." });
        var ids = datos.Contenedores;
        if (ids.Count > 0)
        {
            var movidos = await _context.Contenedores.Where(c => ids.Contains(c.IdContenedor) && c.IdPlanta == datos.PlantaAnterior && c.EstadoFisico == "Disponible" && c.IdObraAsignada == null && c.IdSolicitudAsignada == null).ExecuteUpdateAsync(c => c.SetProperty(x => x.IdPlanta, operario.IdPlanta.Value));
            if (movidos != ids.Count) return Conflict(new { message = "Algún contenedor ya no está disponible en la planta anterior. Actualice la selección." });
        }
        operario.Cargo = null; operario.Planta = null; operario.Camion = null;
        _context.Entry(actual).CurrentValues.SetValues(operario);
        await _context.SaveChangesAsync();
        await transaccion.CommitAsync();
        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteOperario(int id)
    {
        var operario = await _context.Operarios.FindAsync(id);
        if (operario == null) return NotFound();
        _context.Operarios.Remove(operario);
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("sincronizar-ausencias")]
    public async Task<IActionResult> SincronizarAusencias()
    {
        var actualizados = await _estadoOperariosAusenciasService.SincronizarAsync();
        return Ok(new { actualizados });
    }

    private bool OperarioExists(int id)
    {
        return _context.Operarios.Any(e => e.IdOperario == id);
    }

    private string? NormalizarYValidarDisponibilidad(Operario operario)
    {
        operario.EstadoLaboral = string.IsNullOrWhiteSpace(operario.EstadoLaboral)
            ? "Activo"
            : operario.EstadoLaboral.Trim();

        if (string.Equals(operario.EstadoLaboral, "Activo", StringComparison.OrdinalIgnoreCase))
        {
            operario.EstadoLaboral = "Activo";
            operario.Activo = true;
            operario.MotivoInactividad = null;
            operario.InactivoDesde = null;
            operario.InactivoHasta = null;
        }
        else if (string.Equals(operario.EstadoLaboral, "Inactivo", StringComparison.OrdinalIgnoreCase))
        {
            operario.EstadoLaboral = "Inactivo";
            operario.Activo = false;
            if (string.IsNullOrWhiteSpace(operario.MotivoInactividad))
                return "Debe indicar el motivo de inactividad.";
            if (!operario.InactivoDesde.HasValue || !operario.InactivoHasta.HasValue)
                return "Debe indicar las fechas Desde y Hasta de la inactividad.";

            var inactivoDesde = operario.InactivoDesde.Value.Date;
            var inactivoHasta = operario.InactivoHasta.Value.Date;
            if (inactivoHasta < inactivoDesde)
                return "La fecha Hasta no puede ser anterior a Desde.";

            // Las fechas del formulario representan días completos e inclusivos.
            operario.InactivoDesde = inactivoDesde;
            operario.InactivoHasta = inactivoHasta.AddDays(1).AddTicks(-1);
        }
        else
        {
            return "El estado laboral debe ser Activo o Inactivo.";
        }

        if (operario.IdCamion.HasValue && !_context.Camiones.Any(c => c.IdCamion == operario.IdCamion.Value))
            return "El camión seleccionado no existe.";
        if (operario.IdCamion.HasValue && _context.Operarios.Any(o => o.IdOperario != operario.IdOperario && o.IdCamion == operario.IdCamion.Value))
            return "Este camión ya está asignado a otro operario.";
        return null;
    }
}
