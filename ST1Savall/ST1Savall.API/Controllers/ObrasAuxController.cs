using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.Shared.Data;
namespace ST1Savall.API.Controllers;
[ApiController, Route("api/[controller]")]
public class ObrasAuxController(ApplicationDbContext application, SageComunDbContext sage) : ControllerBase {
    [HttpGet("{codigo}")]
    public async Task<ActionResult<ObrasAux>> Get(string codigo) {
        var aux = await application.ObrasAux.AsNoTracking().FirstOrDefaultAsync(x => x.Codigo == codigo.Trim());
        if (aux is null) return NotFound();
        aux.EmailEncargado1 = aux.EmailEncargado1?.TrimEnd();
        aux.EmailEncargado2 = aux.EmailEncargado2?.TrimEnd();
        return Ok(aux);
    }
    [HttpPut("{codigo}")]
    public async Task<IActionResult> Put(string codigo, ObrasAux aux) {
        var clave = codigo.Trim();
        if (clave.Length != 5 || clave != aux.Codigo?.Trim()) return BadRequest(new { message = "El código de obra no es válido." });
        var pendientes = aux.CamposDiPendientes();
        if (pendientes.Count > 0) return BadRequest(new { message = $"Complete los campos obligatorios de Documentos DI: {string.Join(", ", pendientes)}." });
        if (!await sage.Obras.AsNoTracking().AnyAsync(x => x.Codigo == clave)) return BadRequest(new { message = "El código debe corresponder a una obra de Sage." });
        var actual = await application.ObrasAux.FirstOrDefaultAsync(x => x.Codigo == clave);
        if (actual is null) { actual = new ObrasAux { Codigo = clave }; application.ObrasAux.Add(actual); }
        actual.EmailEncargado1 = aux.EmailEncargado1?.Trim();
        actual.EmailEncargado2 = aux.EmailEncargado2?.Trim();
        actual.GenerarDI = aux.GenerarDI;
        actual.Productor = aux.Productor?.Trim();
        actual.ProductorNif = aux.ProductorNif?.Trim();
        actual.CodigoDI = aux.CodigoDI?.Trim();
        actual.Anyo = aux.Anyo;
        actual.Contador = aux.Contador;
        await application.SaveChangesAsync();
        return NoContent();
    }
    [HttpPut("{codigo}/email-encargado")]
    public async Task<IActionResult> PutEmailEncargado(string codigo, EmailEncargadoRequest request) {
        var clave = codigo.Trim();
        if (clave.Length != 5 || !await sage.Obras.AsNoTracking().AnyAsync(x => x.Codigo == clave))
            return BadRequest(new { message = "El código debe corresponder a una obra de Sage." });
        if (request.Email?.Length > 150) return BadRequest(new { message = "El correo no puede superar 150 caracteres." });
        var actual = await application.ObrasAux.FirstOrDefaultAsync(x => x.Codigo == clave);
        if (actual is null) { actual = new ObrasAux { Codigo = clave }; application.ObrasAux.Add(actual); }
        actual.EmailEncargado1 = request.Email?.Trim();
        await application.SaveChangesAsync();
        return NoContent();
    }
    public sealed record EmailEncargadoRequest(string? Email);
}
