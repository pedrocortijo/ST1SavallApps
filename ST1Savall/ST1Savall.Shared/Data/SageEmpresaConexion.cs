using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ST1Savall.Shared.Data;

/// <summary>Empresa de Sage seleccionada para esta instalación.</summary>
public class SageEmpresaConexion
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(10)] public string CodGrupo { get; set; } = string.Empty;
    [MaxLength(100)] public string? NombreGrupo { get; set; }
    [Required, MaxLength(50)] public string BdComun { get; set; } = string.Empty;
    [MaxLength(10)] public string? Ejercicio { get; set; }
    [Required, MaxLength(50)] public string BdEmpresa { get; set; } = string.Empty;
    [MaxLength(10)] public string? CodEmpresa { get; set; }
    [MaxLength(150)] public string? NombreEmpresa { get; set; }
    [MaxLength(20)] public string? Cif { get; set; }
    public bool EsPredeterminado { get; set; }
    public bool Inactivo { get; set; }
    public DateTime FechaActualizacionUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Empresa disponible para seleccionar desde los catálogos de Sage.</summary>
public sealed class SageEmpresaDisponible
{
    public string CodGrupo { get; set; } = string.Empty;
    public string NombreGrupo { get; set; } = string.Empty;
    public string BdComun { get; set; } = string.Empty;
    public string Ejercicio { get; set; } = string.Empty;
    public string BdEmpresa { get; set; } = string.Empty;
    public string CodEmpresa { get; set; } = string.Empty;
    public string NombreEmpresa { get; set; } = string.Empty;
    public string Cif { get; set; } = string.Empty;
    public bool EsPredeterminado { get; set; }
    public bool Inactivo { get; set; }

    public string Descripcion => $"{NombreEmpresa} ({CodEmpresa}) · {NombreGrupo} · {Ejercicio}";
}

/// <summary>Datos no secretos de la instancia de SQL configurada para Sage.</summary>
public sealed class SageSqlInstanciaConfiguracion
{
    [Key]
    public int Id { get; set; }
    [Required, MaxLength(255)]
    public string Servidor { get; set; } = string.Empty;
    [MaxLength(128)]
    public string? Instancia { get; set; }
    public int? Puerto { get; set; }
    [MaxLength(30)]
    public string Autenticacion { get; set; } = string.Empty;
    [MaxLength(128)]
    public string? Usuario { get; set; }
    [MaxLength(1024)]
    public string? ContrasenaProtegida { get; set; }
    [NotMapped]
    public string? Contrasena { get; set; }
}
