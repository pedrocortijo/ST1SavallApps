using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ST1Savall.API.Data;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Services;

/// <summary>
/// Servicio de emisión y almacenamiento del Documento Electrónico de Control Administrativo (DeCA).
/// Se invoca de forma automática al iniciar la marcha en entrega o retirada.
/// </summary>
public sealed class DeCaEmisionService(
    ApplicationDbContext db,
    SageGestionDbContext sage,
    SageComunDbContext comun,
    DeCaPdfService pdfService,
    FtpsPdfStorageService ftpsPdfStorage,
    ILogger<DeCaEmisionService> logger)
{
    public async Task<GenerarDeCaResultadoDto> EmitirDeCaAsync(
        int idSolicitud,
        string tipoOperacion, // "ENTREGA" | "RETIRADA"
        string? urlBaseServidor = null)
    {
        try
        {
            var solicitud = await db.Solicitudes.FirstOrDefaultAsync(s => s.IdSolicitud == idSolicitud);
            if (solicitud is null)
            {
                return new GenerarDeCaResultadoDto
                {
                    Exito = false,
                    Mensaje = $"No se ha encontrado la solicitud #{idSolicitud}."
                };
            }

            var parametros = await db.Parametros.AsNoTracking().FirstOrDefaultAsync();
            if (parametros is null)
            {
                return new GenerarDeCaResultadoDto
                {
                    Exito = false,
                    Mensaje = "No hay parámetros de aplicación configurados."
                };
            }

            tipoOperacion = tipoOperacion.Trim().ToUpperInvariant();
            // Cada emisión, incluida una regeneración, mantiene su propio PDF consultable.
            var guidDocumento = Guid.NewGuid().ToString("N");

            // Datos del cliente y obra
            string? clienteNombre = solicitud.NombreCliente;
            string? clienteCif = null;

            if (solicitud.IdCliente > 0)
            {
                var obraSage = await comun.Obras.AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Codigo.Trim() == solicitud.IdCliente.ToString("D5"));

                if (obraSage is not null && !string.IsNullOrWhiteSpace(obraSage.Cliente))
                {
                    var clienteSage = await sage.Clientes.AsNoTracking()
                        .FirstOrDefaultAsync(c => c.Codigo.Trim() == obraSage.Cliente.Trim());

                    if (clienteSage is not null)
                    {
                        clienteNombre = clienteSage.Nombre.Trim();
                        clienteCif = clienteSage.Cif.Trim();
                    }
                }
            }

            // Datos del vehículo y conductor
            string? matricula = null;
            string? conductorNombre = solicitud.ConductorNombre;

            if (solicitud.IdConductor.HasValue)
            {
                var operario = await db.Operarios.AsNoTracking()
                    .Include(o => o.Camion)
                    .FirstOrDefaultAsync(o => o.IdOperario == solicitud.IdConductor.Value);

                if (operario is not null)
                {
                    conductorNombre = operario.Nombre;
                    matricula = operario.Camion?.Matricula;
                }
            }

            // Destino (Planta para retirada o dirección de obra para entrega)
            Planta? plantaDestino = null;
            var idPlanta = solicitud.IdPlantaDescarga ?? solicitud.IdPlantaOrigen;
            if (idPlanta.HasValue)
            {
                plantaDestino = await db.Plantas.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.IdPlanta == idPlanta.Value);
            }

            // Cubicaje del contenedor (buscar tipo de contenedor seleccionado)
            decimal? cubicajeM3 = solicitud.CubicajeM3DeCa;
            if (!cubicajeM3.HasValue)
            {
                var serieContenedor = string.Equals(tipoOperacion, "ENTREGA", StringComparison.OrdinalIgnoreCase)
                    ? (solicitud.CodigoEntrega ?? solicitud.CodigoAmbosEntrega ?? solicitud.Codigo3Entrega ?? solicitud.Codigo4Entrega)
                    : (solicitud.CodigoRecogida ?? solicitud.CodigoAmbosRecogida);

                if (!string.IsNullOrWhiteSpace(serieContenedor))
                {
                    var cont = await db.Contenedores.AsNoTracking()
                        .Include(c => c.Tipo)
                        .FirstOrDefaultAsync(c => c.NumSerie.Trim() == serieContenedor.Trim());

                    cubicajeM3 = cont?.Tipo?.CapacidadMetrosCubicos;
                }

                // Por defecto para contenedores de obra estándar si no está informado en el tipo
                cubicajeM3 ??= 6.0m;
            }

            string? descripcionTipoResiduo = null;
            if (!string.IsNullOrWhiteSpace(solicitud.TipoResiduo))
            {
                var articuloResiduo = await sage.Articulos.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Codigo.Trim() == solicitud.TipoResiduo.Trim());
                descripcionTipoResiduo = articuloResiduo?.Nombre?.Trim();
            }

            var nombreArchivo = $"DECA_{solicitud.IdSolicitud}_{tipoOperacion}_{guidDocumento}.pdf";
            var usaPublicacionFtps = ftpsPdfStorage.EstaConfigurado(parametros) &&
                !string.IsNullOrWhiteSpace(parametros.UrlBasePublicaDeCa);
            var urlBasePublica = !string.IsNullOrWhiteSpace(parametros.UrlBasePublicaDeCa)
                ? parametros.UrlBasePublicaDeCa.TrimEnd('/')
                : string.Empty;
            var urlBaseApi = !string.IsNullOrWhiteSpace(urlBaseServidor) ? urlBaseServidor.TrimEnd('/') : "https://savall.app";
            var urlDescargaQr = usaPublicacionFtps
                ? $"{urlBasePublica}/{Uri.EscapeDataString(nombreArchivo)}"
                : $"{urlBaseApi}/api/deca/publico/descarga/{guidDocumento}";

            // Sello temporal previo al inicio de la marcha
            var ahora = DateTime.Now;
            solicitud.FechaHoraEmisionDeCa = ahora;
            solicitud.TipoDeCaEmitido = tipoOperacion.ToUpperInvariant();
            solicitud.CubicajeM3DeCa = cubicajeM3;

            // Generación física del PDF nativo
            var bytesPdf = pdfService.Crear(
                solicitud,
                parametros,
                tipoOperacion,
                clienteNombre,
                clienteCif,
                matricula,
                conductorNombre,
                plantaDestino,
                cubicajeM3,
                descripcionTipoResiduo,
                urlDescargaQr);

            // Guardar archivo en disco para conservación obligatoria de 1 año
            var carpetaBase = !string.IsNullOrWhiteSpace(parametros.PathDocumentos)
                ? parametros.PathDocumentos.Trim()
                : Path.Combine(AppContext.BaseDirectory, "Documentos");

            var carpetaDeCa = Path.Combine(carpetaBase, "DeCA", ahora.Year.ToString());
            Directory.CreateDirectory(carpetaDeCa);

            var rutaCompleta = Path.Combine(carpetaDeCa, nombreArchivo);
            await File.WriteAllBytesAsync(rutaCompleta, bytesPdf);
            if (usaPublicacionFtps)
            {
                await ftpsPdfStorage.SubirAsync(parametros, rutaCompleta, nombreArchivo);
            }
            db.DocumentosDeCa.Add(new DocumentoDeCa
            {
                IdSolicitud = solicitud.IdSolicitud,
                GuidDeCa = guidDocumento,
                Tipo = tipoOperacion,
                FechaHoraEmision = ahora,
                RutaArchivo = rutaCompleta,
                UrlPublica = usaPublicacionFtps ? urlDescargaQr : null
            });

            // Campos heredados: mantienen el último documento emitido para compatibilidad.
            solicitud.GuidDeCa = guidDocumento;
            solicitud.RutaArchivoDeCa = rutaCompleta;
            solicitud.UrlPublicaDeCa = usaPublicacionFtps ? urlDescargaQr : null;

            await db.SaveChangesAsync();

            logger.LogInformation(
                "Documento DeCA emitido con éxito para la solicitud #{IdSolicitud} ({TipoOperacion}) con GUID {Guid}",
                idSolicitud, tipoOperacion, guidDocumento);

            return new GenerarDeCaResultadoDto
            {
                Exito = true,
                GuidDeCa = guidDocumento,
                UrlDescarga = urlDescargaQr,
                FechaHoraEmision = ahora,
                Tipo = tipoOperacion,
                Mensaje = "Documento DeCA emitido y sellado digitalmente con éxito."
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al emitir DeCA para la solicitud #{IdSolicitud}", idSolicitud);
            return new GenerarDeCaResultadoDto
            {
                Exito = false,
                Mensaje = $"Error al emitir el documento DeCA: {ex.Message}"
            };
        }
    }

    public async Task<DeCaDetalleDto?> ObtenerDetalleDeCaAsync(int idSolicitud, string? urlBaseServidor = null, string? tipo = null)
    {
        var solicitud = await db.Solicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.IdSolicitud == idSolicitud);
        if (solicitud is null) return null;

        var documentos = db.DocumentosDeCa.AsNoTracking().Where(d => d.IdSolicitud == idSolicitud);
        if (!string.IsNullOrWhiteSpace(tipo))
            documentos = documentos.Where(d => d.Tipo == tipo.Trim().ToUpperInvariant());
        var documento = await documentos.OrderByDescending(d => d.FechaHoraEmision).FirstOrDefaultAsync();

        var parametros = await db.Parametros.AsNoTracking().FirstOrDefaultAsync();
        var urlBaseApi = !string.IsNullOrWhiteSpace(urlBaseServidor) ? urlBaseServidor.TrimEnd('/') : "";

        string? matricula = null;
        string? conductorNombre = solicitud.ConductorNombre;

        if (solicitud.IdConductor.HasValue)
        {
            var operario = await db.Operarios.AsNoTracking()
                .Include(o => o.Camion)
                .FirstOrDefaultAsync(o => o.IdOperario == solicitud.IdConductor.Value);

            if (operario is not null)
            {
                conductorNombre = operario.Nombre;
                matricula = operario.Camion?.Matricula;
            }
        }

        string? nomPlanta = null;
        var idPlanta = solicitud.IdPlantaDescarga ?? solicitud.IdPlantaOrigen;
        if (idPlanta.HasValue)
        {
            var p = await db.Plantas.AsNoTracking().FirstOrDefaultAsync(pl => pl.IdPlanta == idPlanta.Value);
            nomPlanta = p?.Nombre;
        }

        var guidDeCa = documento?.GuidDeCa ?? solicitud.GuidDeCa;
        var tipoDeCa = documento?.Tipo ?? solicitud.TipoDeCaEmitido;
        var rutaArchivo = documento?.RutaArchivo ?? solicitud.RutaArchivoDeCa;
        var tienePdf = !string.IsNullOrWhiteSpace(rutaArchivo) && File.Exists(rutaArchivo);
        var urlDescarga = !string.IsNullOrWhiteSpace(guidDeCa)
            ? !string.IsNullOrWhiteSpace(documento?.UrlPublica ?? solicitud.UrlPublicaDeCa)
                ? documento?.UrlPublica ?? solicitud.UrlPublicaDeCa
                : $"{urlBaseApi}/api/deca/publico/descarga/{guidDeCa}"
            : null;

        var esEntrega = string.Equals(tipoDeCa, "ENTREGA", StringComparison.OrdinalIgnoreCase);

        return new DeCaDetalleDto
        {
            IdSolicitud = solicitud.IdSolicitud,
            GuidDeCa = guidDeCa,
            FechaHoraEmision = documento?.FechaHoraEmision ?? solicitud.FechaHoraEmisionDeCa,
            Tipo = tipoDeCa,
            UrlDescarga = urlDescarga,
            TienePdf = tienePdf,
            CargadorNombre = solicitud.NombreCliente,
            ObraNombre = solicitud.NombreObra,
            ObraDireccion = $"{solicitud.DireccionCliente}, {solicitud.PoblacionCliente}".Trim(',', ' '),
            TransportistaNombre = parametros?.Empresa ?? "SAVALL CONTENEDORES S.L.",
            TransportistaCif = "B54099023",
            AutorizacionTransporte = parametros?.AutorizacionTransporte ?? "AUTORIZACIÓN PÚBLICA DE TRANSPORTE",
            Matricula = matricula,
            ConductorNombre = conductorNombre,
            OrigenDireccion = esEntrega ? "Instalaciones Savall (Alicante)" : $"{solicitud.NombreObra} ({solicitud.PoblacionCliente})",
            DestinoDireccion = esEntrega ? $"{solicitud.NombreObra} ({solicitud.PoblacionCliente})" : (nomPlanta ?? "Planta de Reciclaje Autorizada"),
            DescripcionCarga = esEntrega ? "Contenedores de obra vacíos" : $"RCDs ({solicitud.TipoResiduo ?? "Escombros"})",
            CubicajeM3 = solicitud.CubicajeM3DeCa,
            Contenedores = esEntrega
                ? string.Join(", ", new[] { solicitud.CodigoEntrega, solicitud.CodigoAmbosEntrega, solicitud.Codigo3Entrega, solicitud.Codigo4Entrega }.Where(c => !string.IsNullOrWhiteSpace(c)))
                : string.Join(", ", new[] { solicitud.CodigoRecogida, solicitud.CodigoAmbosRecogida }.Where(c => !string.IsNullOrWhiteSpace(c)))
        };
    }

    private static string? ObtenerNombreArchivoRemoto(string? urlPublica)
    {
        if (string.IsNullOrWhiteSpace(urlPublica)) return null;
        return Uri.TryCreate(urlPublica, UriKind.Absolute, out var uri)
            ? Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath))
            : null;
    }

    public async Task<(byte[] Contenido, string NombreArchivo)?> ObtenerPdfPorGuidAsync(string guid)
    {
        if (string.IsNullOrWhiteSpace(guid)) return null;

        var documento = await db.DocumentosDeCa.AsNoTracking().FirstOrDefaultAsync(d => d.GuidDeCa == guid);
        var rutaArchivo = documento?.RutaArchivo;

        if (string.IsNullOrWhiteSpace(rutaArchivo))
        {
            var solicitudHeredada = await db.Solicitudes.AsNoTracking().FirstOrDefaultAsync(s => s.GuidDeCa == guid);
            rutaArchivo = solicitudHeredada?.RutaArchivoDeCa;
        }

        if (!string.IsNullOrWhiteSpace(rutaArchivo) && File.Exists(rutaArchivo))
        {
            var bytes = await File.ReadAllBytesAsync(rutaArchivo);
            var nombre = Path.GetFileName(rutaArchivo);
            return (bytes, nombre);
        }

        return null;
    }

    public byte[] GenerarQrPng(string texto) => pdfService.GenerarQrPng(texto);
}
