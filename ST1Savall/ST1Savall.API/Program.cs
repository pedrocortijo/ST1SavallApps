using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add persistent DataProtection keys
var dataProtectionKeysFolder = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "DataProtection-Keys");
Directory.CreateDirectory(dataProtectionKeysFolder);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysFolder))
    .SetApplicationName("ST1Savall");

// Add services to the container.
builder.Services.AddControllers();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// Add DbContext
var connectionString = builder.Configuration.GetConnectionString("SavallAppsConnection") ?? throw new InvalidOperationException("Connection string 'SavallAppsConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddScoped<PlanificacionService>();
builder.Services.AddScoped<PeriodicidadObraService>();
builder.Services.AddHostedService<PeriodicidadObraHostedService>();
builder.Services.AddScoped<EstadoOperariosAusenciasService>();
builder.Services.AddScoped<ParametrosIntegracionesService>();
builder.Services.AddHttpClient<MapboxDirectionsService>(client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Logging.AddFilter("System.Net.Http.HttpClient.MapboxDirectionsService", LogLevel.Warning);
builder.Services.AddScoped<CalculoRutaSolicitudService>();
builder.Services.AddHttpClient<WialonTrackingService>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<TiquePesajeParser>();
builder.Services.AddHttpClient<AzureDocumentIntelligenceService>(client => client.Timeout = TimeSpan.FromSeconds(30));

// Las credenciales e instancia permanecen en configuración privada. La empresa
// activa sólo cambia los catálogos de gestión y común.
builder.Services.AddSingleton<SageConnectionProvider>();
builder.Services.AddDbContext<SageGestionDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<SageConnectionProvider>().ConexionGestion()));
builder.Services.AddScoped<ArticulosSage50Service>();
builder.Services.AddScoped<DatosAlbaranPlantaExcelService>();
builder.Services.AddScoped<GeneracionAlbaranServicioService>();
builder.Services.AddScoped<ControlEntregasObraService>();
builder.Services.AddScoped<AlbaranPdfService>();
builder.Services.AddScoped<SmtpAlbaranService>();
builder.Services.AddScoped<FacturaPdfService>();
builder.Services.AddScoped<DeCaPdfService>();
builder.Services.AddScoped<DeCaEmisionService>();
builder.Services.AddScoped<FtpsPdfStorageService>();

builder.Services.AddDbContext<SageComunDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<SageConnectionProvider>().ConexionComun()));

