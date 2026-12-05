using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ST1Savall.Shared.Data;

public class TarifaSage50
{
    [Key, MaxLength(2)] public string Codigo { get; set; } = string.Empty;
    [Required, MaxLength(30), Column(TypeName = "char(30)")] public string Nombre { get; set; } = string.Empty;
}
