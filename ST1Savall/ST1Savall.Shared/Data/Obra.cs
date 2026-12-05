using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ST1Savall.Shared.Data;

[Table("Obras")]
public class Obra
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int IdObra { get; set; }

    [MaxLength(400)]
    public string? Descripcion { get; set; }

    [MaxLength(200)]
    public string? Ubicacion { get; set; }

    [MaxLength(100)]
    public string? Poblacion { get; set; }

    [MaxLength(5)]
    public string? CodigoPostal { get; set; }

    public bool? Finalizada { get; set; }
    public bool? Visible { get; set; }
    public int? Posicion { get; set; }

    [NotMapped]
    public bool Bloqueada
    {
        get => Posicion == 1 || Visible == false;
        set
        {
            Posicion = value ? 1 : 0;
            Visible = !value;
        }
    }
    public int? Contador { get; set; }
    public int? IdEmpresa { get; set; }
    public int? Anyo { get; set; }

    [MaxLength(15)]
    public string? Cliente { get; set; }

    [MaxLength(100)]
    public string? Provincia { get; set; }

    [MaxLength(30)]
    public string? Codigo { get; set; }

    [NotMapped]    public string TextoBusqueda => $"{Codigo} - {Descripcion}";

    [MaxLength(15)]
    public string? Nima { get; set; }

    [NotMapped, MaxLength(2)] public string? Tarifa { get; set; }
    [NotMapped, MaxLength(4)] public string? Zona { get; set; }
    [NotMapped, MaxLength(50)] public string? ZonaDescripcion { get; set; }
    [NotMapped] public bool TienePreciosEspeciales { get; set; }

    [MaxLength(10)]
    public string? Libre1 { get; set; }

    [MaxLength(10)]
    public string? Libre2 { get; set; }

    [MaxLength(200)]
    public string? NombreCliente { get; set; }

    [MaxLength(200)]
    public string? DireccionCliente { get; set; }

    [MaxLength(100)]
    public string? PoblacionCliente { get; set; }

    [MaxLength(5)]
    public string? CodigoPostalCliente { get; set; }

    [MaxLength(20)]
    public string? TelefonoCliente { get; set; }

    [MaxLength(20)]
    public string? Movil { get; set; }

    [MaxLength(20)]
    public string? TelefonoContactoCliente { get; set; }

    [MaxLength(20)]
    public string? Telefono { get; set; }

    [MaxLength(100)]
    public string? EmailCliente { get; set; }

    [MaxLength(200)]
    public string? ResponsableCliente { get; set; }

    [MaxLength(100)]
    public string? Encargado { get; set; }

    public string? ContactoAlternativo { get; set; }
    public string? TelefonoContactoAlternativo { get; set; }

    public string? Observaciones { get; set; }
}
