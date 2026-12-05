using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ST1Savall.Shared.Data;
using System.Threading.Tasks;

namespace ST1Savall.API.Data;

public static class DbInitializer
{
    public static Task AsegurarEstadoObraTerminadaAsync(ApplicationDbContext context) =>
        context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'EstadosSolicitud', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('EstadosSolicitud', 'EstadoServicio') IS NULL
                    EXEC(N'ALTER TABLE EstadosSolicitud ADD EstadoServicio INT NULL');
                IF COLUMNPROPERTY(OBJECT_ID(N'EstadosSolicitud'), N'IdEstado', 'IsIdentity') = 1
                    EXEC(N'
                        INSERT INTO EstadosSolicitud (Descripcion, BgColor, TextColor, Filtrar, EstadoServicio)
                        SELECT N''Obra terminada - espera de planta'', N''#f58220'', N''#ffffff'', 0, 5
                        WHERE NOT EXISTS (SELECT 1 FROM EstadosSolicitud WITH (UPDLOCK, HOLDLOCK) WHERE EstadoServicio = 5)');
                ELSE
                    EXEC(N'
                        INSERT INTO EstadosSolicitud (IdEstado, Descripcion, BgColor, TextColor, Filtrar, EstadoServicio)
                        SELECT ISNULL(MAX(IdEstado), 0) + 1, N''Obra terminada - espera de planta'', N''#f58220'', N''#ffffff'', 0, 5
                        FROM EstadosSolicitud WITH (UPDLOCK, HOLDLOCK)
                        HAVING COUNT(CASE WHEN EstadoServicio = 5 THEN 1 END) = 0');
            END");
    public static async Task InitializeAsync(
        ApplicationDbContext context,
        SageGestionDbContext sageGestionContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager)
    {
        // Ensure database is created
        await context.Database.EnsureCreatedAsync();
        foreach (var campo in new[] { "LatitudEntrega1", "LongitudEntrega1", "LatitudEntrega2", "LongitudEntrega2", "LatitudEntrega3", "LongitudEntrega3", "LatitudEntrega4", "LongitudEntrega4" })
            await context.Database.ExecuteSqlRawAsync($"IF COL_LENGTH('Solicitudes', '{campo}') IS NULL ALTER TABLE Solicitudes ADD [{campo}] decimal(9,6) NULL;");
        await context.Database.ExecuteSqlRawAsync("IF COL_LENGTH('Solicitudes', 'IdSolicitudAnteriorViaje') IS NULL ALTER TABLE Solicitudes ADD IdSolicitudAnteriorViaje int NULL;");
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'ObrasAux', N'U') IS NULL
            BEGIN
                CREATE TABLE ObrasAux (
                    IdObrasAux INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ObrasAux PRIMARY KEY,
                    Codigo CHAR(5) NOT NULL,
                    EmailEncargado1 CHAR(150) NULL,
                    EmailEncargado2 CHAR(150) NULL,
                    CONSTRAINT UQ_ObrasAux_Codigo UNIQUE (Codigo)
                );
            END;");
        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('ObrasAux', 'GenerarDI') IS NULL ALTER TABLE ObrasAux ADD GenerarDI bit NOT NULL CONSTRAINT DF_ObrasAux_GenerarDI DEFAULT 0;
            IF COL_LENGTH('ObrasAux', 'Productor') IS NULL ALTER TABLE ObrasAux ADD Productor char(150) NULL;
            IF COL_LENGTH('ObrasAux', 'Anyo') IS NULL ALTER TABLE ObrasAux ADD Anyo int NULL;
            IF COL_LENGTH('ObrasAux', 'CodigoDI') IS NULL ALTER TABLE ObrasAux ADD CodigoDI char(3) NULL;
            IF COL_LENGTH('ObrasAux', 'Contador') IS NULL ALTER TABLE ObrasAux ADD Contador int NULL;
            IF COL_LENGTH('ObrasAux', 'ProductorNif') IS NULL ALTER TABLE ObrasAux ADD ProductorNif char(20) NULL;
            IF COL_LENGTH('Parametros', 'Nima') IS NULL ALTER TABLE Parametros ADD Nima char(20) NULL;");
        await context.Database.ExecuteSqlRawAsync("IF COL_LENGTH('Plantas', 'Cif') IS NULL ALTER TABLE Plantas ADD Cif nvarchar(20) NULL;");
        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('Plantas', 'PathFirma') IS NULL ALTER TABLE Plantas ADD PathFirma nvarchar(255) NULL;
            IF COL_LENGTH('Parametros', 'PathFirmaTransportista') IS NULL ALTER TABLE Parametros ADD PathFirmaTransportista nvarchar(255) NULL;");
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'DocumentosDi', N'U') IS NULL
            BEGIN
                CREATE TABLE DocumentosDi (
                    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    IdSolicitud int NOT NULL,
                    Numero nvarchar(80) NOT NULL,
                    FechaEmision datetime2 NOT NULL,
                    Pdf varbinary(max) NOT NULL,
                    CONSTRAINT FK_DocumentosDi_Solicitudes FOREIGN KEY (IdSolicitud) REFERENCES Solicitudes(IdSolicitud),
                    CONSTRAINT UQ_DocumentosDi_Solicitud UNIQUE (IdSolicitud),
                    CONSTRAINT UQ_DocumentosDi_Numero UNIQUE (Numero)
                );
            END;");
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'DocumentosDiHistorial', N'U') IS NULL
                CREATE TABLE DocumentosDiHistorial (
                    Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    IdDocumentoDi int NOT NULL,
                    FechaSustitucion datetime2 NOT NULL,
                    Pdf varbinary(max) NOT NULL,
                    CONSTRAINT FK_DocumentosDiHistorial_DocumentosDi FOREIGN KEY (IdDocumentoDi) REFERENCES DocumentosDi(Id)
                );");
        await context.Database.ExecuteSqlRawAsync(@"
            IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Parametros') AND name = 'AutorizacionTransporte'
                       AND (system_type_id <> TYPE_ID('char') OR max_length <> 20))
            BEGIN
                IF EXISTS (SELECT 1 FROM Parametros WHERE LEN(AutorizacionTransporte) > 20
                           OR CONVERT(nvarchar(50), CONVERT(varchar(50), AutorizacionTransporte)) COLLATE Latin1_General_100_BIN2 <> AutorizacionTransporte COLLATE Latin1_General_100_BIN2)
                    THROW 50001, 'No se puede convertir AutorizacionTransporte a char(20): revise los valores existentes.', 1;
                ALTER TABLE Parametros ALTER COLUMN AutorizacionTransporte char(20) NULL;
            END;");
        await context.Database.ExecuteSqlRawAsync("IF OBJECT_ID(N'FacturasCorreoEnvios', N'U') IS NULL CREATE TABLE FacturasCorreoEnvios (IdFacturaCorreoEnvio INT IDENTITY(1,1) NOT NULL PRIMARY KEY, Empresa NVARCHAR(10) NOT NULL, Numero NVARCHAR(30) NOT NULL, FechaEnvio DATETIME2 NOT NULL, Destinatarios NVARCHAR(1000) NOT NULL, CONSTRAINT UX_FacturasCorreoEnvios_Empresa_Numero UNIQUE (Empresa, Numero));");
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'HorariosObra', N'U') IS NULL
            BEGIN
                CREATE TABLE HorariosObra (
                    CODIGO CHAR(5) NOT NULL CONSTRAINT PK_HorariosObra PRIMARY KEY,
                    HORAINICIO TIME NOT NULL,
                    HORAFIN TIME NOT NULL
                );
            END;
        ");
        await context.Database.ExecuteSqlRawAsync(@"
            IF EXISTS (SELECT 1 FROM sys.tables WHERE name COLLATE Latin1_General_100_BIN2 = N'TARIFASCAB')
                EXEC sp_rename N'TARIFASCAB', N'TarifasCab';
            IF EXISTS (SELECT 1 FROM sys.tables WHERE name COLLATE Latin1_General_100_BIN2 = N'TARIFASLIN')
                EXEC sp_rename N'TARIFASLIN', N'TarifasLin';

            IF OBJECT_ID(N'TarifasCab', N'U') IS NULL
            BEGIN
                CREATE TABLE TarifasCab (
                    CODIGO CHAR(2) NOT NULL CONSTRAINT PK_TARIFASCAB PRIMARY KEY,
                    NOMBRE CHAR(30) NOT NULL,
                    DESDE DATE NOT NULL,
                    HASTA DATE NOT NULL,
                    ZONA CHAR(4) NOT NULL
                );
            END;
            IF OBJECT_ID(N'TarifasLin', N'U') IS NULL
            BEGIN
                CREATE TABLE TarifasLin (
                    CODIGO INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TARIFASLIN PRIMARY KEY,
                    TARIFA CHAR(2) NOT NULL,
                    ARTICULO CHAR(8) NOT NULL,
                    PRECIO DECIMAL(18,2) NOT NULL,
                    CONSTRAINT FK_TARIFASLIN_TARIFASCAB FOREIGN KEY (TARIFA) REFERENCES TarifasCab(CODIGO) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX UX_TARIFASLIN_TARIFA_ARTICULO ON TarifasLin(TARIFA, ARTICULO);
            END;
        ");

        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'Camiones', N'U') IS NULL
            BEGIN
                CREATE TABLE Camiones (
                    IdCamion INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    Matricula NVARCHAR(20) NOT NULL,
                    Descripcion NVARCHAR(100) NULL,
                    UnidadWialonId NVARCHAR(50) NULL,
                    TaraKg INT NULL,
                    Activo BIT NOT NULL CONSTRAINT DF_Camiones_Activo DEFAULT (1)
                );
                CREATE UNIQUE INDEX IX_Camiones_Matricula ON Camiones(Matricula);
                CREATE UNIQUE INDEX IX_Camiones_UnidadWialonId ON Camiones(UnidadWialonId) WHERE UnidadWialonId IS NOT NULL;
            END;

            IF COL_LENGTH(N'Camiones', N'TaraKg') IS NULL
                EXEC(N'ALTER TABLE Camiones ADD TaraKg INT NULL;');

            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Camiones_Operarios_IdConductor')
                ALTER TABLE Camiones DROP CONSTRAINT FK_Camiones_Operarios_IdConductor;
            IF COL_LENGTH(N'Camiones', N'IdConductor') IS NOT NULL
                ALTER TABLE Camiones DROP COLUMN IdConductor;

            IF COL_LENGTH(N'Operarios', N'IdCamion') IS NULL
                EXEC(N'ALTER TABLE Operarios ADD IdCamion INT NULL;');
            IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Operarios_Camiones_IdCamion')
                EXEC(N'ALTER TABLE Operarios ADD CONSTRAINT FK_Operarios_Camiones_IdCamion FOREIGN KEY (IdCamion) REFERENCES Camiones(IdCamion) ON DELETE SET NULL;');
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'Operarios') AND name = N'IX_Operarios_IdCamion')
                EXEC(N'CREATE UNIQUE INDEX IX_Operarios_IdCamion ON Operarios(IdCamion) WHERE IdCamion IS NOT NULL;');
        ");

        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'PreciosEspecialesCabecera', N'U') IS NULL
            BEGIN
                CREATE TABLE PreciosEspecialesCabecera (
                    IdPrecioEspecialCabecera INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    ObraSage CHAR(5) NOT NULL,
                    VigenteDesde DATETIME2 NULL,
                    VigenteHasta DATETIME2 NULL,
                    Observaciones NVARCHAR(250) NULL,
                    CONSTRAINT UQ_PreciosEspecialesCabecera UNIQUE (ObraSage)
                );
                CREATE TABLE PreciosEspecialesDetalles (
                    IdPrecioEspecialDetalle INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    IdPrecioEspecialCabecera INT NOT NULL,
                    ArticuloSage CHAR(20) NOT NULL,
                    Precio DECIMAL(15,6) NOT NULL,
                    CONSTRAINT FK_PreciosEspecialesDetalles_Cabecera FOREIGN KEY (IdPrecioEspecialCabecera) REFERENCES PreciosEspecialesCabecera(IdPrecioEspecialCabecera) ON DELETE CASCADE,
                    CONSTRAINT UQ_PreciosEspecialesDetalles UNIQUE (IdPrecioEspecialCabecera, ArticuloSage)
                );
                IF OBJECT_ID(N'PreciosEspecialesObra', N'U') IS NOT NULL
                BEGIN
                    INSERT INTO PreciosEspecialesCabecera (ObraSage, VigenteDesde, VigenteHasta, Observaciones)
                    SELECT ObraSage, MAX(VigenteDesde), MAX(VigenteHasta), MAX(Observaciones)
                    FROM PreciosEspecialesObra GROUP BY ObraSage;
                    INSERT INTO PreciosEspecialesDetalles (IdPrecioEspecialCabecera, ArticuloSage, Precio)
                    SELECT c.IdPrecioEspecialCabecera, o.ArticuloSage, o.Precio FROM PreciosEspecialesObra o
                    INNER JOIN PreciosEspecialesCabecera c ON c.ObraSage = o.ObraSage;
                END;
            END;

            IF COL_LENGTH(N'PreciosEspecialesCabecera', N'ClienteSage') IS NOT NULL
            BEGIN
                DECLARE @constraint sysname;
                SELECT @constraint = kc.name
                FROM sys.key_constraints kc
                INNER JOIN sys.index_columns ic ON ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                INNER JOIN sys.columns col ON col.object_id = ic.object_id AND col.column_id = ic.column_id
                WHERE kc.parent_object_id = OBJECT_ID(N'PreciosEspecialesCabecera') AND col.name = N'ClienteSage';
                IF @constraint IS NOT NULL EXEC(N'ALTER TABLE PreciosEspecialesCabecera DROP CONSTRAINT [' + @constraint + N']');
                ALTER TABLE PreciosEspecialesCabecera DROP COLUMN ClienteSage;
                ALTER TABLE PreciosEspecialesCabecera ADD CONSTRAINT UQ_PreciosEspecialesCabecera UNIQUE (ObraSage);
            END;
        ");

        // Mantener los artículos de Sage y restaurar la tabla local del CRUD de tipos.
        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('Contenedores', 'CodigoArticulo') IS NULL
            BEGIN
                ALTER TABLE Contenedores
                ADD CodigoArticulo NVARCHAR(20) NOT NULL CONSTRAINT DF_Contenedores_CodigoArticulo DEFAULT ('');
            END;

            IF COL_LENGTH('Contenedores', 'IdObraAsignada') IS NULL
                ALTER TABLE Contenedores ADD IdObraAsignada INT NULL;

            IF COL_LENGTH('Contenedores', 'IdSolicitudAsignada') IS NULL
                ALTER TABLE Contenedores ADD IdSolicitudAsignada INT NULL;

            IF OBJECT_ID('ContenedoresTipos', 'U') IS NULL
            BEGIN
                CREATE TABLE ContenedoresTipos (
                    IdTipo INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    Descripcion NVARCHAR(50) NOT NULL,
                    CapacidadMetrosCubicos DECIMAL(5,2) NULL,
                    LargoCm INT NULL,
                    AnchoCm INT NULL,
                    AltoCm INT NULL
                );
            END;

            IF NOT EXISTS (SELECT 1 FROM ContenedoresTipos)
            BEGIN
                INSERT INTO ContenedoresTipos (Descripcion, CapacidadMetrosCubicos, LargoCm, AnchoCm, AltoCm)
                VALUES (N'Contenedor 5m³ con puerta', 5.00, 300, 180, 100),
                       (N'Patera 3m³', 3.00, 250, 150, 80);
            END;

            -- SQL Server compila el lote antes de ejecutar ALTER TABLE. Usar SQL
            -- dinámico evita que una base anterior falle al no tener aún IdTipo.
            IF COL_LENGTH('Contenedores', 'IdTipo') IS NULL
                EXEC(N'ALTER TABLE Contenedores ADD IdTipo INT NULL;');

            DECLARE @TipoPredeterminado INT = (SELECT MIN(IdTipo) FROM ContenedoresTipos);
            IF @TipoPredeterminado IS NOT NULL
                EXEC sp_executesql N'UPDATE Contenedores SET IdTipo = @Tipo WHERE IdTipo IS NULL;',
                    N'@Tipo INT', @Tipo = @TipoPredeterminado;

            IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Contenedores_ContenedoresTipos_IdTipo')
                EXEC(N'ALTER TABLE Contenedores ADD CONSTRAINT FK_Contenedores_ContenedoresTipos_IdTipo
                    FOREIGN KEY (IdTipo) REFERENCES ContenedoresTipos(IdTipo);');
        ");

        // Remove the retired shifts and employee-schedule schema from existing databases.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'HorariosOperarios', N'U') IS NOT NULL DROP TABLE HorariosOperarios;
            IF OBJECT_ID(N'Turnos', N'U') IS NOT NULL DROP TABLE Turnos;

            DECLARE @ColumnName sysname, @ConstraintName sysname, @Sql nvarchar(max);
            DECLARE RemovedScheduleColumns CURSOR LOCAL FAST_FORWARD FOR
                SELECT name FROM (VALUES
                    (N'MinutosMaximosDiarios'), (N'MinutosMaximosSemanales'),
                    (N'TrabajaSabados'), (N'TrabajaDomingos')) AS ColumnsToRemove(name)
                WHERE COL_LENGTH(N'Operarios', name) IS NOT NULL;
            OPEN RemovedScheduleColumns;
            FETCH NEXT FROM RemovedScheduleColumns INTO @ColumnName;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                SET @ConstraintName = NULL;
                SELECT @ConstraintName = dc.name
                FROM sys.default_constraints dc
                INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
                WHERE dc.parent_object_id = OBJECT_ID(N'Operarios') AND c.name = @ColumnName;
                IF @ConstraintName IS NOT NULL
                BEGIN
                    SET @Sql = N'ALTER TABLE Operarios DROP CONSTRAINT ' + QUOTENAME(@ConstraintName);
                    EXEC sp_executesql @Sql;
                END
                SET @Sql = N'ALTER TABLE Operarios DROP COLUMN ' + QUOTENAME(@ColumnName);
                EXEC sp_executesql @Sql;
                FETCH NEXT FROM RemovedScheduleColumns INTO @ColumnName;
            END
            CLOSE RemovedScheduleColumns;
            DEALLOCATE RemovedScheduleColumns;
        ");

        // Ensure new Parametros columns exist in databases created before these fields were added.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'Parametros', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('Parametros', 'AvisoTiempoServicio') IS NULL
                    ALTER TABLE Parametros ADD AvisoTiempoServicio INT NOT NULL
                        CONSTRAINT DF_Parametros_AvisoTiempoServicio DEFAULT (0);

                IF COL_LENGTH('Parametros', 'RedondeoHora') IS NULL
                    ALTER TABLE Parametros ADD RedondeoHora INT NOT NULL
                        CONSTRAINT DF_Parametros_RedondeoHora DEFAULT (5);

                IF COL_LENGTH('Parametros', 'DuracionOperacionServicioMinutos') IS NULL
                    ALTER TABLE Parametros ADD DuracionOperacionServicioMinutos INT NOT NULL
                        CONSTRAINT DF_Parametros_DuracionOperacionServicioMinutos DEFAULT (30);

                IF COL_LENGTH('Parametros', 'AvisoTiempoContenedor') IS NULL
                    ALTER TABLE Parametros ADD AvisoTiempoContenedor INT NOT NULL
                        CONSTRAINT DF_Parametros_AvisoTiempoContenedor DEFAULT (0);

                IF COL_LENGTH('Parametros', 'SerieAlbaranes') IS NULL
                    ALTER TABLE Parametros ADD SerieAlbaranes CHAR(2) NOT NULL
                        CONSTRAINT DF_Parametros_SerieAlbaranes DEFAULT ('');

                IF COL_LENGTH('Parametros', 'EmpresaAlbaranes') IS NULL
                    ALTER TABLE Parametros ADD EmpresaAlbaranes CHAR(2) NULL;

                IF COL_LENGTH('Parametros', 'AlmacenAlbaranes') IS NULL
                    ALTER TABLE Parametros ADD AlmacenAlbaranes CHAR(3) NOT NULL
                        CONSTRAINT DF_Parametros_AlmacenAlbaranes DEFAULT ('');

                IF COL_LENGTH('Parametros', 'UsuarioAlbaranes') IS NULL
                    ALTER TABLE Parametros ADD UsuarioAlbaranes CHAR(25) NULL;

                IF COL_LENGTH('Parametros', 'ExcelAlbaranesSabospaAlicante') IS NULL
                    ALTER TABLE Parametros ADD ExcelAlbaranesSabospaAlicante VARCHAR(500) NULL;

                IF COL_LENGTH('Parametros', 'ExcelAlbaranesSabospaFinestrat') IS NULL
                    ALTER TABLE Parametros ADD ExcelAlbaranesSabospaFinestrat VARCHAR(500) NULL;

                IF COL_LENGTH('Parametros', 'ExcelAlbaranesSabospaMonforte') IS NULL
                    ALTER TABLE Parametros ADD ExcelAlbaranesSabospaMonforte VARCHAR(500) NULL;

                IF COL_LENGTH('Parametros', 'ExcelAlbaranesSabospaAlicanteNombre') IS NULL
                    ALTER TABLE Parametros ADD ExcelAlbaranesSabospaAlicanteNombre VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'ExcelAlbaranesSabospaFinestratNombre') IS NULL
                    ALTER TABLE Parametros ADD ExcelAlbaranesSabospaFinestratNombre VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'ExcelAlbaranesSabospaMonforteNombre') IS NULL
                    ALTER TABLE Parametros ADD ExcelAlbaranesSabospaMonforteNombre VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'PathImagenes') IS NULL
                    ALTER TABLE Parametros ADD PathImagenes VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'PathFirmas') IS NULL
                    ALTER TABLE Parametros ADD PathFirmas VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'PathDocumentos') IS NULL
                    ALTER TABLE Parametros ADD PathDocumentos VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'PathDocumentosOVP') IS NULL
                    ALTER TABLE Parametros ADD PathDocumentosOVP VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'PathPdfFacturas') IS NULL
                    ALTER TABLE Parametros ADD PathPdfFacturas VARCHAR(255) NULL;

                IF COL_LENGTH('Parametros', 'EstadoReprogramacion') IS NULL
                    ALTER TABLE Parametros ADD EstadoReprogramacion INT NULL;

                IF COL_LENGTH('Parametros', 'EstadoIniciado') IS NULL
                    ALTER TABLE Parametros ADD EstadoIniciado INT NULL;

                IF COL_LENGTH('Parametros', 'EstadoFinalizado') IS NULL
                    ALTER TABLE Parametros ADD EstadoFinalizado INT NULL;

                IF COL_LENGTH('Parametros', 'EstadoAdjudicado') IS NULL
                    ALTER TABLE Parametros ADD EstadoAdjudicado INT NULL;

                IF COL_LENGTH('Parametros', 'EstadoPendiente') IS NULL
                    ALTER TABLE Parametros ADD EstadoPendiente INT NULL;

                IF COL_LENGTH('EstadosSolicitud', 'EstadoServicio') IS NULL
                    ALTER TABLE EstadosSolicitud ADD EstadoServicio INT NULL;

                IF COL_LENGTH('EstadosSolicitud', 'RutaSinIniciar') IS NULL
                    ALTER TABLE EstadosSolicitud ADD RutaSinIniciar BIT NOT NULL CONSTRAINT DF_EstadosSolicitud_RutaSinIniciar DEFAULT (0);

                IF COL_LENGTH('EstadosSolicitud', 'RutaObra') IS NULL
                    ALTER TABLE EstadosSolicitud ADD RutaObra BIT NOT NULL CONSTRAINT DF_EstadosSolicitud_RutaObra DEFAULT (0);

                IF COL_LENGTH('EstadosSolicitud', 'RutaPlanta') IS NULL
                    ALTER TABLE EstadosSolicitud ADD RutaPlanta BIT NOT NULL CONSTRAINT DF_EstadosSolicitud_RutaPlanta DEFAULT (0);

                IF COL_LENGTH('EstadosSolicitud', 'RutaFinalizada') IS NULL
                    ALTER TABLE EstadosSolicitud ADD RutaFinalizada BIT NOT NULL CONSTRAINT DF_EstadosSolicitud_RutaFinalizada DEFAULT (0);

                IF COL_LENGTH('Parametros', 'AdminPassword') IS NULL
                    ALTER TABLE Parametros ADD AdminPassword NVARCHAR(100) NULL;

                IF COL_LENGTH('Parametros', 'WialonUrl') IS NULL
                    ALTER TABLE Parametros ADD WialonUrl NVARCHAR(500) NULL;

                IF COL_LENGTH('Parametros', 'WialonUsuario') IS NULL
                    ALTER TABLE Parametros ADD WialonUsuario NVARCHAR(100) NULL;

                IF COL_LENGTH('Parametros', 'WialonPassword') IS NULL
                    ALTER TABLE Parametros ADD WialonPassword NVARCHAR(500) NULL;

                IF COL_LENGTH('Parametros', 'MapboxBaseUrl') IS NULL ALTER TABLE Parametros ADD MapboxBaseUrl NVARCHAR(500) NULL;
                IF COL_LENGTH('Parametros', 'MapboxProfile') IS NULL ALTER TABLE Parametros ADD MapboxProfile NVARCHAR(50) NULL;
                IF COL_LENGTH('Parametros', 'MapboxCacheDurationHours') IS NULL ALTER TABLE Parametros ADD MapboxCacheDurationHours INT NULL;
                IF COL_LENGTH('Parametros', 'MapboxCoordinatePrecision') IS NULL ALTER TABLE Parametros ADD MapboxCoordinatePrecision INT NULL;
                IF COL_LENGTH('Parametros', 'MapboxAccessToken') IS NULL ALTER TABLE Parametros ADD MapboxAccessToken NVARCHAR(500) NULL;
                IF COL_LENGTH('Parametros', 'WialonHost') IS NULL ALTER TABLE Parametros ADD WialonHost NVARCHAR(255) NULL;
                IF COL_LENGTH('Parametros', 'WialonAccessToken') IS NULL ALTER TABLE Parametros ADD WialonAccessToken NVARCHAR(500) NULL;
            END

            IF OBJECT_ID(N'Solicitudes', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('Solicitudes', 'TarifaAplicada') IS NULL
                    ALTER TABLE Solicitudes ADD TarifaAplicada CHAR(2) NULL;
                IF COL_LENGTH('Solicitudes', 'CodigoClienteManual') IS NULL
                    ALTER TABLE Solicitudes ADD CodigoClienteManual VARCHAR(25) NULL;
                IF EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS 
                    WHERE TABLE_NAME = 'Solicitudes' AND COLUMN_NAME = 'IdOperario' AND (CHARACTER_MAXIMUM_LENGTH < 100 OR CHARACTER_MAXIMUM_LENGTH IS NULL)
                )
                BEGIN
                    ALTER TABLE Solicitudes ALTER COLUMN IdOperario NVARCHAR(100) NULL;
                END

                IF COL_LENGTH('Solicitudes', 'ComentariosOficina') IS NULL
                    ALTER TABLE Solicitudes ADD ComentariosOficina NVARCHAR(MAX) NULL;

                IF COL_LENGTH('Solicitudes', 'ObservacionesConductor') IS NULL
                    ALTER TABLE Solicitudes ADD ObservacionesConductor VARCHAR(MAX) NULL;

                IF COL_LENGTH('Solicitudes', 'ObservacionesConductorLeidas') IS NULL
                    ALTER TABLE Solicitudes ADD ObservacionesConductorLeidas BIT NOT NULL CONSTRAINT DF_Solicitudes_ObservacionesConductorLeidas DEFAULT 0;

                IF COL_LENGTH('Solicitudes', 'FechaAnulacion') IS NULL
                    ALTER TABLE Solicitudes ADD FechaAnulacion DATETIME2 NULL;

                IF COL_LENGTH('Solicitudes', 'IdSolicitudReprogramada') IS NULL
                    ALTER TABLE Solicitudes ADD IdSolicitudReprogramada INT NULL;

                IF COL_LENGTH('Solicitudes', 'FirmaNombre') IS NULL
                    ALTER TABLE Solicitudes ADD FirmaNombre VARCHAR(50) NULL;

                IF COL_LENGTH('Solicitudes', 'FirmaDni') IS NULL
                    ALTER TABLE Solicitudes ADD FirmaDni VARCHAR(25) NULL;

                IF COL_LENGTH('Solicitudes', 'FirmaPath') IS NULL
                    ALTER TABLE Solicitudes ADD FirmaPath VARCHAR(255) NULL;
            END

            IF OBJECT_ID(N'Motivos', N'U') IS NULL
            BEGIN
                CREATE TABLE Motivos (
                    IdMotivo INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Motivos PRIMARY KEY,
                    Motivo VARCHAR(255) NOT NULL
                );
            END

            SET IDENTITY_INSERT Motivos ON;
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 23) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (23, N'Agenda llena');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 25) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (25, N'Camión roto');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 16) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (16, N'Cliente anula servicio');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 13) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (13, N'Cliente no contesta al teléfono');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 11) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (11, N'Cliente nos pide otro día');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 24) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (24, N'Conductor indica para otro día');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 19) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (19, N'Conductor indica que ya se hizo');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 22) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (22, N'Conductor no disponible');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 4)  INSERT INTO Motivos (IdMotivo, Motivo) VALUES (4, N'Conductor no le da tiempo');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 14) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (14, N'Conductor se le pasa');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 18) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (18, N'Exceso de vertido');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 26) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (26, N'Nadie en obra');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 20) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (20, N'No estan llenos');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 17) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (17, N'No hay contendor disponible');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 21) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (21, N'No se puede acceder a él');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 15) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (15, N'Oficina no pasamos bien orden');
            IF NOT EXISTS (SELECT 1 FROM Motivos WHERE IdMotivo = 27) INSERT INTO Motivos (IdMotivo, Motivo) VALUES (27, N'OVP No vigente');
            SET IDENTITY_INSERT Motivos OFF;
        ");

        // Ensure service planning columns exist in databases created before planning was introduced.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'Operarios', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('Operarios', 'EstadoLaboral') IS NULL ALTER TABLE Operarios ADD EstadoLaboral NVARCHAR(20) NOT NULL CONSTRAINT DF_Operarios_EstadoLaboral DEFAULT ('Activo');
                IF COL_LENGTH('Operarios', 'MotivoInactividad') IS NULL ALTER TABLE Operarios ADD MotivoInactividad NVARCHAR(30) NULL;
                IF COL_LENGTH('Operarios', 'InactivoDesde') IS NULL ALTER TABLE Operarios ADD InactivoDesde DATETIME2 NULL;
                IF COL_LENGTH('Operarios', 'InactivoHasta') IS NULL ALTER TABLE Operarios ADD InactivoHasta DATETIME2 NULL;
                IF COL_LENGTH('Operarios', 'inicio_jornada') IS NULL ALTER TABLE Operarios ADD inicio_jornada TIME NOT NULL CONSTRAINT DF_Operarios_InicioJornada DEFAULT ('08:00');
                IF COL_LENGTH('Operarios', 'fin_jornada') IS NULL ALTER TABLE Operarios ADD fin_jornada TIME NOT NULL CONSTRAINT DF_Operarios_FinJornada DEFAULT ('17:00');
                IF COL_LENGTH('Operarios', 'inicio_descanso') IS NULL ALTER TABLE Operarios ADD inicio_descanso TIME NULL;
                IF COL_LENGTH('Operarios', 'fin_descanso') IS NULL ALTER TABLE Operarios ADD fin_descanso TIME NULL;
                IF COL_LENGTH('Operarios', 'inicio_comida') IS NULL ALTER TABLE Operarios ADD inicio_comida TIME NULL;
                IF COL_LENGTH('Operarios', 'fin_comida') IS NULL ALTER TABLE Operarios ADD fin_comida TIME NULL;
            END

            IF OBJECT_ID(N'Ausencias', N'U') IS NULL
            BEGIN
                CREATE TABLE Ausencias (
                    IdAusencia INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Ausencias PRIMARY KEY,
                    IdConductor INT NOT NULL,
                    FechaInicio DATE NOT NULL,
                    FechaFin DATE NOT NULL,
                    Tipo VARCHAR(150) NOT NULL,
                    CONSTRAINT FK_Ausencias_Operarios_IdConductor FOREIGN KEY (IdConductor) REFERENCES Operarios(IdOperario) ON DELETE CASCADE
                );
                CREATE INDEX IX_Ausencias_IdConductor_FechaInicio ON Ausencias(IdConductor, FechaInicio);
            END

            IF OBJECT_ID(N'Solicitudes', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('Solicitudes', 'TarifaAplicada') IS NULL
                    ALTER TABLE Solicitudes ADD TarifaAplicada CHAR(2) NULL;
                IF COL_LENGTH('Solicitudes', 'CodigoClienteManual') IS NULL
                    ALTER TABLE Solicitudes ADD CodigoClienteManual VARCHAR(25) NULL;
                IF COL_LENGTH('Solicitudes', 'FechaHoraInicioPlanificada') IS NULL ALTER TABLE Solicitudes ADD FechaHoraInicioPlanificada DATETIME2 NULL;
                IF COL_LENGTH('Solicitudes', 'FechaHoraFinPlanificada') IS NULL ALTER TABLE Solicitudes ADD FechaHoraFinPlanificada DATETIME2 NULL;
                IF COL_LENGTH('Solicitudes', 'NotificacionInicioVisualizada') IS NULL ALTER TABLE Solicitudes ADD NotificacionInicioVisualizada BIT NOT NULL CONSTRAINT DF_Solicitudes_NotificacionInicioVisualizada DEFAULT (0);
                IF COL_LENGTH('Solicitudes', 'Bloqueado') IS NULL ALTER TABLE Solicitudes ADD Bloqueado BIT NOT NULL CONSTRAINT DF_Solicitudes_Bloqueado DEFAULT (0);
                IF COL_LENGTH('Solicitudes', 'DuracionPlanificadaMinutos') IS NULL ALTER TABLE Solicitudes ADD DuracionPlanificadaMinutos INT NULL;
                IF COL_LENGTH('Solicitudes', 'DuracionViajeMinutos') IS NULL ALTER TABLE Solicitudes ADD DuracionViajeMinutos INT NULL;
                IF COL_LENGTH('Solicitudes', 'DuracionOperacionMinutos') IS NULL ALTER TABLE Solicitudes ADD DuracionOperacionMinutos INT NULL;
                IF COL_LENGTH('Solicitudes', 'IdPlantaOrigen') IS NULL ALTER TABLE Solicitudes ADD IdPlantaOrigen INT NULL;
                IF COL_LENGTH('Solicitudes', 'IdPlantaDescarga') IS NULL ALTER TABLE Solicitudes ADD IdPlantaDescarga INT NULL;
                IF COL_LENGTH('Solicitudes', 'IdPlantaRegreso') IS NULL ALTER TABLE Solicitudes ADD IdPlantaRegreso INT NULL;
                IF COL_LENGTH('Solicitudes', 'DistanciaOrigenObraMetros') IS NULL ALTER TABLE Solicitudes ADD DistanciaOrigenObraMetros INT NULL;
                IF COL_LENGTH('Solicitudes', 'DistanciaObraDescargaMetros') IS NULL ALTER TABLE Solicitudes ADD DistanciaObraDescargaMetros INT NULL;
                IF COL_LENGTH('Solicitudes', 'DistanciaDescargaRegresoMetros') IS NULL ALTER TABLE Solicitudes ADD DistanciaDescargaRegresoMetros INT NULL;
                IF COL_LENGTH('Solicitudes', 'MinutosOrigenObra') IS NULL ALTER TABLE Solicitudes ADD MinutosOrigenObra INT NULL;
                IF COL_LENGTH('Solicitudes', 'MinutosObraDescarga') IS NULL ALTER TABLE Solicitudes ADD MinutosObraDescarga INT NULL;
                IF COL_LENGTH('Solicitudes', 'MinutosDescargaRegreso') IS NULL ALTER TABLE Solicitudes ADD MinutosDescargaRegreso INT NULL;
                IF COL_LENGTH('Solicitudes', 'DistanciaTotalMetros') IS NULL ALTER TABLE Solicitudes ADD DistanciaTotalMetros INT NULL;
                IF COL_LENGTH('Solicitudes', 'LatitudOrigen') IS NULL ALTER TABLE Solicitudes ADD LatitudOrigen DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LongitudOrigen') IS NULL ALTER TABLE Solicitudes ADD LongitudOrigen DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LatitudObra') IS NULL ALTER TABLE Solicitudes ADD LatitudObra DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LongitudObra') IS NULL ALTER TABLE Solicitudes ADD LongitudObra DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LatitudDescarga') IS NULL ALTER TABLE Solicitudes ADD LatitudDescarga DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LongitudDescarga') IS NULL ALTER TABLE Solicitudes ADD LongitudDescarga DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LatitudRegreso') IS NULL ALTER TABLE Solicitudes ADD LatitudRegreso DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'LongitudRegreso') IS NULL ALTER TABLE Solicitudes ADD LongitudRegreso DECIMAL(9,6) NULL;
                IF COL_LENGTH('Solicitudes', 'DuracionModificadaManualmente') IS NULL ALTER TABLE Solicitudes ADD DuracionModificadaManualmente BIT NOT NULL CONSTRAINT DF_Solicitudes_DuracionManual DEFAULT (0);
                IF COL_LENGTH('Solicitudes', 'FechaCalculoRuta') IS NULL ALTER TABLE Solicitudes ADD FechaCalculoRuta DATETIME2 NULL;
                IF COL_LENGTH('Solicitudes', 'ProveedorCalculoRuta') IS NULL ALTER TABLE Solicitudes ADD ProveedorCalculoRuta NVARCHAR(30) NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'IX_Solicitudes_Conductor_Inicio_Fin')
                    CREATE INDEX IX_Solicitudes_Conductor_Inicio_Fin ON Solicitudes(IdConductor, FechaHoraInicioPlanificada, FechaHoraFinPlanificada);
            END
        ");

        // General, temporary cache for route-provider segments. Expired results are removed at startup.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'RutasCache', N'U') IS NULL
            BEGIN
                CREATE TABLE RutasCache (
                    IdRutaCache BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_RutasCache PRIMARY KEY,
                    ClaveRuta NVARCHAR(64) NOT NULL,
                    LatitudOrigen DECIMAL(9,6) NOT NULL,
                    LongitudOrigen DECIMAL(9,6) NOT NULL,
                    LatitudDestino DECIMAL(9,6) NOT NULL,
                    LongitudDestino DECIMAL(9,6) NOT NULL,
                    ModoViaje NVARCHAR(20) NOT NULL,
                    PreferenciaRuta NVARCHAR(30) NOT NULL,
                    DistanciaMetros INT NOT NULL,
                    DuracionSegundos INT NOT NULL,
                    FechaCalculoUtc DATETIME2 NOT NULL,
                    FechaExpiracionUtc DATETIME2 NOT NULL,
                    UltimoUsoUtc DATETIME2 NOT NULL,
                    NumeroUsos INT NOT NULL
                );
                CREATE UNIQUE INDEX IX_RutasCache_ClaveRuta ON RutasCache(ClaveRuta);
                CREATE INDEX IX_RutasCache_FechaExpiracionUtc ON RutasCache(FechaExpiracionUtc);
            END
            ELSE
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID('RutasCache') AND name = 'UQ_RutasCache_ClaveRuta')
                    ALTER TABLE RutasCache DROP CONSTRAINT UQ_RutasCache_ClaveRuta;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('RutasCache') AND name = 'IX_RutasCache_ClaveRuta')
                    CREATE UNIQUE INDEX IX_RutasCache_ClaveRuta ON RutasCache(ClaveRuta);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('RutasCache') AND name = 'IX_RutasCache_FechaExpiracionUtc')
                    CREATE INDEX IX_RutasCache_FechaExpiracionUtc ON RutasCache(FechaExpiracionUtc);
                DELETE FROM RutasCache WHERE FechaExpiracionUtc <= SYSUTCDATETIME();
            END
        ");

        // Ensure additional container fields exist in databases created before they were introduced.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'Solicitudes', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('Solicitudes', 'TarifaAplicada') IS NULL
                    ALTER TABLE Solicitudes ADD TarifaAplicada CHAR(2) NULL;
                IF COL_LENGTH('Solicitudes', 'CodigoClienteManual') IS NULL
                    ALTER TABLE Solicitudes ADD CodigoClienteManual VARCHAR(25) NULL;
                IF COL_LENGTH('Solicitudes', 'AlbaranPlanta') IS NULL
                    ALTER TABLE Solicitudes ADD AlbaranPlanta VARCHAR(20) NULL;
                IF COL_LENGTH('Solicitudes', 'KgAlbaran') IS NULL
                    ALTER TABLE Solicitudes ADD KgAlbaran INT NULL;
                IF COL_LENGTH('Solicitudes', 'HoraPesaje') IS NULL
                    ALTER TABLE Solicitudes ADD HoraPesaje TIME NULL;
                IF COL_LENGTH('Solicitudes', 'FechaPesaje') IS NULL
                    ALTER TABLE Solicitudes ADD FechaPesaje DATE NULL;
                IF OBJECT_ID('SolicitudTiquesPesaje', 'U') IS NULL
                BEGIN
                    CREATE TABLE SolicitudTiquesPesaje (
                        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SolicitudTiquesPesaje PRIMARY KEY,
                        IdSolicitud INT NOT NULL,
                        IdPlanta INT NULL,
                        RutaArchivo VARCHAR(500) NOT NULL,
                        NombreArchivo VARCHAR(150) NULL,
                        TextoOcr NVARCHAR(MAX) NULL,
                        NumeroAlbaran VARCHAR(20) NULL,
                        Matricula VARCHAR(20) NULL,
                        Fecha DATE NULL,
                        Hora TIME NULL,
                        PesoNetoKg INT NULL,
                        Confianza DECIMAL(5,4) NULL,
                        Confirmado BIT NOT NULL CONSTRAINT DF_SolicitudTiquesPesaje_Confirmado DEFAULT (0),
                        FechaCreacion DATETIME2 NOT NULL,
                        FechaConfirmacion DATETIME2 NULL,
                        UsuarioConfirmacion NVARCHAR(256) NULL
                    );
                    CREATE INDEX IX_SolicitudTiquesPesaje_IdSolicitud_FechaCreacion
                        ON SolicitudTiquesPesaje (IdSolicitud, FechaCreacion);
                    CREATE INDEX IX_SolicitudTiquesPesaje_IdPlanta_NumeroAlbaran
                        ON SolicitudTiquesPesaje (IdPlanta, NumeroAlbaran);
                END;
                IF COL_LENGTH('SolicitudTiquesPesaje', 'NumeroProducto') IS NULL
                    ALTER TABLE SolicitudTiquesPesaje ADD NumeroProducto NVARCHAR(20) NULL;
                IF OBJECT_ID('ArticulosTique', 'U') IS NULL
                    CREATE TABLE ArticulosTique (Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ArticulosTique PRIMARY KEY, NumeroProducto NVARCHAR(20) NOT NULL, CodigoArticuloSage NVARCHAR(8) NOT NULL);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('ArticulosTique') AND name = 'IX_ArticulosTique_NumeroProducto')
                    CREATE UNIQUE INDEX IX_ArticulosTique_NumeroProducto ON ArticulosTique(NumeroProducto);
                IF COL_LENGTH('Solicitudes', 'AlbaranSerieSage') IS NULL
                    ALTER TABLE Solicitudes ADD AlbaranSerieSage VARCHAR(2) NULL;
                IF COL_LENGTH('Solicitudes', 'AlbaranNumeroSage') IS NULL
                    ALTER TABLE Solicitudes ADD AlbaranNumeroSage VARCHAR(10) NULL;
                IF COL_LENGTH('Solicitudes', 'TipoResiduo') IS NULL
                    ALTER TABLE Solicitudes ADD TipoResiduo VARCHAR(8) NULL;
                IF OBJECT_ID('SolicitudFotos', 'U') IS NULL
                BEGIN
                    CREATE TABLE SolicitudFotos (
                        IdSolicitud INT NOT NULL,
                        RutaArchivo VARCHAR(255) NOT NULL,
                        NombreArchivo VARCHAR(150) NULL,
                        FechaCreacion DATETIME2 NOT NULL
                    );
                    CREATE INDEX IX_SolicitudFotos_IdSolicitud_FechaCreacion ON SolicitudFotos (IdSolicitud, FechaCreacion);
                END;
                IF COL_LENGTH('Solicitudes', 'CodigoAmbosEntrega') IS NULL
                    ALTER TABLE Solicitudes ADD CodigoAmbosEntrega NVARCHAR(20) NULL;
                IF COL_LENGTH('Solicitudes', 'Codigo3Entrega') IS NULL
                    ALTER TABLE Solicitudes ADD Codigo3Entrega NVARCHAR(20) NULL;
                IF COL_LENGTH('Solicitudes', 'Codigo4Entrega') IS NULL
                    ALTER TABLE Solicitudes ADD Codigo4Entrega NVARCHAR(20) NULL;
                IF COL_LENGTH('Solicitudes', 'CodigoAmbosRecogida') IS NULL
                    ALTER TABLE Solicitudes ADD CodigoAmbosRecogida NVARCHAR(20) NULL;
            END

            IF OBJECT_ID(N'Tareas', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('Tareas', 'Recoger1') IS NULL ALTER TABLE Tareas ADD Recoger1 BIT NOT NULL CONSTRAINT DF_Tareas_Recoger1 DEFAULT (0);
                IF COL_LENGTH('Tareas', 'Recoger2') IS NULL ALTER TABLE Tareas ADD Recoger2 BIT NOT NULL CONSTRAINT DF_Tareas_Recoger2 DEFAULT (0);
                IF COL_LENGTH('Tareas', 'Entrega1') IS NULL ALTER TABLE Tareas ADD Entrega1 BIT NOT NULL CONSTRAINT DF_Tareas_Entrega1 DEFAULT (0);
                IF COL_LENGTH('Tareas', 'Entrega2') IS NULL ALTER TABLE Tareas ADD Entrega2 BIT NOT NULL CONSTRAINT DF_Tareas_Entrega2 DEFAULT (0);
                IF COL_LENGTH('Tareas', 'Entrega3') IS NULL ALTER TABLE Tareas ADD Entrega3 BIT NOT NULL CONSTRAINT DF_Tareas_Entrega3 DEFAULT (0);
                IF COL_LENGTH('Tareas', 'Entrega4') IS NULL ALTER TABLE Tareas ADD Entrega4 BIT NOT NULL CONSTRAINT DF_Tareas_Entrega4 DEFAULT (0);
                IF COL_LENGTH('Tareas', 'NoSavall') IS NULL ALTER TABLE Tareas ADD NoSavall BIT NOT NULL CONSTRAINT DF_Tareas_NoSavall DEFAULT (0);
                IF COL_LENGTH('Tareas', 'CreaAlbaran') IS NULL ALTER TABLE Tareas ADD CreaAlbaran BIT NOT NULL CONSTRAINT DF_Tareas_CreaAlbaran DEFAULT (0);

                UPDATE Tareas SET Recoger1 = 0 WHERE Recoger1 IS NULL;
                UPDATE Tareas SET Recoger2 = 0 WHERE Recoger2 IS NULL;
                UPDATE Tareas SET Entrega1 = 0 WHERE Entrega1 IS NULL;
                UPDATE Tareas SET Entrega2 = 0 WHERE Entrega2 IS NULL;
                UPDATE Tareas SET CreaAlbaran = 0 WHERE CreaAlbaran IS NULL;

                IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Tareas') AND name = 'Recoger1' AND is_nullable = 1) ALTER TABLE Tareas ALTER COLUMN Recoger1 BIT NOT NULL;
                IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Tareas') AND name = 'Recoger2' AND is_nullable = 1) ALTER TABLE Tareas ALTER COLUMN Recoger2 BIT NOT NULL;
                IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Tareas') AND name = 'Entrega1' AND is_nullable = 1) ALTER TABLE Tareas ALTER COLUMN Entrega1 BIT NOT NULL;
                IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Tareas') AND name = 'Entrega2' AND is_nullable = 1) ALTER TABLE Tareas ALTER COLUMN Entrega2 BIT NOT NULL;
                IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Tareas') AND name = 'CreaAlbaran' AND is_nullable = 1) ALTER TABLE Tareas ALTER COLUMN CreaAlbaran BIT NOT NULL;
            END
        ");

        // Desde agosto de 2026 TipoResiduo conserva el código del artículo Sage,
        // no su descripción. Convertimos los valores históricos antes de acortar la columna.
        var articulosResiduo = await sageGestionContext.Articulos.AsNoTracking()
            .Where(a => (a.Familia.Trim() == "00002" || a.Familia.Trim() == "00003")
                && !string.IsNullOrWhiteSpace(a.Nombre))
            .Select(a => new { Codigo = a.Codigo.Trim(), Nombre = a.Nombre.Trim() })
            .ToListAsync();
        var codigosPorNombre = articulosResiduo
            .Where(a => a.Codigo.Length <= 8)
            .GroupBy(a => a.Nombre, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().Codigo, StringComparer.OrdinalIgnoreCase);
        var solicitudesConResiduoAnterior = await context.Solicitudes
            .Where(s => !string.IsNullOrEmpty(s.TipoResiduo) && s.TipoResiduo.Length > 8)
            .ToListAsync();
        foreach (var solicitud in solicitudesConResiduoAnterior)
        {
            var descripcion = solicitud.TipoResiduo!.Trim();
            if (!codigosPorNombre.TryGetValue(descripcion, out var codigo))
                throw new InvalidOperationException($"No se ha podido convertir el tipo de residuo histórico de la solicitud #{solicitud.IdSolicitud}: '{descripcion}'.");
            solicitud.TipoResiduo = codigo;
        }
        if (solicitudesConResiduoAnterior.Count > 0)
            await context.SaveChangesAsync();

        await context.Database.ExecuteSqlRawAsync(@"
            IF COL_LENGTH('Solicitudes', 'TipoResiduo') IS NOT NULL
               AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'TipoResiduo' AND max_length <> 8)
                ALTER TABLE Solicitudes ALTER COLUMN TipoResiduo VARCHAR(8) NULL;
        ");

        // Create TareasRelaciones table if it does not exist (in case DB already existed)
        await context.Database.ExecuteSqlRawAsync(@"
            IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='TareasRelaciones' and xtype='U')
            BEGIN
                CREATE TABLE TareasRelaciones (
                    IdTareaOrigen INT NOT NULL,
                    IdTareaDestino INT NOT NULL,
                    CONSTRAINT PK_TareasRelaciones PRIMARY KEY (IdTareaOrigen, IdTareaDestino),
                    CONSTRAINT FK_TareasRelaciones_Tareas_Origen FOREIGN KEY (IdTareaOrigen) REFERENCES Tareas (IdTarea) ON DELETE NO ACTION,
                    CONSTRAINT FK_TareasRelaciones_Tareas_Destino FOREIGN KEY (IdTareaDestino) REFERENCES Tareas (IdTarea) ON DELETE NO ACTION
                );
            END
        ");

        try
        {
            // Create the EstadosSolicitud table if it doesn't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='EstadosSolicitud' and xtype='U')
                BEGIN
                    CREATE TABLE EstadosSolicitud (
                        IdEstado INT PRIMARY KEY,
                        Descripcion NVARCHAR(100) NULL
                    );
                END
            ");

            // Ensure Plantas has at least one record to act as default
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT 1 FROM Plantas)
                BEGIN
                    INSERT INTO Plantas (Nombre, Direccion, Poblacion, CodigoPostal) 
                    VALUES ('Planta Principal', 'Dirección Principal', 'Población Principal', '00000');
                END
            ");

            // Ensure Contenedores has IdPlanta column (step 1: Add column as NULL first to avoid batch compilation error)
            await context.Database.ExecuteSqlRawAsync(@"
                IF EXISTS (SELECT * FROM sysobjects WHERE name='Contenedores' and xtype='U')
                BEGIN
                    IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Contenedores') AND name = 'IdPlanta')
                    BEGIN
                        ALTER TABLE Contenedores ADD IdPlanta INT NULL;
                    END
                END
            ");

            // Ensure Contenedores has IdPlanta column values set (step 2: Set default values dynamically)
            await context.Database.ExecuteSqlRawAsync(@"
                IF EXISTS (SELECT * FROM sysobjects WHERE name='Contenedores' and xtype='U')
                BEGIN
                    IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Contenedores') AND name = 'IdPlanta')
                    BEGIN
                        DECLARE @DefaultPlantaId INT;
                        SELECT TOP 1 @DefaultPlantaId = IdPlanta FROM Plantas;
                        
                        IF @DefaultPlantaId IS NOT NULL
                        BEGIN
                            -- Run via sp_executesql to defer compilation of update statement until the column exists
                            EXEC sp_executesql N'UPDATE Contenedores SET IdPlanta = @plantaId WHERE IdPlanta IS NULL', N'@plantaId INT', @DefaultPlantaId;
                        END
                    END
                END
            ");

            // Ensure Contenedores has IdPlanta column NOT NULL and Foreign Key set (step 3)
            await context.Database.ExecuteSqlRawAsync(@"
                IF EXISTS (SELECT * FROM sysobjects WHERE name='Contenedores' and xtype='U')
                BEGIN
                    IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Contenedores') AND name = 'IdPlanta')
                    BEGIN
                        -- Set column to NOT NULL
                        ALTER TABLE Contenedores ALTER COLUMN IdPlanta INT NOT NULL;
                        
                        -- Add foreign key constraint
                        IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE name = 'FK_Contenedores_Plantas_IdPlanta')
                        BEGIN
                            ALTER TABLE Contenedores
                            ADD CONSTRAINT FK_Contenedores_Plantas_IdPlanta
                            FOREIGN KEY (IdPlanta) REFERENCES Plantas(IdPlanta);
                        END
                    END
                END
            ");

            // Create the Prioridades table if it doesn't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF EXISTS (SELECT * FROM sysobjects WHERE name='Prioridades' and xtype='U')
                BEGIN
                    IF COLUMNPROPERTY(OBJECT_ID('Prioridades'), 'IdPrioridad', 'IsIdentity') = 0
                    BEGIN
                        DROP TABLE Prioridades;
                    END
                END

                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='Prioridades' and xtype='U')
                BEGIN
                    CREATE TABLE Prioridades (
                        IdPrioridad INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        Codigo INT NULL,
                        Descripcion NVARCHAR(100) COLLATE Modern_Spanish_CI_AS NULL,
                        BgColor NVARCHAR(20) COLLATE Modern_Spanish_CI_AS NULL,
                        TextColor NVARCHAR(20) COLLATE Modern_Spanish_CI_AS NULL
                    );
                END
            ");

            // Create the Tareas table if it doesn't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='Tareas' and xtype='U')
                BEGIN
                    CREATE TABLE Tareas (
                        IdTarea INT PRIMARY KEY,
                        Tarea NVARCHAR(150) NOT NULL,
                        CreaAlbaran BIT NOT NULL CONSTRAINT DF_Tareas_CreaAlbaran DEFAULT (0)
                    );
                END
            ");
            
            // Add presentation and filtering columns to EstadosSolicitud if they don't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('EstadosSolicitud') AND name = 'BgColor')
                BEGIN
                    ALTER TABLE EstadosSolicitud ADD BgColor NVARCHAR(20) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('EstadosSolicitud') AND name = 'TextColor')
                BEGIN
                    ALTER TABLE EstadosSolicitud ADD TextColor NVARCHAR(20) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('EstadosSolicitud') AND name = 'Filtrar')
                BEGIN
                    ALTER TABLE EstadosSolicitud ADD Filtrar BIT NOT NULL CONSTRAINT DF_EstadosSolicitud_Filtrar DEFAULT 0;
                END
            ");
            
            // Add the foreign key constraint on Solicitudes if it doesn't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.foreign_keys WHERE name = 'FK_Solicitudes_EstadosSolicitud_Estado')
                BEGIN
                    ALTER TABLE Solicitudes
                    ADD CONSTRAINT FK_Solicitudes_EstadosSolicitud_Estado
                    FOREIGN KEY (Estado) REFERENCES EstadosSolicitud(IdEstado);
                END
            ");

            // Add client and FechaInicial columns if they don't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'NombreCliente')
                BEGIN
                    ALTER TABLE Solicitudes ADD NombreCliente NVARCHAR(200) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'DireccionCliente')
                BEGIN
                    ALTER TABLE Solicitudes ADD DireccionCliente NVARCHAR(200) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'PoblacionCliente')
                BEGIN
                    ALTER TABLE Solicitudes ADD PoblacionCliente NVARCHAR(100) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'TelefonoCliente')
                BEGIN
                    ALTER TABLE Solicitudes ADD TelefonoCliente NVARCHAR(20) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'FechaInicial')
                BEGIN
                    ALTER TABLE Solicitudes ADD FechaInicial DATETIME2 NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'Encargado')
                BEGIN
                    ALTER TABLE Solicitudes ADD Encargado NVARCHAR(100) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'Movil')
                BEGIN
                    ALTER TABLE Solicitudes ADD Movil NVARCHAR(20) NULL;
                END
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'NombreObra')
                BEGIN
                    ALTER TABLE Solicitudes ADD NombreObra NVARCHAR(200) NULL;
                END
            ");

            // Seed sample data for these columns where null
            await context.Database.ExecuteSqlRawAsync(@"
                UPDATE Solicitudes SET 
                    NombreCliente = COALESCE(NombreCliente, 'CONSTRUCCIONES SAVALL S.L.'),
                    DireccionCliente = COALESCE(DireccionCliente, 'Calle Mayor 12, Pta 4'),
                    PoblacionCliente = COALESCE(PoblacionCliente, 'Gandia'),
                    TelefonoCliente = COALESCE(TelefonoCliente, '600123456'),
                    FechaInicial = COALESCE(FechaInicial, DATEADD(day, -5, GETDATE()))
                WHERE NombreCliente IS NULL OR FechaInicial IS NULL;
            ");

            // Add decimal coordinate and update tracking columns to Solicitudes if they don't exist
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'Latitud')
                BEGIN
                    ALTER TABLE Solicitudes ADD Latitud DECIMAL(9,6) NULL;
                END
            ");

            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'Longitud')
                BEGIN
                    ALTER TABLE Solicitudes ADD Longitud DECIMAL(9,6) NULL;
                END
            ");

            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'FechaActualizacion')
                BEGIN
                    ALTER TABLE Solicitudes ADD FechaActualizacion DATETIME NULL;
                END
            ");

            await context.Database.ExecuteSqlRawAsync(@"
                SET QUOTED_IDENTIFIER ON;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'Ubicacion')
                BEGIN
                    ALTER TABLE Solicitudes ADD Ubicacion AS CASE WHEN Latitud IS NOT NULL AND Longitud IS NOT NULL THEN geography::Point(CAST(Latitud AS float), CAST(Longitud AS float), 4326) ELSE NULL END PERSISTED;
                END
            ");

            await context.Database.ExecuteSqlRawAsync(@"
                IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Solicitudes') AND name = 'IdConductor' AND is_nullable = 0)
                BEGIN
                    ALTER TABLE Solicitudes ALTER COLUMN IdConductor INT NULL;
                END
            ");
        }
        catch { }

        // Seed Roles
        string[] roleNames = { "Administrador", "Conductor", "Operario" };
        foreach (var roleName in roleNames)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }

        // Seed Admin User
        var adminEmail = "admin@savall.com";
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser == null)
        {
            adminUser = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true,
                Tecnico = "Admin"
            };
            var result = await userManager.CreateAsync(adminUser, "Admin123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, "Administrador");
            }
        }

        // Seed some sample cargos if empty
        if (!await context.Cargos.AnyAsync())
        {
            context.Cargos.AddRange(
                new Cargo { Descripcion = "Conductor" },
                new Cargo { Descripcion = "Operario de Planta" },
                new Cargo { Descripcion = "Administrativo" }
            );
            await context.SaveChangesAsync();
        }

       // Seed or update Tareas
