using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ST1Savall.Shared.Data;

[Table("Solicitudes")]
public class Solicitud
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int IdSolicitud { get; set; }

    public int? IdConductor { get; set; }
    public int IdTipoTarea { get; set; }

    public DateTime? FechaSolicitud { get; set; }
    public DateTime? FechaTarea { get; set; }
    public DateTime? FechaPrevista { get; set; }
    public DateTime? FechaAnulacion { get; set; }
    public int? IdSolicitudReprogramada { get; set; }

    public int? IdHoraDisponible { get; set; }
    public int IdUsuario { get; set; }
    public int IdCliente { get; set; }
    public int? IdPeriodicidadObraEjecucion { get; set; }
    public int? Prioridad { get; set; } = 3;

    [MaxLength(20)]
    public string? CodigoEntrega { get; set; }

    [MaxLength(20)]
    public string? CodigoRecogida { get; set; }

    [MaxLength(20)]
    public string? AlbaranPlanta { get; set; }

    /// <summary>Kg del pesaje del contenedor en la planta de reciclaje.</summary>
    public int? KgAlbaran { get; set; }

    /// <summary>Fecha que figura en el tique de pesaje de la planta.</summary>
    public DateTime? FechaPesaje { get; set; }

    /// <summary>Hora en la que se realiza el pesaje del contenedor en la planta.</summary>
    public TimeSpan? HoraPesaje { get; set; }

    [MaxLength(2)]
    public string? AlbaranSerieSage { get; set; }

    [MaxLength(10)]
    public string? AlbaranNumeroSage { get; set; }

    [MaxLength(8)]
    [Column(TypeName = "varchar(8)")]
    public string? TipoResiduo { get; set; }

    [MaxLength(20)]
    public string? CodigoAmbosEntrega { get; set; }
    [MaxLength(20)] public string? Codigo3Entrega { get; set; }
    [MaxLength(20)] public string? Codigo4Entrega { get; set; }

    [MaxLength(20)]
    public string? CodigoAmbosRecogida { get; set; }

    public int Estado { get; set; }

    public bool Bloqueado { get; set; }

    [ForeignKey("Estado")]
    public EstadoSolicitud? EstadoSolicitud { get; set; }

    public DateTime? HoraLlegada { get; set; }

    public string? Observaciones { get; set; }

    [Column(TypeName = "varchar(max)")]
    public string? ObservacionesConductor { get; set; }

    public bool ObservacionesConductorLeidas { get; set; }

    public string? ComentariosOficina { get; set; }

    [MaxLength(100)]
    public string? IdOperario { get; set; }

    public int? MotivoReprogramacion { get; set; }

    [MaxLength(50)]
    public string? CoordenadasGPS { get; set; }

    [MaxLength(200)]
    public string? NombreCliente { get; set; }

    [MaxLength(25)]
    public string? CodigoClienteManual { get; set; }

    [MaxLength(200)]
    public string? NombreObra { get; set; }

    [MaxLength(200)]
    public string? DireccionCliente { get; set; }

    [MaxLength(100)]
    public string? PoblacionCliente { get; set; }

    [MaxLength(2)]
    [Column(TypeName = "char(2)")]
    public string? TarifaAplicada { get; set; }

    [MaxLength(20)]
    public string? TelefonoCliente { get; set; }

    public DateTime? FechaInicial { get; set; }

    public bool RequiereOVP { get; set; } = false;

    [MaxLength(50)]
    public string? NumLicenciaOVP { get; set; }

    public DateTime? FechaInicioOVP { get; set; }
    public DateTime? FechaFinOVP { get; set; }

    [MaxLength(50)]
    [Column(TypeName = "varchar(50)")]
    public string? FirmaNombre { get; set; }

    [MaxLength(25)]
    [Column(TypeName = "varchar(25)")]
    public string? FirmaDni { get; set; }

    [MaxLength(255)]
    [Column(TypeName = "varchar(255)")]
    public string? FirmaPath { get; set; }

    [NotMapped]
    public string? ConductorNombre { get; set; }

    [NotMapped]
    public string? EstadoDescripcion { get; set; }

    [NotMapped]
    public string? TipoTareaDescripcion { get; set; }

    [NotMapped]
    public string? PrioridadDescripcion { get; set; }

    [NotMapped]
    public string? ObraDescripcion { get; set; }

    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LatitudEntrega1 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LongitudEntrega1 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LatitudEntrega2 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LongitudEntrega2 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LatitudEntrega3 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LongitudEntrega3 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LatitudEntrega4 { get; set; }
    [Column(TypeName = "decimal(9,6)")] public decimal? LongitudEntrega4 { get; set; }
    public DateTime? FechaActualizacion { get; set; }

    public DateTime? FechaHoraInicioPlanificada { get; set; }
    public DateTime? FechaHoraFinPlanificada { get; set; }
    public bool NotificacionInicioVisualizada { get; set; }
    public int? DuracionPlanificadaMinutos { get; set; }
    public int? DuracionViajeMinutos { get; set; }
    public int? DuracionOperacionMinutos { get; set; }
    public int? IdSolicitudAnteriorViaje { get; set; }

    public int? IdPlantaOrigen { get; set; }
    public int? IdPlantaDescarga { get; set; }
    public int? IdPlantaRegreso { get; set; }

    public int? DistanciaOrigenObraMetros { get; set; }
    public int? DistanciaObraDescargaMetros { get; set; }
    public int? DistanciaDescargaRegresoMetros { get; set; }
    public int? MinutosOrigenObra { get; set; }
    public int? MinutosObraDescarga { get; set; }
    public int? MinutosDescargaRegreso { get; set; }
    public int? DistanciaTotalMetros { get; set; }

    public decimal? LatitudOrigen { get; set; }
    public decimal? LongitudOrigen { get; set; }
    public decimal? LatitudObra { get; set; }
    public decimal? LongitudObra { get; set; }
    public decimal? LatitudDescarga { get; set; }
    public decimal? LongitudDescarga { get; set; }
    public decimal? LatitudRegreso { get; set; }
    public decimal? LongitudRegreso { get; set; }

    public bool DuracionModificadaManualmente { get; set; }
    public DateTime? FechaCalculoRuta { get; set; }

    [MaxLength(30)]
    public string? ProveedorCalculoRuta { get; set; }

    [MaxLength(100)]
    public string? Encargado { get; set; }

    [MaxLength(20)]
    public string? Movil { get; set; }

    [MaxLength(50)]
    public string? GuidDeCa { get; set; }

    public DateTime? FechaHoraEmisionDeCa { get; set; }

    [MaxLength(20)]
    public string? TipoDeCaEmitido { get; set; }

    [MaxLength(255)]
    public string? RutaArchivoDeCa { get; set; }

    [MaxLength(500)]
    public string? UrlPublicaDeCa { get; set; }

    [Column(TypeName = "decimal(8, 2)")]
    public decimal? CubicajeM3DeCa { get; set; }
}
