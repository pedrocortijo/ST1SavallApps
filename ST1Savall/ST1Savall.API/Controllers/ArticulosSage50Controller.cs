using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/articulos-sage50")]
public class ArticulosSage50Controller(SageGestionDbContext context, ArticulosSage50Service articulosService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ArticuloSage50>>> Get() =>
        await context.Articulos.AsNoTracking().OrderBy(a => a.Codigo).ToListAsync();

    [HttpGet("residuos")]
    public async Task<ActionResult<IEnumerable<ArticuloSage50>>> GetResiduos() =>
        await context.Articulos.AsNoTracking()
            .Where(a => (a.Familia.Trim() == "00002" || a.Familia.Trim() == "00004") && !string.IsNullOrWhiteSpace(a.Nombre))
            .OrderBy(a => a.Abrev).ThenBy(a => a.Codigo)
            .Select(a => new ArticuloSage50 { Codigo = a.Codigo.Trim(), Nombre = a.Nombre.Trim(), Familia = a.Familia.Trim(), Abrev = a.Abrev == null ? null : a.Abrev.Trim(), Ubicacion = a.Ubicacion == null ? null : a.Ubicacion.Trim() })
            .ToListAsync();

    [HttpGet("contenedores")]
    public async Task<ActionResult<IEnumerable<ArticuloSage50>>> GetContenedores() =>
        await articulosService.ObtenerArticulosContenedoresAsync();
}
