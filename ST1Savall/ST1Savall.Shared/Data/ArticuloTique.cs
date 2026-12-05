using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ST1Savall.Shared.Data;

[Table("ArticulosTique")]
public sealed class ArticuloTique
{
    [Key] public int Id { get; set; }
    [Required, MaxLength(20)] public string NumeroProducto { get; set; } = string.Empty;
    [Required, MaxLength(8)] public string CodigoArticuloSage { get; set; } = string.Empty;
}
