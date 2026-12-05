using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ST1Savall.API.Data;
using ST1Savall.API.Services;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Controllers;

[ApiController]
[Route("api/parametros/sage")]
public sealed class SageConexionController : ControllerBase
{
    private readonly ApplicationDbContext context;
    private readonly SageConnectionProvider conexiones;

    public SageConexionController(ApplicationDbContext context, SageConnectionProvider conexiones)
    {
        this.context = context;
        this.conexiones = conexiones;
    }

    [HttpGet("seleccion")]
    public async Task<ActionResult<SageEmpresaConexion?>> Seleccion(CancellationToken cancellationToken)
    {
        var seleccion = conexiones.ObtenerEmpresa();
        if (seleccion is null) return Ok(null);

        // La tabla empresa de la BD seleccionada es la fuente autoritativa del
        // nombre que se debe presentar. Esto también repara selecciones antiguas
        // que pudieron haberse guardado con el campo intercambiado.
        try
        {
            await using var conexion = new SqlConnection(conexiones.ConexionGestion());
            await conexion.OpenAsync(cancellationToken);
            await using var comando = new SqlCommand("SELECT TOP (1) LTRIM(RTRIM(NOMBRE)) FROM dbo.empresa", conexion);
            var nombre = (await comando.ExecuteScalarAsync(cancellationToken))?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(nombre) && !string.Equals(nombre, seleccion.NombreEmpresa, StringComparison.Ordinal))
            {
                seleccion.NombreEmpresa = nombre;
                var persistida = await context.SageEmpresasConexion.FirstOrDefaultAsync(cancellationToken);
                if (persistida is not null)
                {
                    persistida.NombreEmpresa = nombre;
                    persistida.FechaActualizacionUtc = DateTime.UtcNow;
                    await context.SaveChangesAsync(cancellationToken);
                    seleccion = persistida;
                }
                conexiones.EstablecerEmpresa(seleccion);
            }
        }
        catch
        {
            // No impedir el uso de la API si temporalmente Sage no está accesible.
        }
        return Ok(seleccion);
    }

    [HttpGet("instancia")]
    public ActionResult<SageSqlInstanciaConfiguracion> Instancia() => Ok(conexiones.ObtenerInstancia());

    [HttpPut("instancia")]
    public async Task<ActionResult<SageSqlInstanciaConfiguracion>> GuardarInstancia(SageSqlInstanciaConfiguracion instancia)
    {
        if (string.IsNullOrWhiteSpace(instancia.Servidor))
            return BadRequest(new { message = "El servidor de Sage es obligatorio." });

        var actual = await context.SageSqlInstancias.FirstOrDefaultAsync();
        if (actual is null)
        {
            actual = new SageSqlInstanciaConfiguracion();
            context.SageSqlInstancias.Add(actual);
        }

        actual.Servidor = instancia.Servidor.Trim();
        actual.Instancia = string.IsNullOrWhiteSpace(instancia.Instancia) ? null : instancia.Instancia.Trim();
        actual.Puerto = instancia.Puerto;
        actual.Usuario = string.IsNullOrWhiteSpace(instancia.Usuario) ? null : instancia.Usuario.Trim();
        actual.ContrasenaProtegida = conexiones.ProtegerContrasena(instancia.Contrasena);
        actual.Autenticacion = string.IsNullOrWhiteSpace(actual.Usuario) ? "Windows" : "SQL Server";
        await context.SaveChangesAsync();
        conexiones.EstablecerInstancia(actual);
        return Ok(conexiones.ObtenerInstancia());
    }

    [HttpGet("empresas")]
    public async Task<ActionResult<IEnumerable<SageEmpresaDisponible>>> Empresas(int? ejercicio, CancellationToken cancellationToken)
    {
        try
        {
        const string sql = """
            SET NOCOUNT ON;
            CREATE TABLE #MapeoEmpresas (CodGrupo VARCHAR(10), NombreGrupo NVARCHAR(100), BDComun VARCHAR(20), Ejercicio VARCHAR(10), BDEmpresa VARCHAR(50), CodEmpresa VARCHAR(10), NombreEmpresa NVARCHAR(150), CIF VARCHAR(20), EsPredeterminado BIT, Inactivo BIT);
            DECLARE @codGrupo VARCHAR(10), @nomGrupo NVARCHAR(100), @bdComun VARCHAR(20);
            DECLARE curGrupos CURSOR LOCAL FAST_FORWARD FOR SELECT g.CODIGO, g.NOMBRE, 'COMU' + g.CODIGO FROM EUROWINSYS.dbo.gruposemp g WHERE EXISTS (SELECT 1 FROM sys.databases WHERE name COLLATE DATABASE_DEFAULT = ('COMU' + g.CODIGO) COLLATE DATABASE_DEFAULT);
            OPEN curGrupos; FETCH NEXT FROM curGrupos INTO @codGrupo, @nomGrupo, @bdComun;
            WHILE @@FETCH_STATUS = 0 BEGIN
                DECLARE @sqlEj NVARCHAR(MAX) = N'SELECT LTRIM(RTRIM([ANY])), LTRIM(RTRIM(CONEXION)), PREDET, NO_ACT FROM ' + QUOTENAME(@bdComun) + N'.dbo.ejercici';
                DECLARE @tEj TABLE (Ejer VARCHAR(10), Conex VARCHAR(50), Predet BIT, NoAct BIT); INSERT INTO @tEj EXEC sp_executesql @sqlEj;
                DECLARE @ejer VARCHAR(10), @conex VARCHAR(50), @predet BIT, @noAct BIT; DECLARE curEj CURSOR LOCAL FAST_FORWARD FOR SELECT Ejer, Conex, Predet, NoAct FROM @tEj;
                OPEN curEj; FETCH NEXT FROM curEj INTO @ejer, @conex, @predet, @noAct;
                WHILE @@FETCH_STATUS = 0 BEGIN
                    IF EXISTS (SELECT 1 FROM sys.databases WHERE name COLLATE DATABASE_DEFAULT = @conex COLLATE DATABASE_DEFAULT) BEGIN
                        DECLARE @sqlEmp NVARCHAR(MAX) = N'SELECT TOP 1 LTRIM(RTRIM(CODIGO)), LTRIM(RTRIM(NOMBRE)), LTRIM(RTRIM(CIF)) FROM ' + QUOTENAME(@conex) + N'.dbo.empresa';
                        DECLARE @tEmp TABLE (Cod VARCHAR(10), Nom NVARCHAR(150), Cif VARCHAR(20)); INSERT INTO @tEmp EXEC sp_executesql @sqlEmp;
                        INSERT INTO #MapeoEmpresas SELECT @codGrupo, @nomGrupo, @bdComun, @ejer, @conex, Cod, Nom, Cif, @predet, @noAct FROM @tEmp;
                    END FETCH NEXT FROM curEj INTO @ejer, @conex, @predet, @noAct;
                END CLOSE curEj; DEALLOCATE curEj; FETCH NEXT FROM curGrupos INTO @codGrupo, @nomGrupo, @bdComun;
            END CLOSE curGrupos; DEALLOCATE curGrupos;
            SELECT CodGrupo, NombreGrupo, BDComun, Ejercicio, BDEmpresa, CodEmpresa, NombreEmpresa, CIF, EsPredeterminado, Inactivo FROM #MapeoEmpresas ORDER BY CodGrupo, Ejercicio DESC;
            """;
        var empresas = new List<SageEmpresaDisponible>();
        await using var conexion = new SqlConnection(conexiones.ConexionCatalogo());
        await conexion.OpenAsync(cancellationToken);
        await using var comando = new SqlCommand(sql, conexion) { CommandTimeout = 60 };
        await using var lector = await comando.ExecuteReaderAsync(cancellationToken);
        while (await lector.ReadAsync(cancellationToken))
            empresas.Add(new SageEmpresaDisponible { CodGrupo = lector.GetString(0), NombreGrupo = lector.GetString(1), BdComun = lector.GetString(2), Ejercicio = lector.GetString(3), BdEmpresa = lector.GetString(4), CodEmpresa = lector.GetString(5), NombreEmpresa = lector.GetString(6), Cif = lector.IsDBNull(7) ? string.Empty : lector.GetString(7), EsPredeterminado = lector.GetBoolean(8), Inactivo = lector.GetBoolean(9) });
        // ejercici conserva una fila por ejercicio. Para seleccionar una empresa
        // no se deben mostrar todas las combinaciones históricas (pueden ser
        // decenas de miles), sino el catálogo operativo actual de cada BD.
        var ejercicioConsulta = (ejercicio ?? DateTime.Today.Year).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var empresasVigentes = empresas
            .Where(empresa => !empresa.Inactivo && string.Equals(empresa.Ejercicio, ejercicioConsulta, StringComparison.OrdinalIgnoreCase))
            .GroupBy(empresa => $"{empresa.BdEmpresa.Trim()}\u001f{empresa.CodEmpresa.Trim()}", StringComparer.OrdinalIgnoreCase)
            .Select(grupo => grupo
                .OrderByDescending(empresa => empresa.EsPredeterminado)
                .ThenByDescending(empresa => empresa.Ejercicio, StringComparer.OrdinalIgnoreCase)
                .First())
            .OrderBy(empresa => empresa.NombreEmpresa, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(empresa => empresa.CodEmpresa, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Ok(empresasVigentes);
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = $"No se pudo conectar a Sage ({ex.Number}): {ex.Message}" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = $"No se pudo consultar el catálogo de Sage: {ex.Message}" });
        }
    }

    [HttpPut("seleccion")]
    public async Task<ActionResult<SageEmpresaConexion>> GuardarSeleccion(SageEmpresaDisponible empresa)
    {
        if (empresa.Inactivo) return BadRequest(new { message = "No se puede seleccionar una empresa inactiva." });
        if (string.IsNullOrWhiteSpace(empresa.BdEmpresa) || string.IsNullOrWhiteSpace(empresa.BdComun))
            return BadRequest(new { message = "La empresa no contiene las bases de datos necesarias." });

        var actual = await context.SageEmpresasConexion.FirstOrDefaultAsync();
        if (actual is null)
        {
            actual = new SageEmpresaConexion();
            context.SageEmpresasConexion.Add(actual);
        }
        actual.CodGrupo = empresa.CodGrupo.Trim(); actual.NombreGrupo = empresa.NombreGrupo?.Trim();
        actual.BdComun = empresa.BdComun.Trim(); actual.Ejercicio = empresa.Ejercicio?.Trim();
        actual.BdEmpresa = empresa.BdEmpresa.Trim(); actual.CodEmpresa = empresa.CodEmpresa?.Trim();
        actual.NombreEmpresa = empresa.NombreEmpresa?.Trim(); actual.Cif = empresa.Cif?.Trim();
        actual.EsPredeterminado = empresa.EsPredeterminado; actual.Inactivo = false;
        actual.FechaActualizacionUtc = DateTime.UtcNow;
        await context.SaveChangesAsync();
        conexiones.EstablecerEmpresa(actual);
        return Ok(actual);
    }

    [HttpPost("verificar")]
    public async Task<ActionResult<CatalogosSageResultado>> Verificar(CancellationToken cancellationToken)
    {
        try { return Ok(await conexiones.ComprobarAsync(cancellationToken)); }
        catch (Exception ex) { return BadRequest(new { message = $"No se pudo comprobar la conexión Sage: {ex.Message}" }); }
    }
}
