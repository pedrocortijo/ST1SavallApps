using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ST1Savall.Shared.Data;

[Table("Contenedores")]
public class Contenedor
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int IdContenedor { get; set; }

    [Required]
    [MaxLength(20)]
    public string NumSerie { get; set; } = string.Empty;

    [MaxLength(20)]
    public string CodigoArticulo { get; set; } = string.Empty;

    [Required]
    public int IdTipo { get; set; }

    [ForeignKey("IdTipo")]
    public ContenedorTipo? Tipo { get; set; }

    [Required]
    [MaxLength(20)]
    public string EstadoFisico { get; set; } = "Disponible";

    [Required]
    public int IdPlanta { get; set; }

    public int? IdObraAsignada { get; set; }

    public int? IdSolicitudAsignada { get; set; }

    [ForeignKey("IdPlanta")]
    public Planta? Planta { get; set; }

    public DateOnly? UltimaRevision { get; set; }

    [MaxLength(500)]
    public string? Observaciones { get; set; }

    [NotMapped]
    public string? ObraActual { get; set; }
}
