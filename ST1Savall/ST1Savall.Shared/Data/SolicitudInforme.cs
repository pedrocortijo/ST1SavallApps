namespace ST1Savall.Shared.Data;

/// <summary>Datos reducidos y desnormalizados para el análisis de solicitudes.</summary>
public sealed class SolicitudInforme
{
    public int IdSolicitud { get; init; }
    public DateTime? FechaServicio { get; init; }
    public string Estado { get; init; } = string.Empty;
    public string Conductor { get; init; } = string.Empty;
    public string TipoTarea { get; init; } = string.Empty;
    public string Prioridad { get; init; } = string.Empty;
    public string Poblacion { get; init; } = string.Empty;
    public int? KgAlbaran { get; init; }
}
