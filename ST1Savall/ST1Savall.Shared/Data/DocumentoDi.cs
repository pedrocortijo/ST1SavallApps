using System.ComponentModel.DataAnnotations;
namespace ST1Savall.Shared.Data;

public class DocumentoDi
{
    public int Id { get; set; }
    public int IdSolicitud { get; set; }
    [MaxLength(80)] public string Numero { get; set; } = string.Empty;
    public DateTime FechaEmision { get; set; }
    public byte[] Pdf { get; set; } = [];
}

public sealed class SolicitudDiResumen
{
    public int IdSolicitud { get; set; }
    public DateTime? Fecha { get; set; }
    public string Obra { get; set; } = string.Empty;
    public string Cliente { get; set; } = string.Empty;
    public string Residuo { get; set; } = string.Empty;
    public int? Kg { get; set; }
    public string? NumeroDi { get; set; }
}
