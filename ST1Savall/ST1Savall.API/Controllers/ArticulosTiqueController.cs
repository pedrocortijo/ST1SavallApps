using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/articulos-tique")]
public sealed class ArticulosTiqueController(ApplicationDbContext db, ArticulosSage50Service articulos) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ArticuloTique>>> Listar(CancellationToken ct) =>
        await db.ArticulosTique.AsNoTracking().OrderBy(x => x.NumeroProducto).ToListAsync(ct);

    [HttpPost]
    public async Task<IActionResult> Crear(ArticuloTique modelo, CancellationToken ct)
    {
        modelo.Id = 0;
        var error = await Validar(modelo, ct);
        if (error is not null) return BadRequest(new { message = error });
        db.ArticulosTique.Add(modelo);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new { message = "No se ha podido guardar la asociación. Compruebe que el número de producto no esté repetido." }); }
        return Ok(modelo);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Actualizar(int id, ArticuloTique modelo, CancellationToken ct)
    {
        var actual = await db.ArticulosTique.FindAsync([id], ct);
        if (actual is null) return NotFound();
        modelo.Id = id;
        var error = await Validar(modelo, ct);
        if (error is not null) return BadRequest(new { message = error });
        actual.NumeroProducto = modelo.NumeroProducto;
        actual.CodigoArticuloSage = modelo.CodigoArticuloSage;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(new { message = "No se ha podido guardar la asociación. Compruebe que el número de producto no esté repetido." }); }
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        var actual = await db.ArticulosTique.FindAsync([id], ct);
        if (actual is null) return NotFound();
        db.ArticulosTique.Remove(actual);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<string?> Validar(ArticuloTique modelo, CancellationToken ct)
    {
        modelo.NumeroProducto = modelo.NumeroProducto?.Trim() ?? "";
        modelo.CodigoArticuloSage = modelo.CodigoArticuloSage?.Trim() ?? "";
        if (modelo.NumeroProducto.Length is 0 or > 20 || modelo.NumeroProducto.Any(c => c < '0' || c > '9')) return "Introduzca un número de producto de hasta 20 dígitos.";
        if (modelo.CodigoArticuloSage.Length is 0 or > 8 || !await articulos.EsArticuloContenedorAsync(modelo.CodigoArticuloSage)) return "Seleccione un artículo de residuo válido de Sage.";
        if (await db.ArticulosTique.AnyAsync(x => x.NumeroProducto == modelo.NumeroProducto && x.Id != modelo.Id, ct)) return "Ya existe una asociación para ese número de producto.";
        return null;
    }
}