await context.Database.ExecuteSqlRawAsync(@"SET IDENTITY_INSERT Tareas ON;");
        var tareas = new List<Tarea>
        {
            new Tarea { IdTarea = 9, NombreTarea = "1 CAMBIO 5m³" },
            new Tarea { IdTarea = 8, NombreTarea = "1 CAMBIO 7m³ BALDAS" },
            new Tarea { IdTarea = 21, NombreTarea = "1 CAMBIO ARENA" },
            new Tarea { IdTarea = 24, NombreTarea = "1 CAMBIO CAJÓN  30m³" },
            new Tarea { IdTarea = 25, NombreTarea = "1 CAMBIO CAJÓN 40m³" },
            new Tarea { IdTarea = 29, NombreTarea = "1 CAMBIO medio ZA RECICLA-ARENA" },
            new Tarea { IdTarea = 19, NombreTarea = "1 CAMBIO ZAH ALGUEÑA" },
            new Tarea { IdTarea = 18, NombreTarea = "1 CAMBIO ZAH RECICLADA" },
            new Tarea { IdTarea = 14, NombreTarea = "1 ENTREGA 5m³" },
            new Tarea { IdTarea = 1, NombreTarea = "1 ENTREGA 7m³BALDAS" },
            new Tarea { IdTarea = 20, NombreTarea = "1 ENTREGA ARENA" },
            new Tarea { IdTarea = 22, NombreTarea = "1 ENTREGA CAJÓN  30m³" },
            new Tarea { IdTarea = 23, NombreTarea = "1 ENTREGA CAJÓN  40m³" },
            new Tarea { IdTarea = 30, NombreTarea = "1 ENTREGA medio ZA RECICLA-ARENA" },
            new Tarea { IdTarea = 17, NombreTarea = "1 ENTREGA ZAH ALGUEÑA" },
            new Tarea { IdTarea = 16, NombreTarea = "1 ENTREGA ZAH RECICLADA" },
            new Tarea { IdTarea = 11, NombreTarea = "1 MOVIMIENTO" },
            new Tarea { IdTarea = 15, NombreTarea = "1 PORTE" },
            new Tarea { IdTarea = 10, NombreTarea = "1 RETIRADA 5m³" },
            new Tarea { IdTarea = 7, NombreTarea = "1 RETIRADA 7m³BALDAS" },
            new Tarea { IdTarea = 26, NombreTarea = "1 RETIRADA CAJÓN  30m³" },
            new Tarea { IdTarea = 27, NombreTarea = "1 RETIRADA CAJÓN  40m³" },
            new Tarea { IdTarea = 32, NombreTarea = "CONTENEDOR AGUA" },
            new Tarea { IdTarea = 33, NombreTarea = "RECORDATORIO" },
            new Tarea { IdTarea = 31, NombreTarea = "TASA" },
            new Tarea { IdTarea = 28, NombreTarea = "VACACIONES" }
        };

        foreach (var tarea in tareas)
        {
            var dbTarea = await context.Tareas.FindAsync(tarea.IdTarea);
            if (dbTarea == null)
            {
                context.Tareas.Add(tarea);
            }
        }
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlRawAsync(@"SET IDENTITY_INSERT Tareas OFF;");

        // Seed TareasRelaciones
        if (!context.TareasRelaciones.Any())
        {
            var dbTareas = await context.Tareas.ToListAsync();
            var relaciones = new List<TareaRelacion>();

            foreach (var origen in dbTareas)
            {
                var nombreOrigen = origen.NombreTarea.ToUpper();
                
                foreach (var destino in dbTareas)
                {
                    var nombreDestino = destino.NombreTarea.ToUpper();

                    // Regla 1: Si la última fue ENTREGA o CAMBIO, se permite RETIRADA, CAMBIO, MOVIMIENTO, PORTE
                    if (nombreOrigen.Contains("ENTREGA") || nombreOrigen.Contains("CAMBIO"))
                    {
                        if (nombreDestino.Contains("RETIRADA") || 
                            nombreDestino.Contains("CAMBIO") || 
                            nombreDestino.Contains("MOVIMIENTO") || 
                            nombreDestino.Contains("PORTE"))
                        {
                            relaciones.Add(new TareaRelacion { IdTareaOrigen = origen.IdTarea, IdTareaDestino = destino.IdTarea });
                        }
                    }
                    // Regla 2: Si la última fue RETIRADA, se permite ENTREGA, PORTE
                    else if (nombreOrigen.Contains("RETIRADA"))
                    {
                        if (nombreDestino.Contains("ENTREGA") || nombreDestino.Contains("PORTE"))
                        {
                            relaciones.Add(new TareaRelacion { IdTareaOrigen = origen.IdTarea, IdTareaDestino = destino.IdTarea });
                        }
                    }
                    // Regla 3: Si la última fue MOVIMIENTO o PORTE, se permite cualquiera de los flujos operativos estándar
                    else if (nombreOrigen.Contains("MOVIMIENTO") || nombreOrigen.Contains("PORTE"))
                    {
                        if (nombreDestino.Contains("ENTREGA") || 
                            nombreDestino.Contains("RETIRADA") || 
                            nombreDestino.Contains("CAMBIO") || 
                            nombreDestino.Contains("MOVIMIENTO") || 
                            nombreDestino.Contains("PORTE"))
                        {
                            relaciones.Add(new TareaRelacion { IdTareaOrigen = origen.IdTarea, IdTareaDestino = destino.IdTarea });
                        }
                    }
                }
            }

            if (relaciones.Any())
            {
                context.TareasRelaciones.AddRange(relaciones);
                await context.SaveChangesAsync();
            }
        }

        // Seed or update EstadosSolicitud
        var estados = new List<EstadoSolicitud>
        {
            new EstadoSolicitud { IdEstado = 1, Descripcion = "Introducido no enviado", BgColor = "#ffffff", TextColor = "#002060", Filtrar = true },
            new EstadoSolicitud { IdEstado = 2, Descripcion = "Whatsapp enviado", BgColor = "#38b449", TextColor = "#ffffff" },
            new EstadoSolicitud { IdEstado = 3, Descripcion = "Leer observaciones", BgColor = "#dbe5f1", TextColor = "#002060", Filtrar = true },
            new EstadoSolicitud { IdEstado = 4, Descripcion = "No seguir contenedor", BgColor = "#ffc000", TextColor = "#000000" },
            new EstadoSolicitud { IdEstado = 5, Descripcion = "Finalizado servicio", BgColor = "#8db4e2", TextColor = "#002060", EstadoServicio = EstadoServicio.RutaFinalizada },
            new EstadoSolicitud { IdEstado = 6, Descripcion = "Anulado / reprogramado", BgColor = "#ff0000", TextColor = "#ffffff", Filtrar = true },
            new EstadoSolicitud { IdEstado = 7, Descripcion = "Falta disponibilidad contenedor", BgColor = "#ffffff", TextColor = "#ff0000" },
            new EstadoSolicitud { IdEstado = 8, Descripcion = "Servicio iniciado", BgColor = "#198754", TextColor = "#ffffff", Filtrar = true, EstadoServicio = EstadoServicio.RutaObra },
            new EstadoSolicitud { IdEstado = 9, Descripcion = "Adjudicado", BgColor = "#0d6efd", TextColor = "#ffffff", Filtrar = true, EstadoServicio = EstadoServicio.RutaSinIniciar },
            new EstadoSolicitud { IdEstado = 10, Descripcion = "Ruta a Planta", BgColor = "#f58220", TextColor = "#ffffff", EstadoServicio = EstadoServicio.RutaPlanta }
        };

        foreach (var estado in estados)
        {
            var dbEstado = await context.EstadosSolicitud.FindAsync(estado.IdEstado);
            if (dbEstado == null)
            {
                context.EstadosSolicitud.Add(estado);
            }
            else
            {
                if (dbEstado.Descripcion != estado.Descripcion)
                {
                    dbEstado.Descripcion = estado.Descripcion;
                }
                if (dbEstado.BgColor != estado.BgColor)
                {
                    dbEstado.BgColor = estado.BgColor;
                }
                if (dbEstado.TextColor != estado.TextColor)
                {
                    dbEstado.TextColor = estado.TextColor;
                }
            }
        }
        await context.SaveChangesAsync();

        await AsegurarEstadoObraTerminadaAsync(context);

        var parametroDb = await context.Parametros.FirstOrDefaultAsync();
        if (parametroDb != null)
        {
            var validEstados = await context.EstadosSolicitud.Select(e => e.IdEstado).ToListAsync();
            bool modified = false;

            if (validEstados.Count > 0)
            {
                int defaultId = validEstados.First();

                if (!parametroDb.EstadoPendiente.HasValue || !validEstados.Contains(parametroDb.EstadoPendiente.Value))
                {
                    parametroDb.EstadoPendiente = validEstados.Contains(1) ? 1 : defaultId;
                    modified = true;
                }
                if (!parametroDb.EstadoAdjudicado.HasValue || !validEstados.Contains(parametroDb.EstadoAdjudicado.Value))
                {
                    parametroDb.EstadoAdjudicado = validEstados.Contains(2) ? 2 : (validEstados.Contains(9) ? 9 : defaultId);
                    modified = true;
                }
                if (!parametroDb.EstadoIniciado.HasValue || !validEstados.Contains(parametroDb.EstadoIniciado.Value))
                {
                    parametroDb.EstadoIniciado = validEstados.Contains(3) ? 3 : (validEstados.Contains(8) ? 8 : defaultId);
                    modified = true;
                }
                if (!parametroDb.EstadoFinalizado.HasValue || !validEstados.Contains(parametroDb.EstadoFinalizado.Value))
                {
                    parametroDb.EstadoFinalizado = validEstados.Contains(4) ? 4 : (validEstados.Contains(5) ? 5 : defaultId);
                    modified = true;
                }
                if (!parametroDb.EstadoReprogramacion.HasValue || !validEstados.Contains(parametroDb.EstadoReprogramacion.Value))
                {
                    parametroDb.EstadoReprogramacion = validEstados.Contains(5) ? 5 : (validEstados.Contains(6) ? 6 : defaultId);
                    modified = true;
                }
            }

            if (modified) await context.SaveChangesAsync();
        }

        // Seed some sample operarios if empty
        if (!await context.Operarios.AnyAsync())
        {
            var conductorCargo = await context.Cargos.FirstOrDefaultAsync(c => c.Descripcion == "Conductor");
            int? cargoId = conductorCargo?.IdCargo;

            context.Operarios.AddRange(
                new Operario { Nombre = "ALEXIS", Telefono = "600111222", IdCargo = cargoId, Activo = true, Obras = true, Mensajes = true },
                new Operario { Nombre = "DAVID", Telefono = "600333444", IdCargo = cargoId, Activo = true, Obras = true, Mensajes = true },
                new Operario { Nombre = "VICTOR", Telefono = "600555666", IdCargo = cargoId, Activo = true, Obras = true, Mensajes = true }
            );
            await context.SaveChangesAsync();
        }

        // Ensure we have at least 100 sample solicitudes
        var existingCount = await context.Solicitudes.CountAsync();
        if (existingCount < 100)
        {
            var operariosList = await context.Operarios.ToListAsync();
            var alexisId = operariosList.FirstOrDefault(o => o.Nombre == "ALEXIS")?.IdOperario ?? 1;
            var davidId = operariosList.FirstOrDefault(o => o.Nombre == "DAVID")?.IdOperario ?? 2;
            var victorId = operariosList.FirstOrDefault(o => o.Nombre == "VICTOR")?.IdOperario ?? 3;

            var random = new Random();
            var listToAdd = new List<Solicitud>();

            if (existingCount == 0)
            {
                listToAdd.AddRange(new[]
                {
                    new Solicitud { IdConductor = alexisId, IdTipoTarea = 1, FechaSolicitud = DateTime.Today.AddDays(-1), FechaTarea = DateTime.Today, Prioridad = 1, CodigoEntrega = "ENT-101", Estado = 1, Observaciones = "Primer servicio introducido", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) },
                    new Solicitud { IdConductor = davidId, IdTipoTarea = 2, FechaSolicitud = DateTime.Today.AddDays(-1), FechaTarea = DateTime.Today, Prioridad = 2, CodigoRecogida = "REC-202", Estado = 2, Observaciones = "Enviado por WhatsApp", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) },
                    new Solicitud { IdConductor = alexisId, IdTipoTarea = 3, FechaSolicitud = DateTime.Today.AddDays(-2), FechaTarea = DateTime.Today, Prioridad = 3, CodigoEntrega = "SUS-303", Estado = 3, Observaciones = "LEER OBSERVACIONES URGENTES", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) },
                    new Solicitud { IdConductor = davidId, IdTipoTarea = 1, FechaSolicitud = DateTime.Today.AddDays(-1), FechaTarea = DateTime.Today, Prioridad = 1, CodigoEntrega = "ENT-104", Estado = 4, Observaciones = "No seguimiento contenedor", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) },
                    new Solicitud { IdConductor = victorId, IdTipoTarea = 2, FechaSolicitud = DateTime.Today.AddDays(-1), FechaTarea = DateTime.Today, Prioridad = 2, CodigoRecogida = "REC-205", Estado = 5, Observaciones = "Finalizado correctamente", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) },
                    new Solicitud { IdConductor = alexisId, IdTipoTarea = 1, FechaSolicitud = DateTime.Today.AddDays(-3), FechaTarea = DateTime.Today, Prioridad = 3, CodigoEntrega = "ENT-106", Estado = 6, Observaciones = "Anulado por el cliente", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) },
                    new Solicitud { IdConductor = victorId, IdTipoTarea = 2, FechaSolicitud = DateTime.Today.AddDays(-1), FechaTarea = DateTime.Today, Prioridad = 1, CodigoRecogida = "REC-207", Estado = 7, Observaciones = "Falta disponibilidad del contenedor de 5m³", NombreCliente = "CONSTRUCCIONES SAVALL S.L.", DireccionCliente = "Calle Mayor 12, Pta 4", PoblacionCliente = "Gandia", TelefonoCliente = "600123456", FechaInicial = DateTime.Today.AddDays(-5) }
                });
            }

            int needed = 100 - (existingCount + listToAdd.Count);
            string[] clientes = { "PRODUCCIONES HNOS SAVALL S.A.", "EDIFICACIONES GANDIA SL", "REFORMAS LEVANTE", "OBRAS Y VÍAS S.L.", "CONSTRUCTORA PLAYA DE GANDIA" };
            string[] poblaciones = { "Gandia", "Oliva", "Daimuz", "Xeraco", "Bellreguard" };
            string[] direcciones = { "Av. de la Mar 45", "Calle San Vicente 12", "C/ Pintor Sorolla 8", "Plaza España 3", "Carrer Major 99" };
            string[] observaciones = { "Llamar antes de entregar", "Cuidado con cables eléctricos", "Dejar en la acera", "Requiere camión pequeño", "Urgente por la mañana", "Ninguna", "Confirmar con encargado" };

            for (int i = 0; i < needed; i++)
            {
                int conductorId = random.Next(1, 4) switch { 1 => alexisId, 2 => davidId, _ => victorId };
                int tipoTarea = random.Next(1, 4); // 1 = Entrega, 2 = Recogida, 3 = Sustitucion
                int estado = random.Next(1, 8); // Estado 1 al 7
                int clienteIdx = random.Next(clientes.Length);

                listToAdd.Add(new Solicitud
                {
                    IdConductor = conductorId,
                    IdTipoTarea = tipoTarea,
                    FechaSolicitud = DateTime.Today.AddDays(-random.Next(1, 5)),
                    FechaTarea = DateTime.Today,
                    FechaPrevista = DateTime.Today,
                    Prioridad = random.Next(1, 4),
                    CodigoEntrega = tipoTarea != 2 ? $"ENT-{200 + i}" : null,
                    CodigoRecogida = tipoTarea != 1 ? $"REC-{200 + i}" : null,
                    Estado = estado,
                    Observaciones = observaciones[random.Next(observaciones.Length)],
                    NombreCliente = clientes[clienteIdx],
                    DireccionCliente = direcciones[clienteIdx],
                    PoblacionCliente = poblaciones[clienteIdx],
                    TelefonoCliente = $"600{random.Next(100000, 999999)}",
                    FechaInicial = DateTime.Today.AddDays(-random.Next(5, 10))
                });
            }

            context.Solicitudes.AddRange(listToAdd);
        }

        // Shift dates dynamically so the dashboard always has today's data in development/demo
        var todayCount = await context.Solicitudes.CountAsync(s => s.FechaTarea == DateTime.Today);
        if (todayCount == 0 && await context.Solicitudes.AnyAsync())
        {
            var allSols = await context.Solicitudes.ToListAsync();
            foreach (var sol in allSols)
            {
                sol.FechaTarea = DateTime.Today;
                sol.FechaPrevista = DateTime.Today;
                sol.FechaSolicitud = DateTime.Today.AddDays(-1);
            }
            await context.SaveChangesAsync();
        }

        // Esquema de periodicidad de obras. La API no ejecuta migraciones EF en producción.
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'PeriodicidadesObra', N'U') IS NULL
            BEGIN
                CREATE TABLE PeriodicidadesObra (
                    IdPeriodicidadObra INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PeriodicidadesObra PRIMARY KEY,
                    ObraCodigo VARCHAR(5) NOT NULL,
                    Activa BIT NOT NULL CONSTRAINT DF_PeriodicidadesObra_Activa DEFAULT 0,
                    PendienteConfirmacion BIT NOT NULL CONSTRAINT DF_PeriodicidadesObra_PendienteConfirmacion DEFAULT 0,
                    Unidad INT NOT NULL,
                    Cantidad INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_Cantidad DEFAULT 1,
                    L INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_L DEFAULT 0, M INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_M DEFAULT 0, X INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_X DEFAULT 0, J INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_J DEFAULT 0, V INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_V DEFAULT 0, S INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_S DEFAULT 0, D INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_D DEFAULT 0,
                    HoraPrevista TIME NOT NULL,
                    TipoInicio INT NOT NULL,
                    FechaInicioManual DATE NULL,
                    FechaUltimaRealizada DATE NULL,
                    ProximaFecha DATE NULL,
                    IdTipoTarea INT NOT NULL,
                    FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_PeriodicidadesObra_FechaCreacion DEFAULT SYSUTCDATETIME(),
                    FechaActualizacion DATETIME2 NULL
                );
                CREATE UNIQUE INDEX IX_PeriodicidadesObra_ObraCodigo ON PeriodicidadesObra(ObraCodigo);
            END
            IF OBJECT_ID(N'PeriodicidadesObraEjecuciones', N'U') IS NULL
            BEGIN
                CREATE TABLE PeriodicidadesObraEjecuciones (
                    IdPeriodicidadObraEjecucion INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PeriodicidadesObraEjecuciones PRIMARY KEY,
                    IdPeriodicidadObra INT NOT NULL,
                    FechaPrevista DATE NOT NULL,
                    HoraPrevista TIME NOT NULL,
                    IdSolicitud INT NULL,
                    Estado INT NOT NULL CONSTRAINT DF_PeriodicidadesObraEjecuciones_Estado DEFAULT 1,
                    FechaRealizacion DATETIME2 NULL,
                    FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_PeriodicidadesObraEjecuciones_FechaCreacion DEFAULT SYSUTCDATETIME(),
                    CONSTRAINT FK_PeriodicidadesObraEjecuciones_PeriodicidadesObra FOREIGN KEY (IdPeriodicidadObra) REFERENCES PeriodicidadesObra(IdPeriodicidadObra) ON DELETE CASCADE
                );
                CREATE UNIQUE INDEX IX_PeriodicidadesObraEjecuciones_IdPeriodicidadObra_FechaPrevista ON PeriodicidadesObraEjecuciones(IdPeriodicidadObra, FechaPrevista);
            END
            IF COL_LENGTH(N'PeriodicidadesObra', N'PendienteConfirmacion') IS NULL
                ALTER TABLE PeriodicidadesObra ADD PendienteConfirmacion BIT NOT NULL CONSTRAINT DF_PeriodicidadesObra_PendienteConfirmacion DEFAULT 0;
            IF COL_LENGTH(N'PeriodicidadesObra', N'L') IS NULL
            BEGIN
                ALTER TABLE PeriodicidadesObra ADD L INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_L DEFAULT 0, M INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_M DEFAULT 0, X INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_X DEFAULT 0, J INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_J DEFAULT 0, V INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_V DEFAULT 0, S INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_S DEFAULT 0, D INT NOT NULL CONSTRAINT DF_PeriodicidadesObra_D DEFAULT 0;
                EXEC(N'UPDATE PeriodicidadesObra SET L = CASE WHEN DiaSemana = 1 THEN 1 ELSE 0 END, M = CASE WHEN DiaSemana = 2 THEN 1 ELSE 0 END, X = CASE WHEN DiaSemana = 3 THEN 1 ELSE 0 END, J = CASE WHEN DiaSemana = 4 THEN 1 ELSE 0 END, V = CASE WHEN DiaSemana = 5 THEN 1 ELSE 0 END, S = CASE WHEN DiaSemana = 6 THEN 1 ELSE 0 END, D = CASE WHEN DiaSemana = 7 THEN 1 ELSE 0 END;')
            END
            IF COL_LENGTH(N'Solicitudes', N'IdPeriodicidadObraEjecucion') IS NULL
                ALTER TABLE Solicitudes ADD IdPeriodicidadObraEjecucion INT NULL;
            SET ANSI_NULLS ON;
            SET QUOTED_IDENTIFIER ON;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Solicitudes_IdPeriodicidadObraEjecucion' AND object_id = OBJECT_ID(N'Solicitudes'))
                EXEC(N'CREATE UNIQUE INDEX IX_Solicitudes_IdPeriodicidadObraEjecucion ON Solicitudes(IdPeriodicidadObraEjecucion) WHERE IdPeriodicidadObraEjecucion IS NOT NULL');
        ");
        // Initialize SageGestion DB with tipo_iva table if it does not exist
        try
        {
            await sageGestionContext.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='tipo_iva' and xtype='U')
                BEGIN
                    CREATE TABLE tipo_iva (
                        CODIGO char(2) DEFAULT '' NOT NULL CONSTRAINT PK_tipo_iva PRIMARY KEY,
                        NOMBRE char(50) DEFAULT '' NOT NULL,
                        IVA numeric(20, 2) NOT NULL,
                        RECARG numeric(20, 2) DEFAULT 0.00 NOT NULL,
                        CTA_IV_SOP char(8) DEFAULT '' NOT NULL,
                        CTA_IV_REP char(8) DEFAULT '' NOT NULL,
                        CTA_RE_SOP char(8) DEFAULT '' NOT NULL,
                        CTA_RE_REP char(8) DEFAULT '' NOT NULL,
                        VISTA bit DEFAULT 1 NULL,
                        COMUNITARI int DEFAULT 1 NOT NULL,
                        INMOVIL bit DEFAULT 0 NOT NULL,
                        IVA_CEE char(2) DEFAULT '' NOT NULL,
                        DEDUCE bit DEFAULT 1 NOT NULL,
                        EXENTO bit DEFAULT 0 NOT NULL,
                        AG_VIAJE bit DEFAULT 0 NOT NULL,
                        PENDEVREP char(8) DEFAULT '' NOT NULL,
                        PENDEDSOP char(8) DEFAULT '' NOT NULL,
                        GUID char(50) DEFAULT '' NOT NULL,
                        IMPORTAR datetime DEFAULT NULL NULL,
                        RECSOPCDEV char(8) DEFAULT '' NOT NULL,
                        RECREPCDEV char(8) DEFAULT '' NOT NULL,
                        GRUPOIVA int DEFAULT 0 NOT NULL,
                        IVAEQUIERP char(2) DEFAULT '' NOT NULL,
                        TERRITERP int DEFAULT 0 NOT NULL,
                        GUID_ID char(50) DEFAULT newid() NOT NULL,
                        CREATED datetime DEFAULT getdate() NOT NULL,
                        MODIFIED datetime DEFAULT getdate() NOT NULL,
                        TIPO int DEFAULT 0 NOT NULL,
                        IGIC_IMPLI bit DEFAULT 0 NOT NULL,
                        PRTIVSOPND char(8) DEFAULT '' NOT NULL,
                        PRTIVSNDPD char(8) DEFAULT '' NOT NULL,
                        TIPO_IMP int DEFAULT 0 NOT NULL,
                        CERO bit DEFAULT 0 NOT NULL,
                        B_INV bit DEFAULT 0 NOT NULL
                    );
                END
            ");

            if (!await sageGestionContext.TipoIva.AnyAsync())
            {
                sageGestionContext.TipoIva.AddRange(
                    new TipoIvaSage50 { Codigo = "01", Nombre = "IVA GENERAL", Iva = 21.00m, Recarg = 5.20m, Vista = true },
                    new TipoIvaSage50 { Codigo = "02", Nombre = "IVA REDUCIDO", Iva = 10.00m, Recarg = 1.40m, Vista = true },
                    new TipoIvaSage50 { Codigo = "03", Nombre = "IVA SUPERREDUCIDO", Iva = 4.00m, Recarg = 0.50m, Vista = true },
                    new TipoIvaSage50 { Codigo = "04", Nombre = "EXENTO DE IVA", Iva = 0.00m, Recarg = 0.00m, Vista = true }
                );
                await sageGestionContext.SaveChangesAsync();
            }

            // Actualización de esquema para normativa DeCA
            await context.Database.ExecuteSqlRawAsync(@"
                IF OBJECT_ID(N'Parametros', N'U') IS NOT NULL
                BEGIN
                    IF COL_LENGTH('Parametros', 'AutorizacionTransporte') IS NULL
                        ALTER TABLE Parametros ADD AutorizacionTransporte CHAR(20) NULL;
                    IF COL_LENGTH('Parametros', 'UrlBasePublicaDeCa') IS NULL
                        ALTER TABLE Parametros ADD UrlBasePublicaDeCa NVARCHAR(255) NULL;
                END;

                IF OBJECT_ID(N'Solicitudes', N'U') IS NOT NULL
                BEGIN
                    IF COL_LENGTH('Solicitudes', 'GuidDeCa') IS NULL
                        ALTER TABLE Solicitudes ADD GuidDeCa NVARCHAR(50) NULL;
                    IF COL_LENGTH('Solicitudes', 'FechaHoraEmisionDeCa') IS NULL
                        ALTER TABLE Solicitudes ADD FechaHoraEmisionDeCa DATETIME2 NULL;
                    IF COL_LENGTH('Solicitudes', 'TipoDeCaEmitido') IS NULL
                        ALTER TABLE Solicitudes ADD TipoDeCaEmitido NVARCHAR(20) NULL;
                    IF COL_LENGTH('Solicitudes', 'RutaArchivoDeCa') IS NULL
                        ALTER TABLE Solicitudes ADD RutaArchivoDeCa NVARCHAR(255) NULL;
                    IF COL_LENGTH('Solicitudes', 'CubicajeM3DeCa') IS NULL
                        ALTER TABLE Solicitudes ADD CubicajeM3DeCa DECIMAL(8,2) NULL;
                END;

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
                END;

                INSERT INTO DocumentosDeCa (IdSolicitud, GuidDeCa, Tipo, FechaHoraEmision, RutaArchivo, UrlPublica)
                SELECT s.IdSolicitud, s.GuidDeCa, s.TipoDeCaEmitido, COALESCE(s.FechaHoraEmisionDeCa, GETDATE()), s.RutaArchivoDeCa, s.UrlPublicaDeCa
                FROM Solicitudes s
                WHERE s.GuidDeCa IS NOT NULL AND s.TipoDeCaEmitido IS NOT NULL AND s.RutaArchivoDeCa IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM DocumentosDeCa d WHERE d.IdSolicitud = s.IdSolicitud AND d.Tipo = s.TipoDeCaEmitido);
            ");
        }
        catch (Exception ex)
        {
            // Suppress error or log in dev
            Console.WriteLine($"Error initializing SageGestion DB (tipo_iva): {ex.Message}");
        }
    }
}
