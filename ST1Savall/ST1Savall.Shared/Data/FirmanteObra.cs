using System.ComponentModel.DataAnnotations;

namespace ST1Savall.Shared.Data;

public class FirmanteObra
{
    public int Id { get; set; }
    public int IdObra { get; set; }
    [MaxLength(50)] public string Nombre { get; set; } = string.Empty;
    [MaxLength(50)] public string NombreNormalizado { get; set; } = string.Empty;
    [MaxLength(25)] public string? Dni { get; set; }
}