// Add Identity Services with API Endpoints
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = IdentityConstants.BearerScheme;
    options.DefaultChallengeScheme = IdentityConstants.BearerScheme;
});
builder.Services.AddAuthorization();
builder.Services.AddIdentityApiEndpoints<ApplicationUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Seed Database
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        // Las columnas de Parametros deben existir antes de que DbInitializer
        // consulte la tabla en instalaciones actualizadas desde versiones previas.
        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('Parametros', 'PathDocumentos') IS NULL
                ALTER TABLE Parametros ADD PathDocumentos VARCHAR(255) NULL;
            IF COL_LENGTH('Parametros', 'PathFirmaTransportista') IS NULL
                ALTER TABLE Parametros ADD PathFirmaTransportista NVARCHAR(255) NULL;
            IF COL_LENGTH('Parametros', 'AutorizacionTransporte') IS NULL
                ALTER TABLE Parametros ADD AutorizacionTransporte CHAR(20) NULL;
            IF COL_LENGTH('Parametros', 'UrlBasePublicaDeCa') IS NULL
                ALTER TABLE Parametros ADD UrlBasePublicaDeCa NVARCHAR(255) NULL;
            IF COL_LENGTH('Parametros', 'FtpsHost') IS NULL
                ALTER TABLE Parametros ADD FtpsHost NVARCHAR(255) NULL;
            IF COL_LENGTH('Parametros', 'FtpsPuerto') IS NULL
                ALTER TABLE Parametros ADD FtpsPuerto INT NULL;
            IF COL_LENGTH('Parametros', 'FtpsRutaRemota') IS NULL
                ALTER TABLE Parametros ADD FtpsRutaRemota NVARCHAR(255) NULL;
            IF COL_LENGTH('Parametros', 'FtpsUsuario') IS NULL
                ALTER TABLE Parametros ADD FtpsUsuario NVARCHAR(100) NULL;");
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'SageEmpresasConexion', N'U') IS NULL
            CREATE TABLE SageEmpresasConexion (
                Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                CodGrupo NVARCHAR(10) NOT NULL,
                NombreGrupo NVARCHAR(100) NULL,
                BdComun NVARCHAR(50) NOT NULL,
                Ejercicio NVARCHAR(10) NULL,
                BdEmpresa NVARCHAR(50) NOT NULL,
                CodEmpresa NVARCHAR(10) NULL,
                NombreEmpresa NVARCHAR(150) NULL,
                Cif NVARCHAR(20) NULL,
                EsPredeterminado BIT NOT NULL DEFAULT(0),
                Inactivo BIT NOT NULL DEFAULT(0),
                FechaActualizacionUtc DATETIME2 NOT NULL DEFAULT(SYSUTCDATETIME())
            );");
        var proveedorSage = services.GetRequiredService<SageConnectionProvider>();
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'SageSqlInstancias', N'U') IS NULL
            CREATE TABLE SageSqlInstancias (
                Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                Servidor NVARCHAR(255) NOT NULL,
                Instancia NVARCHAR(128) NULL,
                Puerto INT NULL,
                Autenticacion NVARCHAR(30) NOT NULL,
                Usuario NVARCHAR(128) NULL,
                ContrasenaProtegida NVARCHAR(1024) NULL
            );");
        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('SageSqlInstancias', 'Usuario') IS NULL
                ALTER TABLE SageSqlInstancias ADD Usuario NVARCHAR(128) NULL;
            IF COL_LENGTH('SageSqlInstancias', 'ContrasenaProtegida') IS NULL
                ALTER TABLE SageSqlInstancias ADD ContrasenaProtegida NVARCHAR(1024) NULL;");
        proveedorSage.EstablecerInstancia(await context.SageSqlInstancias.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync());
        proveedorSage.EstablecerEmpresa(await context.SageEmpresasConexion.AsNoTracking().OrderByDescending(x => x.FechaActualizacionUtc).FirstOrDefaultAsync());
        var sageGestionContext = services.GetRequiredService<SageGestionDbContext>();
        // Esta columna la utiliza el modelo de Solicitud; debe existir antes de que DbInitializer consulte solicitudes.
        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('Solicitudes', 'IdPeriodicidadObraEjecucion') IS NULL
                ALTER TABLE Solicitudes ADD IdPeriodicidadObraEjecucion INT NULL;
            IF COL_LENGTH('Solicitudes', 'UrlPublicaDeCa') IS NULL
                ALTER TABLE Solicitudes ADD UrlPublicaDeCa NVARCHAR(500) NULL;");
        // El historial DeCA debe existir antes de que se resuelvan servicios o documentos.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'DocumentosDeCa', N'U') IS NULL
            BEGIN
                CREATE TABLE DocumentosDeCa (
                    IdDocumentoDeCa INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    IdSolicitud INT NOT NULL,
                    GuidDeCa NVARCHAR(50) NOT NULL,
                    Tipo NVARCHAR(20) NOT NULL,
                    FechaHoraEmision DATETIME2 NOT NULL,
                    RutaArchivo NVARCHAR(255) NOT NULL,
                    UrlPublica NVARCHAR(500) NULL,
                    CONSTRAINT FK_DocumentosDeCa_Solicitudes FOREIGN KEY (IdSolicitud) REFERENCES Solicitudes(IdSolicitud) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IX_DocumentosDeCa_GuidDeCa ON DocumentosDeCa(GuidDeCa);
                CREATE INDEX IX_DocumentosDeCa_Solicitud_Tipo ON DocumentosDeCa(IdSolicitud, Tipo, FechaHoraEmision);
            END;");
        await DbInitializer.InitializeAsync(context, sageGestionContext, userManager, roleManager);
        await services.GetRequiredService<ParametrosIntegracionesService>().MigrarDesdeConfiguracionAsync();
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred seeding the DB.");
    }
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'FirmantesObra', N'U') IS NULL
            BEGIN
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                CREATE TABLE FirmantesObra (
                    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    IdObra INT NOT NULL,
                    Nombre NVARCHAR(50) NOT NULL,
                    NombreNormalizado NVARCHAR(50) NOT NULL,
                    Dni NVARCHAR(25) NULL
                );
                CREATE UNIQUE INDEX IX_FirmantesObra_IdObra_NombreNormalizado ON FirmantesObra(IdObra, NombreNormalizado);
                WITH Firmas AS (
                    SELECT IdCliente, LTRIM(RTRIM(FirmaNombre)) AS Nombre,
                           UPPER(LTRIM(RTRIM(FirmaNombre))) AS NombreNormalizado, LTRIM(RTRIM(FirmaDni)) AS Dni,
                           ROW_NUMBER() OVER (PARTITION BY IdCliente, UPPER(LTRIM(RTRIM(FirmaNombre))) ORDER BY IdSolicitud DESC) AS Orden
                    FROM Solicitudes WHERE IdCliente > 0 AND NULLIF(LTRIM(RTRIM(FirmaNombre)), '') IS NOT NULL
                )
                INSERT INTO FirmantesObra (IdObra, Nombre, NombreNormalizado, Dni)
                SELECT IdCliente, Nombre, NombreNormalizado, Dni FROM Firmas WHERE Orden = 1;
                COMMIT TRANSACTION;
            END;");
    }
    catch (Exception ex)
    {
        services.GetRequiredService<ILogger<Program>>().LogError(ex, "No se pudo preparar el histórico de firmantes de obra.");
    }
    try
    {
        await DbInitializer.AsegurarEstadoObraTerminadaAsync(services.GetRequiredService<ApplicationDbContext>());
    }
    catch (Exception ex)
    {
        services.GetRequiredService<ILogger<Program>>().LogError(ex, "No se pudo configurar el estado de obra terminada pendiente de planta.");
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapGet("/", () => Results.Redirect("/scalar/v1"));
}

if (!app.Environment.IsDevelopment())
{
    // Los clientes consultan y descargan las actualizaciones por la red local o VPN.
    app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api/actualizaciones"),
        branch => branch.UseHttpsRedirection());
}

app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

// Map Identity Endpoints
app.MapIdentityApi<ApplicationUser>();

app.MapControllers();

app.Run();
