namespace ST1Savall.Shared.Data;

public sealed class ConsultaConciliacionAlbaranes
{
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    public List<AsignacionAlbaran> Asignaciones { get; set; } = [];
    public string? Empresa { get; set; }
    public string? BaseDatos { get; set; }
}

public sealed class AsignacionAlbaran
{
    public int IdSolicitud { get; set; }
    public string AlbaranPlanta { get; set; } = "";
    public string Serie { get; set; } = "";
    public string Numero { get; set; } = "";
}

public sealed class FilaConciliacionAlbaran
{
    public int IdSolicitud { get; set; }
    public DateTime? FechaServicio { get; set; }
    public string? Cliente { get; set; }
    public string? Obra { get; set; }
    public string AlbaranPlanta { get; set; } = "";
    public string Serie { get; set; } = "";
    public string Numero { get; set; } = "";
    public DateTime? FechaAlbaran { get; set; }
    public string Observaciones { get; set; } = "";
    public string Estado { get; set; } = "";
    public string DiagnosticoGeneracion { get; set; } = "";
    public bool PuedeAsignar { get; set; }
}

public sealed class ResultadoConciliacionAlbaranes
{
    public int Actualizadas { get; set; }
    public string? Empresa { get; set; }
    public string? BaseDatos { get; set; }
    public List<FilaConciliacionAlbaran> Filas { get; set; } = [];
}
