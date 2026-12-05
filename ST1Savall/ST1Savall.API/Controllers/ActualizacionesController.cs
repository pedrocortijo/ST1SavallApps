using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/actualizaciones")]
[AllowAnonymous]
public sealed class ActualizacionesController(IConfiguration configuration, IWebHostEnvironment environment) : ControllerBase
{
    private static bool PlataformaValida(string plataforma) => plataforma is "android" or "windows";

    [HttpGet("{plataforma}")]
    public IActionResult Politica(string plataforma)
    {
        if (!PlataformaValida(plataforma)) return NotFound();
        var section = configuration.GetSection($"Actualizaciones:{plataforma}");
        var minimum = section["MinimumVersion"];
        var latest = section["LatestVersion"];
        if (string.IsNullOrWhiteSpace(minimum) && string.IsNullOrWhiteSpace(latest))
            return Ok(new { enabled = false });
        static Version Normalizar(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        if (!Version.TryParse(minimum, out var min) || !Version.TryParse(latest, out var last) || Normalizar(min) > Normalizar(last))
            return Problem("La política de versiones no es válida.");
        return Ok(new { enabled = true, minimumVersion = minimum, latestVersion = latest, downloadPath = $"api/actualizaciones/{plataforma}/descarga" });
    }

    [HttpGet("{plataforma}/descarga")]
    public IActionResult Descargar(string plataforma)
    {
        if (!PlataformaValida(plataforma)) return NotFound();
        var fileName = configuration[$"Actualizaciones:{plataforma}:InstallerFile"];
        if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName || fileName.Contains('\\') || fileName.Contains('/')) return NotFound();
        var directory = configuration["Actualizaciones:InstallerDirectory"];
        if (string.IsNullOrWhiteSpace(directory)) directory = Path.Combine(environment.ContentRootPath, "instaladores");
        var path = Path.GetFullPath(Path.Combine(directory, fileName));
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/octet-stream", fileName, enableRangeProcessing: true);
    }
}
