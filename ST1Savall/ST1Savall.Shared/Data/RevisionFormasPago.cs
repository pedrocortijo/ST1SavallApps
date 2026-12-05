namespace ST1Savall.Shared.Data;

public sealed class FilaRevisionFormaPago
{
    public string CodigoObra { get; set; } = "";
    public string Obra { get; set; } = "";
    public string CodigoCliente { get; set; } = "";
    public string Cliente { get; set; } = "";
    public string FormaActual { get; set; } = "";
    public string FormaCliente { get; set; } = "";
    public string FormaPropuesta { get; set; } = "";
    public string Resultado { get; set; } = "";
    public bool Cambia { get; set; }
}

public sealed class RevisionFormasPagoResultado
{
    public string? Empresa { get; set; }
    public string? BaseComun { get; set; }
    public string? BaseGestion { get; set; }
    public int Actualizadas { get; set; }
    public List<FilaRevisionFormaPago> Filas { get; set; } = [];
}

public sealed class RevisionFormasPagoSolicitud
{
    public string? Empresa { get; set; }
    public string? BaseComun { get; set; }
    public string? BaseGestion { get; set; }
    public List<FilaRevisionFormaPago> Cambios { get; set; } = [];
}
