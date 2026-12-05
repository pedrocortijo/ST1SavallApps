namespace ST1Savall.Shared.Data;

public sealed class ClienteCambioObra
{
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Descripcion => $"{Codigo} - {Nombre}";
}

public sealed class ObraCambioServicio
{
    public int Id { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Descripcion => $"{Codigo} - {Nombre}";
}

public sealed class FilaCambioServicioObra
{
    public int IdSolicitud { get; set; }
    public int IdObraOrigen { get; set; }
    public string ObraOrigen { get; set; } = "";
    public string TarifaOrigen { get; set; } = "";
    public string TarifaDestino { get; set; } = "";
    public string AlbaranSage { get; set; } = "";
    public DateTime? Fecha { get; set; }
    public string Estado { get; set; } = "";
    public int IdEstado { get; set; }
    public DateTime? FechaActualizacion { get; set; }
    public string Diagnostico { get; set; } = "";
    public bool PuedeCambiar { get; set; }
}

public sealed class ConsultaCambioServiciosObra
{
    public bool SoloAlbaranSage { get; set; }
    public string Cliente { get; set; } = "";
    public int ObraDestino { get; set; }
    public List<int> ObrasOrigen { get; set; } = [];
    public List<FilaCambioServicioObra> Solicitudes { get; set; } = [];
    public string? Empresa { get; set; }
    public string? BaseComun { get; set; }
    public string? BaseGestion { get; set; }
    public string? DestinoSello { get; set; }
}

public sealed class ResultadoCambioServiciosObra
{
    public string? Empresa { get; set; }
    public string? BaseComun { get; set; }
    public string? BaseGestion { get; set; }
    public string? DestinoSello { get; set; }
    public List<FilaCambioServicioObra> Filas { get; set; } = [];
}
