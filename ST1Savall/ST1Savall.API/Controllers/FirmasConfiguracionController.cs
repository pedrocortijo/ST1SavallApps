using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using ST1Savall.API.Data;

namespace ST1Savall.API.Controllers;

[ApiController, Authorize, Route("api/firmas-configuracion")]
public sealed class FirmasConfiguracionController(ApplicationDbContext db) : ControllerBase
{
    private const long MaxBytes = 5 * 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxBytes + 65536)]
    public async Task<IActionResult> Subir(IFormFile? archivo, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0 || archivo.Length > MaxBytes)
            return BadRequest(new { message = "Seleccione una imagen de firma de hasta 5 MB." });
        var carpeta = await CarpetaAsync(ct);
        if (carpeta is null) return BadRequest(new { message = "Configure la ruta de firmas en Parámetros." });
        try
        {
            await using var entrada = archivo.OpenReadStream();
            var info = await Image.IdentifyAsync(entrada, ct);
            if (info.Width > 5000 || info.Height > 5000 || (long)info.Width * info.Height > 10000000)
                return BadRequest(new { message = "La imagen de firma es demasiado grande." });
            entrada.Position = 0;
            using var imagen = await Image.LoadAsync(entrada, ct);
            Directory.CreateDirectory(carpeta);
            var ruta = Path.Combine(carpeta, $"firma-config-{Guid.NewGuid():N}.png");
            if (ruta.Length > 255) return BadRequest(new { message = "La ruta de firmas es demasiado larga." });
            await imagen.SaveAsync(ruta, new PngEncoder(), ct);
            return Ok(new { path = ruta });
        }
        catch (UnknownImageFormatException) { return BadRequest(new { message = "El archivo seleccionado no es una imagen válida." }); }
        catch (InvalidImageContentException) { return BadRequest(new { message = "La imagen está dañada." }); }
    }

    [HttpGet]
    public async Task<IActionResult> Ver([FromQuery] string? path, CancellationToken ct)
    {
        var carpeta = await CarpetaAsync(ct);
        if (carpeta is null || string.IsNullOrWhiteSpace(path)) return NotFound();
        var ruta = Path.GetFullPath(path);
        var directorio = Path.GetFullPath(carpeta).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!ruta.StartsWith(directorio, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(ruta).StartsWith("firma-config-", StringComparison.OrdinalIgnoreCase) || !ruta.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(ruta)) return NotFound();
        return PhysicalFile(ruta, "image/png");
    }

    private async Task<string?> CarpetaAsync(CancellationToken ct)
    {
        var ruta = await db.Parametros.AsNoTracking().Select(p => p.PathFirmas).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(ruta) ? null : Path.GetFullPath(ruta.Trim());
    }
}
