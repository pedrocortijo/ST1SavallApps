using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Cargo> Cargos { get; set; } = null!;
    public DbSet<Operario> Operarios { get; set; } = null!;
    public DbSet<Camion> Camiones { get; set; } = null!;
    public DbSet<ContenedorTipo> ContenedoresTipos { get; set; } = null!;
    public DbSet<Contenedor> Contenedores { get; set; } = null!;
    public DbSet<Solicitud> Solicitudes { get; set; } = null!;
    public DbSet<FirmanteObra> FirmantesObra { get; set; } = null!;
    public DbSet<DocumentoDeCa> DocumentosDeCa { get; set; } = null!;
    public DbSet<DocumentoDi> DocumentosDi { get; set; } = null!;
    public DbSet<EstadoSolicitud> EstadosSolicitud { get; set; } = null!;
    public DbSet<Prioridad> Prioridades { get; set; } = null!;
    public DbSet<Tarea> Tareas { get; set; } = null!;
    public DbSet<TareaRelacion> TareasRelaciones { get; set; } = null!;
    public DbSet<Planta> Plantas { get; set; } = null!;
    public DbSet<Parametro> Parametros { get; set; } = null!;
    public DbSet<SageEmpresaConexion> SageEmpresasConexion { get; set; } = null!;
    public DbSet<SageSqlInstanciaConfiguracion> SageSqlInstancias { get; set; } = null!;
    public DbSet<PrecioEspecialCabecera> PreciosEspecialesCabeceras { get; set; } = null!;
    public DbSet<PrecioEspecialDetalle> PreciosEspecialesDetalles { get; set; } = null!;
    public DbSet<RutaCache> RutasCache { get; set; } = null!;
    public DbSet<Ausencia> Ausencias { get; set; } = null!;
    public DbSet<Motivo> Motivos { get; set; } = null!;
    public DbSet<SolicitudFoto> SolicitudFotos { get; set; } = null!;
    public DbSet<SolicitudTiquePesaje> SolicitudTiquesPesaje { get; set; } = null!;
    public DbSet<ArticuloTique> ArticulosTique { get; set; } = null!;
    public DbSet<TarifaCabecera> TarifasCabeceras { get; set; } = null!;
    public DbSet<TarifaLinea> TarifasLineas { get; set; } = null!;
    public DbSet<ObrasAux> ObrasAux { get; set; } = null!;
    public DbSet<HorarioObra> HorariosObra { get; set; } = null!;
    public DbSet<PeriodicidadObra> PeriodicidadesObra { get; set; } = null!;
    public DbSet<PeriodicidadObraEjecucion> PeriodicidadesObraEjecuciones { get; set; } = null!;
    public DbSet<ObrasOVP> ObrasOVP { get; set; } = null!;
    public DbSet<MovimientoEntregaObra> MovimientosEntregaObra { get; set; } = null!;
    public DbSet<FacturaCorreoEnvio> FacturasCorreoEnvios { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<FirmanteObra>().HasIndex(x => new { x.IdObra, x.NombreNormalizado }).IsUnique();
        builder.Entity<Tarea>().Property(t => t.NoSavall).HasDefaultValue(false);

        builder.Entity<ObrasAux>().HasIndex(x => x.Codigo).IsUnique();
        builder.Entity<DocumentoDi>().HasIndex(x => x.IdSolicitud).IsUnique();
        builder.Entity<DocumentoDi>().HasIndex(x => x.Numero).IsUnique();

        // Configure TareaRelacion composite key and relationships
        builder.Entity<TareaRelacion>()
            .HasKey(tr => new { tr.IdTareaOrigen, tr.IdTareaDestino });

        builder.Entity<TareaRelacion>()
            .HasOne(tr => tr.TareaOrigen)
            .WithMany()
            .HasForeignKey(tr => tr.IdTareaOrigen)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<TareaRelacion>()
            .HasOne(tr => tr.TareaDestino)
            .WithMany()
            .HasForeignKey(tr => tr.IdTareaDestino)
            .OnDelete(DeleteBehavior.Restrict);

        // Configure Operario ID to seed from 0
        builder.Entity<Operario>()
            .Property(o => o.IdOperario)
            .UseIdentityColumn(0, 1);

        builder.Entity<Camion>().HasIndex(c => c.Matricula).IsUnique();
        builder.Entity<Camion>().HasIndex(c => c.UnidadWialonId).IsUnique().HasFilter("[UnidadWialonId] IS NOT NULL");
        builder.Entity<Operario>().HasOne(o => o.Camion).WithMany().HasForeignKey(o => o.IdCamion).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<Operario>().HasIndex(o => o.IdCamion).IsUnique().HasFilter("[IdCamion] IS NOT NULL");

        builder.Entity<Ausencia>()
            .HasOne(a => a.Conductor)
            .WithMany()
            .HasForeignKey(a => a.IdConductor)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Ausencia>()
            .HasIndex(a => new { a.IdConductor, a.FechaInicio });

        builder.Entity<Ausencia>()
            .Property(a => a.Tipo)
            .IsUnicode(false);

        // Configure Contenedor NumSerie to be unique
        builder.Entity<Contenedor>()
            .HasIndex(c => c.NumSerie)
            .IsUnique();

        builder.Entity<ContenedorTipo>()
            .Property(ct => ct.CapacidadMetrosCubicos)
            .HasPrecision(5, 2);

        builder.Entity<PrecioEspecialCabecera>()
            .HasIndex(p => p.ObraSage)
            .IsUnique();
        builder.Entity<PrecioEspecialCabecera>()
            .HasMany(p => p.Detalles).WithOne().HasForeignKey(p => p.IdPrecioEspecialCabecera).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PrecioEspecialDetalle>()
            .HasIndex(p => new { p.IdPrecioEspecialCabecera, p.ArticuloSage }).IsUnique();
        builder.Entity<PeriodicidadObra>().HasIndex(p => p.ObraCodigo).IsUnique();
        builder.Entity<PeriodicidadObra>().Property(p => p.ObraCodigo).HasMaxLength(5).IsUnicode(false);
        builder.Entity<PeriodicidadObra>().Property(p => p.FechaInicioManual).HasColumnType("date");
        builder.Entity<PeriodicidadObra>().Property(p => p.FechaUltimaRealizada).HasColumnType("date");
        builder.Entity<PeriodicidadObra>().Property(p => p.ProximaFecha).HasColumnType("date");
        builder.Entity<PeriodicidadObraEjecucion>().Property(e => e.FechaPrevista).HasColumnType("date");
        builder.Entity<PeriodicidadObraEjecucion>().HasIndex(e => new { e.IdPeriodicidadObra, e.FechaPrevista }).IsUnique();
        builder.Entity<PeriodicidadObraEjecucion>().HasOne(e => e.Periodicidad).WithMany(p => p.Ejecuciones).HasForeignKey(e => e.IdPeriodicidadObra).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>().HasIndex(s => s.IdPeriodicidadObraEjecucion).IsUnique().HasFilter("[IdPeriodicidadObraEjecucion] IS NOT NULL");
        builder.Entity<DocumentoDeCa>().HasKey(d => d.IdDocumentoDeCa);
        builder.Entity<DocumentoDeCa>().HasIndex(d => d.GuidDeCa).IsUnique();
        builder.Entity<DocumentoDeCa>().HasIndex(d => new { d.IdSolicitud, d.Tipo, d.FechaHoraEmision });
        builder.Entity<ObrasOVP>(entity =>
        {
            entity.ToTable("ObrasOVP");
            entity.HasKey(o => o.IdObrasOVP);
            entity.Property(o => o.IdObrasOVP).UseIdentityColumn();
            entity.Property(o => o.IdObra).HasColumnType("char(5)").HasMaxLength(5).IsFixedLength().IsUnicode(false);
            entity.Property(o => o.RequiereOVP).IsRequired();
            entity.Property(o => o.NumLicenciaOVP).HasColumnType("nvarchar(50)").HasMaxLength(50).UseCollation("Modern_Spanish_CI_AS");
            entity.Property(o => o.FechaInicioOVP).HasColumnType("datetime2(7)");
            entity.Property(o => o.FechaFinOVP).HasColumnType("datetime2(7)");
            entity.Property(o => o.PathOVP).HasColumnType("varchar(255)").HasMaxLength(255).IsUnicode(false);
        });
        builder.Entity<MovimientoEntregaObra>(entity =>
        {
            entity.Property(m => m.Activo).HasDefaultValue(true);
            entity.HasIndex(m => new { m.ObraCodigo, m.Fecha, m.IdMovimientoEntregaObra });
            entity.HasIndex(m => new { m.EmpresaAlbaran, m.NumeroAlbaran, m.SerieAlbaran });
        });


        builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>()
            .Property(s => s.Latitud)
            .HasPrecision(9, 6);

        builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>()
            .Property(s => s.Longitud)
            .HasPrecision(9, 6);

        foreach (var propertyName in new[]
        {
            nameof(Solicitud.AlbaranPlanta), nameof(Solicitud.AlbaranSerieSage), nameof(Solicitud.AlbaranNumeroSage), nameof(Solicitud.TipoResiduo)
        })
        {
            builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>().Property<string?>(propertyName).IsUnicode(false);
        }

        builder.Entity<SolicitudFoto>()
            .HasIndex(f => new { f.IdSolicitud, f.FechaCreacion });

        builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>().Property(s => s.FechaPesaje).HasColumnType("date");
        builder.Entity<SolicitudTiquePesaje>().Property(t => t.Fecha).HasColumnType("date");
        builder.Entity<SolicitudTiquePesaje>().Property(t => t.Confianza).HasPrecision(5, 4);
        builder.Entity<SolicitudTiquePesaje>().HasIndex(t => new { t.IdSolicitud, t.FechaCreacion });
        builder.Entity<SolicitudTiquePesaje>().HasIndex(t => new { t.IdPlanta, t.NumeroAlbaran });

        foreach (var propertyName in new[]
        {
            nameof(Solicitud.LatitudOrigen), nameof(Solicitud.LongitudOrigen),
            nameof(Solicitud.LatitudObra), nameof(Solicitud.LongitudObra),
            nameof(Solicitud.LatitudDescarga), nameof(Solicitud.LongitudDescarga),
            nameof(Solicitud.LatitudRegreso), nameof(Solicitud.LongitudRegreso)
        })
        {
            builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>().Property<decimal?>(propertyName).HasPrecision(9, 6);
        }

        builder.Entity<FacturaCorreoEnvio>().HasIndex(f => new { f.Empresa, f.Numero }).IsUnique();

        builder.Entity<Solicitud>()
            .HasIndex(s => new { s.IdConductor, s.FechaHoraInicioPlanificada, s.FechaHoraFinPlanificada })
            .HasDatabaseName("IX_Solicitudes_Conductor_Inicio_Fin");

        builder.Entity<Planta>()
            .Property(p => p.Latitud)
            .HasPrecision(9, 6);

        builder.Entity<Planta>()
            .Property(p => p.Longitud)
            .HasPrecision(9, 6);

        builder.Entity<RutaCache>()
            .HasIndex(r => r.ClaveRuta)
            .IsUnique();

        builder.Entity<RutaCache>()
            .HasIndex(r => r.FechaExpiracionUtc);

        builder.Entity<TarifaCabecera>(entity =>
        {
            entity.ToTable("TarifasCab");
            entity.HasKey(t => t.Codigo);
            entity.Property(t => t.Codigo).HasColumnType("char(2)").IsFixedLength();
            entity.Property(t => t.Nombre).HasColumnType("char(30)").IsFixedLength();
            entity.Property(t => t.Desde).HasColumnType("date");
            entity.Property(t => t.Hasta).HasColumnType("date");
            entity.Property(t => t.Zona).HasColumnType("char(4)").IsFixedLength();
            entity.HasMany(t => t.Lineas).WithOne(l => l.Cabecera).HasForeignKey(l => l.Tarifa).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TarifaLinea>(entity =>
        {
            entity.ToTable("TarifasLin");
            entity.HasKey(t => t.Codigo);
            entity.Property(t => t.Codigo).UseIdentityColumn();
            entity.Property(t => t.Tarifa).HasColumnType("char(2)").IsFixedLength();
            entity.Property(t => t.Articulo).HasColumnType("char(8)").IsFixedLength();
            entity.Property(t => t.Precio).HasPrecision(18, 2);
        });
        foreach (var propertyName in new[]
        {
            nameof(RutaCache.LatitudOrigen), nameof(RutaCache.LongitudOrigen),
            nameof(RutaCache.LatitudDestino), nameof(RutaCache.LongitudDestino)
        })
        {
            builder.Entity<RutaCache>().Property<decimal>(propertyName).HasPrecision(9, 6);
        }
    }
}
