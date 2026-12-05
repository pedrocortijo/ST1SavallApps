using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.Shared.Data;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ContenedoresController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public ContenedoresController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Contenedor>>> GetContenedores()
    {
        await EnsureTipoContenedorSchemaAsync();
        return await _context.Contenedores.Include(c => c.Tipo).Include(c => c.Planta).ToListAsync();
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Contenedor>> GetContenedor(int id)
    {
        await EnsureTipoContenedorSchemaAsync();
        var contenedor = await _context.Contenedores.Include(c => c.Tipo).Include(c => c.Planta).FirstOrDefaultAsync(c => c.IdContenedor == id);
        if (contenedor == null) return NotFound();
        return contenedor;
    }

    [HttpPost]
    public async Task<ActionResult<Contenedor>> PostContenedor(Contenedor contenedor)
    {
        await EnsureTipoContenedorSchemaAsync();
        contenedor.NumSerie = contenedor.NumSerie?.Trim() ?? string.Empty;
        contenedor.CodigoArticulo = contenedor.CodigoArticulo?.Trim() ?? string.Empty;
        if (contenedor.IdSolicitudAsignada.HasValue &&
            (contenedor.IdObraAsignada.HasValue || !await _context.Solicitudes.AnyAsync(s => s.IdSolicitud == contenedor.IdSolicitudAsignada)))
            return BadRequest(new { message = "Seleccione una solicitud válida para asignar el contenedor." });
        if (!await _context.ContenedoresTipos.AnyAsync(t => t.IdTipo == contenedor.IdTipo))
            return BadRequest(new { message = "Seleccione un tipo de contenedor válido." });
        if (await _context.Contenedores.AnyAsync(c => c.NumSerie == contenedor.NumSerie))
            return Conflict(new { message = $"El número de serie '{contenedor.NumSerie}' ya está registrado." });

        _context.Contenedores.Add(contenedor);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            if (ContenedorNumSerieExists(contenedor.NumSerie))
            {
                return Conflict(new { message = $"El número de serie '{contenedor.NumSerie}' ya está registrado." });
            }
            throw;
        }
        return CreatedAtAction(nameof(GetContenedor), new { id = contenedor.IdContenedor }, contenedor);
    }

    [HttpPost("{id:int}/asignar-obra")]
    public async Task<IActionResult> AsignarObra(int id, [FromBody] AsignarObraRequest datos)
    {
        if (datos.IdObra <= 0) return BadRequest(new { message = "Seleccione una obra válida." });
        await EnsureTipoContenedorSchemaAsync();
        var modificados = await _context.Contenedores
            .Where(c => c.IdContenedor == id && c.EstadoFisico == "Disponible")
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IdObraAsignada, datos.IdObra).SetProperty(c => c.IdSolicitudAsignada, (int?)null).SetProperty(c => c.EstadoFisico, "Entregado"));
        if (modificados == 0) return Conflict(new { message = "El contenedor ya no está disponible para asignarlo a esta obra." });
        return NoContent();
    }

    public sealed class AsignarObraRequest { public int IdObra { get; set; } }

    [HttpPut("{id}")]
    public async Task<IActionResult> PutContenedor(int id, Contenedor contenedor)
    {
        await EnsureTipoContenedorSchemaAsync();
        if (id != contenedor.IdContenedor) return BadRequest();
        contenedor.NumSerie = contenedor.NumSerie?.Trim() ?? string.Empty;
        contenedor.CodigoArticulo = contenedor.CodigoArticulo?.Trim() ?? string.Empty;
        if (string.Equals(contenedor.EstadoFisico, "Disponible", StringComparison.OrdinalIgnoreCase))
        {
            contenedor.IdObraAsignada = null;
            contenedor.IdSolicitudAsignada = null;
        }
        if (!await _context.ContenedoresTipos.AnyAsync(t => t.IdTipo == contenedor.IdTipo))
            return BadRequest(new { message = "Seleccione un tipo de contenedor válido." });
        if (await _context.Contenedores.AnyAsync(c => c.IdContenedor != id && c.NumSerie == contenedor.NumSerie))
            return Conflict(new { message = $"El número de serie '{contenedor.NumSerie}' ya pertenece a otro contenedor." });

        _context.Entry(contenedor).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!ContenedorExists(id)) return NotFound();
            throw;
        }
        catch (DbUpdateException) when (ContenedorNumSerieExistsForOther(id, contenedor.NumSerie))
        {
            return Conflict(new { message = $"El número de serie '{contenedor.NumSerie}' ya pertenece a otro contenedor." });
        }
        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteContenedor(int id)
    {
        var contenedor = await _context.Contenedores.FindAsync(id);
        if (contenedor == null) return NotFound();
        _context.Contenedores.Remove(contenedor);
        await _context.SaveChangesAsync();
        return NoContent();
    }

    private bool ContenedorExists(int id)
    {
        return _context.Contenedores.Any(e => e.IdContenedor == id);
    }

    private bool ContenedorNumSerieExists(string numSerie)
    {
        return _context.Contenedores.Any(e => e.NumSerie == numSerie);
    }

    private bool ContenedorNumSerieExistsForOther(int id, string numSerie)
    {
        return _context.Contenedores.Any(e => e.IdContenedor != id && e.NumSerie == numSerie);
    }

    private Task EnsureTipoContenedorSchemaAsync() =>
        _context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('Contenedores', 'IdTipo') IS NULL
                EXEC(N'ALTER TABLE Contenedores ADD IdTipo INT NULL;');
            IF COL_LENGTH('Contenedores', 'IdObraAsignada') IS NULL
                EXEC(N'ALTER TABLE Contenedores ADD IdObraAsignada INT NULL;');
            IF COL_LENGTH('Contenedores', 'IdSolicitudAsignada') IS NULL
                EXEC(N'ALTER TABLE Contenedores ADD IdSolicitudAsignada INT NULL;');

            IF OBJECT_ID('ContenedoresTipos', 'U') IS NOT NULL
            BEGIN
                DECLARE @TipoPredeterminado INT = (SELECT MIN(IdTipo) FROM ContenedoresTipos);
                IF @TipoPredeterminado IS NOT NULL
                    EXEC sp_executesql N'UPDATE Contenedores SET IdTipo = @Tipo WHERE IdTipo IS NULL;',
                        N'@Tipo INT', @Tipo = @TipoPredeterminado;
            END;
        ");
}
