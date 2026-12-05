using System.Data;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using DevExpress.Drawing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using DevExpress.XtraPrinting.BarCode;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ST1Savall.API.Controllers;

[ApiController, Authorize, Route("api/documentos-di")]
public class DocumentosDiController(ApplicationDbContext db, SageComunDbContext comun, SageGestionDbContext sage, SageConnectionProvider conexion) : ControllerBase
{
    [HttpGet("solicitudes")]
    public async Task<ActionResult<List<SolicitudDiResumen>>> Solicitudes(CancellationToken ct)
    {
        var solicitudes = await (from s in db.Solicitudes.AsNoTracking()
            join t in db.Tareas.AsNoTracking() on s.IdTipoTarea equals t.IdTarea
            where (t.Recoger1 || t.Recoger2) && s.IdCliente > 0 && s.FechaAnulacion == null
            orderby s.FechaTarea descending, s.IdSolicitud descending
            select s).ToListAsync(ct);
        var codigos = await db.ObrasAux.AsNoTracking().Where(o => o.GenerarDI).Select(o => o.Codigo).ToListAsync(ct);
        var habilitadas = codigos.Select(c => c.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var documentos = await db.DocumentosDi.AsNoTracking().Select(d => new { d.IdSolicitud, d.Numero }).ToListAsync(ct);
        var numeros = documentos.ToDictionary(d => d.IdSolicitud, d => d.Numero);
        return solicitudes.Where(s => habilitadas.Contains(s.IdCliente.ToString("D5")) || numeros.ContainsKey(s.IdSolicitud))
            .Select(s => new SolicitudDiResumen { IdSolicitud = s.IdSolicitud, Fecha = s.FechaTarea ?? s.FechaPrevista,
                Obra = $"{s.IdCliente:D5} - {s.NombreObra}", Cliente = s.NombreCliente ?? "", Residuo = s.TipoResiduo ?? "",
                Kg = s.KgAlbaran, NumeroDi = numeros.GetValueOrDefault(s.IdSolicitud) }).ToList();
    }

    [HttpGet("{idSolicitud:int}/pdf")]
    public async Task<IActionResult> Pdf(int idSolicitud, CancellationToken ct)
    {
        var pdf = await db.DocumentosDi.AsNoTracking().Where(d => d.IdSolicitud == idSolicitud).Select(d => d.Pdf).FirstOrDefaultAsync(ct);
        return pdf is null ? NotFound(new { message = "La solicitud no tiene un DI emitido." }) : File(pdf, "application/pdf");
    }

    [HttpPost("pdf-conjunto")]
    public async Task<IActionResult> PdfConjunto([FromBody] int[] ids, CancellationToken ct)
    {
        if (ids is null || ids.Length == 0 || ids.Length > 200 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            return BadRequest(new { message = "Seleccione entre 1 y 200 solicitudes distintas." });
        var documentos = await db.DocumentosDi.AsNoTracking().Where(d => ids.Contains(d.IdSolicitud))
            .Select(d => new { d.IdSolicitud, d.Pdf }).ToListAsync(ct);
        var porSolicitud = documentos.ToDictionary(d => d.IdSolicitud, d => d.Pdf);
        if (ids.Any(id => !porSolicitud.ContainsKey(id)))
            return BadRequest(new { message = "Alguna solicitud seleccionada no tiene un DI emitido." });
        using var salida = new PdfDocument();
        foreach (var id in ids)
        {
            using var entrada = PdfReader.Open(new MemoryStream(porSolicitud[id]), PdfDocumentOpenMode.Import);
            foreach (var pagina in entrada.Pages) salida.AddPage(pagina);
        }
        using var stream = new MemoryStream();
        salida.Save(stream, false);
        return File(stream.ToArray(), "application/pdf");
    }

    [HttpPost("{idSolicitud:int}")]
    public Task<IActionResult> Emitir(int idSolicitud, CancellationToken ct) => Generar(idSolicitud, false, ct);

    public sealed record RegenerarSolicitud(string? Password);

    [HttpPost("{idSolicitud:int}/regenerar")]
    public async Task<IActionResult> Regenerar(int idSolicitud, [FromBody] RegenerarSolicitud solicitud, CancellationToken ct)
    {
        var password = await db.Parametros.AsNoTracking().Select(p => p.AdminPassword).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(password)) return StatusCode(503, new { message = "Configure la contraseña de administración en Parámetros." });
        if (solicitud is null || !string.Equals(password, solicitud.Password, StringComparison.Ordinal))
            return StatusCode(403, new { message = "La contraseña de administración no es correcta." });
        return await Generar(idSolicitud, true, ct);
    }

    private async Task<IActionResult> Generar(int idSolicitud, bool regenerar, CancellationToken ct)
    {
        var existente = await db.DocumentosDi.AsNoTracking().Where(d => d.IdSolicitud == idSolicitud).Select(d => d.Numero).FirstOrDefaultAsync(ct);
        if (!regenerar && existente is not null) return Ok(new { numero = existente });
        if (regenerar && existente is null) return NotFound(new { message = "La solicitud no tiene un DI emitido." });
        var s = await db.Solicitudes.AsNoTracking().FirstOrDefaultAsync(x => x.IdSolicitud == idSolicitud, ct);
        if (s is null) return NotFound(new { message = "No se encuentra la solicitud." });
        var tarea = await db.Tareas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTarea == s.IdTipoTarea, ct);
        if (tarea is null || !(tarea.Recoger1 || tarea.Recoger2) || s.FechaAnulacion != null || s.IdCliente <= 0)
            return BadRequest(new { message = "La solicitud no corresponde a una recogida válida de una obra." });
        var codigo = s.IdCliente.ToString("D5");
        var obra = await comun.Obras.AsNoTracking().FirstOrDefaultAsync(o => o.Codigo.Trim() == codigo, ct);
        if (obra is null) return BadRequest(new { message = "No se encuentra la obra en Sage." });
        var codigoCliente = obra.Cliente.Trim();
        var clientes = await sage.Clientes.AsNoTracking().Where(c => c.Codigo.Trim() == codigoCliente).Take(2).ToListAsync(ct);
        if (clientes.Count > 1) return BadRequest(new { message = $"El código de cliente {codigoCliente} corresponde a más de una ficha en Sage; revise la identificación del cliente antes de emitir el DI." });
        var cliente = clientes.SingleOrDefault();
        var planta = await db.Plantas.AsNoTracking().FirstOrDefaultAsync(p => p.IdPlanta == s.IdPlantaDescarga, ct);
        var p = await db.Parametros.AsNoTracking().FirstOrDefaultAsync(ct);
        var matricula = s.IdConductor.HasValue ? await db.Operarios.AsNoTracking().Where(o => o.IdOperario == s.IdConductor).Select(o => o.Camion != null ? o.Camion.Matricula : null).FirstOrDefaultAsync(ct) : null;
        var articulo = string.IsNullOrWhiteSpace(s.TipoResiduo) ? null : await sage.Articulos.AsNoTracking().FirstOrDefaultAsync(a => a.Codigo.Trim() == s.TipoResiduo.Trim(), ct);
        var cifTransportista = conexion.ObtenerEmpresa()?.Cif;
        if (string.IsNullOrWhiteSpace(cifTransportista))
        {
            await using var conexionSage = new SqlConnection(conexion.ConexionGestion());
            await conexionSage.OpenAsync(ct);
            await using var comando = new SqlCommand("SELECT TOP (1) LTRIM(RTRIM(CIF)) FROM dbo.empresa", conexionSage);
            cifTransportista = Convert.ToString(await comando.ExecuteScalarAsync(ct))?.Trim();
        }
        var faltan = new List<string>();
        if (cliente is null) faltan.Add($"ficha del cliente {codigoCliente} asignado a la obra en Sage");
        else
        {
            if (string.IsNullOrWhiteSpace(cliente.Nombre)) faltan.Add($"nombre del cliente {codigoCliente}");
            if (string.IsNullOrWhiteSpace(cliente.Cif)) faltan.Add($"NIF del cliente {codigoCliente}");
            if (string.IsNullOrWhiteSpace(cliente.Libre1)) faltan.Add($"NIMA del cliente {codigoCliente} (ficha del cliente, campo NIMA)");
        }
        if (string.IsNullOrWhiteSpace(obra.Usuario)) faltan.Add("NIMA de la obra");
        if (p is null) faltan.Add("configuración de Parámetros");
        else
        {
            if (string.IsNullOrWhiteSpace(p.Empresa)) faltan.Add("empresa del transportista en Parámetros");
            if (string.IsNullOrWhiteSpace(p.Nima)) faltan.Add("NIMA del transportista en Parámetros");
            if (string.IsNullOrWhiteSpace(p.AutorizacionTransporte)) faltan.Add("autorización del transportista en Parámetros");
        }
        if (string.IsNullOrWhiteSpace(cifTransportista)) faltan.Add("CIF de la empresa de Sage seleccionada");
        if (planta is null) faltan.Add("planta de descarga de la solicitud");
        else
        {
            if (string.IsNullOrWhiteSpace(planta.Nombre)) faltan.Add("nombre de la planta de descarga");
            if (string.IsNullOrWhiteSpace(planta.Cif)) faltan.Add("CIF de la planta de descarga");
            if (string.IsNullOrWhiteSpace(planta.Nima)) faltan.Add("NIMA de la planta de descarga");
            if (string.IsNullOrWhiteSpace(planta.Direccion)) faltan.Add("dirección de la planta de descarga");
        }
        if (string.IsNullOrWhiteSpace(matricula)) faltan.Add("matrícula del camión asignado al conductor");
        if (s.KgAlbaran is null or <= 0) faltan.Add("kilogramos pesados");
        if (articulo is null) faltan.Add("artículo de residuo");
        var ler = articulo is null ? Match.Empty : Regex.Match(articulo.Nombre ?? "", @"(?<!\d)(\d{2})\s*[-./ ]\s*(\d{2})\s*[-./ ]\s*(\d{2})(?!\d)");
        if (articulo is not null && !ler.Success) faltan.Add("código LER en la descripción del artículo de residuo");
        if (faltan.Count > 0) return BadRequest(new { message = "Faltan datos para emitir el DI: " + string.Join(", ", faltan) + "." });

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var aux = await db.ObrasAux.FromSqlInterpolated($"SELECT * FROM ObrasAux WITH (UPDLOCK, HOLDLOCK) WHERE Codigo = {codigo}").SingleOrDefaultAsync(ct);
        if (aux is null || (!regenerar && !aux.GenerarDI)) return BadRequest(new { message = "La obra no tiene habilitada la generación de DI." });
        if (regenerar && (string.IsNullOrWhiteSpace(aux.Productor) || string.IsNullOrWhiteSpace(aux.ProductorNif)))
            return BadRequest(new { message = "Complete el productor y su NIF en los datos DI de la obra." });
        var campos = aux.CamposDiPendientes();
        if (campos.Count > 0) return BadRequest(new { message = "Complete los datos DI de la obra: " + string.Join(", ", campos) + "." });
        var documento = await db.DocumentosDi.FirstOrDefaultAsync(d => d.IdSolicitud == idSolicitud, ct);
        if (!regenerar && documento is not null) { await tx.CommitAsync(ct); return Ok(new { numero = documento.Numero }); }
        if (regenerar && documento is null) return NotFound(new { message = "La solicitud no tiene un DI emitido." });
        var fecha = documento?.FechaEmision ?? DateTime.Now;
        var contador = regenerar ? 0 : aux.Anyo == fecha.Year ? (aux.Contador ?? 0) + 1 : 1;
        if (!regenerar && (contador > 9999 || contador < 1)) return BadRequest(new { message = "El contador DI de la obra está fuera del rango permitido (1-9999)." });
        var numero = documento?.Numero ?? $"{obra.Usuario.Trim()}{fecha.Year}{aux.CodigoDI!.Trim()}{contador:D4}";
        if (!regenerar && await db.DocumentosDi.AnyAsync(d => d.Numero == numero, ct)) return Conflict(new { message = "El número DI ya existe. Revise el código y contador de la obra." });
        var urlsDeCa = await db.DocumentosDeCa.AsNoTracking().Where(d => d.IdSolicitud == idSolicitud && d.UrlPublica != null)
            .OrderByDescending(d => d.FechaHoraEmision).Select(d => new { d.Tipo, d.UrlPublica }).ToListAsync(ct);
        var urls = urlsDeCa.GroupBy(d => d.Tipo, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Tipo: g.Key, Url: g.First().UrlPublica?.Trim()))
            .Where(d => Uri.TryCreate(d.Url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps).ToList();
        var rutaFirmaPoseedor = s.FirmaPath;
        if (string.IsNullOrWhiteSpace(rutaFirmaPoseedor) && !string.IsNullOrWhiteSpace(p!.PathFirmas))
            rutaFirmaPoseedor = Path.Combine(p.PathFirmas.Trim(), $"{s.IdSolicitud}.png");
        var erroresFirma = new List<string>();
        var firmaPoseedor = CargarFirma(rutaFirmaPoseedor, "poseedor", erroresFirma, obligatoria: !string.IsNullOrWhiteSpace(s.FirmaPath));
        var firmaTransportista = CargarFirma(p!.PathFirmaTransportista, "transportista", erroresFirma);
        var firmaReceptor = CargarFirma(planta!.PathFirma, "receptor", erroresFirma);
        if (erroresFirma.Count > 0)
            return BadRequest(new { message = "No se puede generar el DI con las firmas configuradas: " + string.Join(" ", erroresFirma) });
        var pdf = CrearPdf(numero, fecha, aux, obra, cliente!, p!, cifTransportista!, matricula!, articulo!, ler.Value, s.KgAlbaran!.Value, planta!, urls,
            firmaPoseedor, firmaTransportista, firmaReceptor);
        if (regenerar)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO DocumentosDiHistorial (IdDocumentoDi, FechaSustitucion, Pdf) VALUES ({documento!.Id}, {DateTime.Now}, {documento.Pdf})", ct);
            documento.Pdf = pdf;
        }
        else
        {
            aux.Anyo = fecha.Year; aux.Contador = contador;
            db.DocumentosDi.Add(new DocumentoDi { IdSolicitud = idSolicitud, Numero = numero, FechaEmision = fecha, Pdf = pdf });
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { numero });
    }

    private static byte[]? CargarFirma(string? ruta, string parte, List<string> errores, bool obligatoria = true)
    {
        if (string.IsNullOrWhiteSpace(ruta)) return null;
        try
        {
            if (!System.IO.File.Exists(ruta.Trim()))
            {
                if (obligatoria) errores.Add($"No se encuentra el archivo de firma del {parte} en el servidor; revise la ruta guardada.");
                return null;
            }
            var datos = System.IO.File.ReadAllBytes(ruta.Trim());
            if (datos.Length == 0 || SixLabors.ImageSharp.Image.Identify(datos) is null)
                throw new InvalidDataException("Imagen vacía o no reconocida.");
            return datos;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or SixLabors.ImageSharp.UnknownImageFormatException or SixLabors.ImageSharp.InvalidImageContentException)
        {
            errores.Add($"No se puede leer la firma del {parte} en el servidor; compruebe el archivo y los permisos.");
            return null;
        }
    }

    private static byte[] CrearPdf(string numero, DateTime fecha, ObrasAux aux, ObraComunSage50 obra, ClienteSage50 cliente, Parametro p, string cifTransportista, string matricula, ArticuloSage50 articulo, string ler, int kg, Planta planta, List<(string Tipo, string? Url)> urlsDeCa, byte[]? firmaPoseedor, byte[]? firmaTransportista, byte[]? firmaReceptor)
    {
        using var informe = new DocumentoDiInforme(numero, fecha, aux, obra, cliente, p, cifTransportista, matricula, articulo, ler, kg, planta, urlsDeCa, firmaPoseedor, firmaTransportista, firmaReceptor);
        using var stream = new MemoryStream();
        informe.ExportToPdf(stream);
        return stream.ToArray();
    }
}
