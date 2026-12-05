using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.DataProtection;
using ST1Savall.Shared.Data;

namespace ST1Savall.API.Services;

public sealed class SageConnectionProvider
{
    private readonly string _gestionBase;
    private readonly string _comunBase;
    private readonly string _catalogo;
    private SageEmpresaConexion? _empresa;
    private SageSqlInstanciaConfiguracion? _instancia;
    private readonly object _sync = new();
    private readonly IDataProtector _protector;

    public SageConnectionProvider(IConfiguration configuration, IDataProtectionProvider dataProtectionProvider)
    {
        _protector = dataProtectionProvider.CreateProtector("ST1Savall.SageSql.Password.v1");
        _gestionBase = configuration.GetConnectionString("SageGestionConnection") ?? throw new InvalidOperationException("Falta SageGestionConnection.");
        _comunBase = configuration.GetConnectionString("SageComunConnection") ?? _gestionBase;
        _catalogo = configuration.GetConnectionString("SageCatalogConnection") ?? _gestionBase;
    }

    public void EstablecerEmpresa(SageEmpresaConexion? empresa)
    {
        lock (_sync) _empresa = empresa;
    }

    public SageEmpresaConexion? ObtenerEmpresa()
    {
        lock (_sync) return _empresa;
    }

    public void EstablecerInstancia(SageSqlInstanciaConfiguracion? instancia)
    {
        lock (_sync) _instancia = instancia;
    }

    public string ConexionGestion() => Construir(AplicarInstancia(_gestionBase), ObtenerEmpresa()?.BdEmpresa);
    public string ConexionComun() => Construir(AplicarInstancia(_comunBase), ObtenerEmpresa()?.BdComun);
    public string ConexionCatalogo() => AplicarInstancia(_catalogo);

    public SageSqlInstanciaConfiguracion ObtenerInstancia()
    {
        lock (_sync)
        {
            if (_instancia is not null)
                return new SageSqlInstanciaConfiguracion
                {
                    Id = _instancia.Id,
                    Servidor = _instancia.Servidor,
                    Instancia = _instancia.Instancia,
                    Puerto = _instancia.Puerto,
                    Autenticacion = _instancia.Autenticacion,
                    Usuario = _instancia.Usuario,
                    ContrasenaProtegida = _instancia.ContrasenaProtegida,
                    Contrasena = DescifrarContrasena(_instancia.ContrasenaProtegida)
                };
        }

        var builder = new SqlConnectionStringBuilder(_gestionBase);
        var origen = builder.DataSource;
        var separador = origen.LastIndexOf('\\');
        return new SageSqlInstanciaConfiguracion
        {
            Servidor = separador >= 0 ? origen[..separador] : origen,
            Instancia = separador >= 0 ? origen[(separador + 1)..] : null,
            Autenticacion = builder.IntegratedSecurity ? "Windows" : "SQL Server",
            Usuario = builder.UserID,
            Contrasena = builder.Password
        };
    }

    public async Task<CatalogosSageResultado> ComprobarAsync(CancellationToken ct = default)
    {
        await ComprobarAsync(_catalogo, ct);
        var seleccion = ObtenerEmpresa();
        if (seleccion is null) return new(true, false, false, "Instancia SQL accesible. Seleccione una empresa.");
        await ComprobarAsync(ConexionGestion(), ct);
        await ComprobarAsync(ConexionComun(), ct);
        return new(true, true, true, "Instancia y bases de datos de la empresa accesibles.");
    }

    private static async Task ComprobarAsync(string cadena, CancellationToken ct)
    {
        await using var conexion = new SqlConnection(cadena);
        await conexion.OpenAsync(ct);
        await using var comando = new SqlCommand("SELECT 1", conexion);
        await comando.ExecuteScalarAsync(ct);
    }

    private static string Construir(string cadenaBase, string? baseDatos) => string.IsNullOrWhiteSpace(baseDatos)
        ? cadenaBase
        : new SqlConnectionStringBuilder(cadenaBase) { InitialCatalog = baseDatos }.ConnectionString;

    private string AplicarInstancia(string cadenaBase)
    {
        SageSqlInstanciaConfiguracion? instancia;
        lock (_sync) instancia = _instancia;
        if (instancia is null || string.IsNullOrWhiteSpace(instancia.Servidor)) return cadenaBase;

        var origen = instancia.Servidor.Trim();
        // Acepta tanto los campos separados como un servidor escrito en formato
        // SERVIDOR\INSTANCIA, sin concatenar la instancia dos veces.
        if (!string.IsNullOrWhiteSpace(instancia.Instancia) && !origen.Contains('\\'))
            origen += $"\\{instancia.Instancia.Trim()}";
        else if (instancia.Puerto is > 0)
            origen += $",{instancia.Puerto}";

        var builder = new SqlConnectionStringBuilder(cadenaBase) { DataSource = origen };
        if (!string.IsNullOrWhiteSpace(instancia.Usuario))
        {
            builder.IntegratedSecurity = false;
            builder.UserID = instancia.Usuario.Trim();
            builder.Password = DescifrarContrasena(instancia.ContrasenaProtegida) ?? string.Empty;
        }
        return builder.ConnectionString;
    }

    public string? ProtegerContrasena(string? contrasena) => string.IsNullOrEmpty(contrasena) ? null : _protector.Protect(contrasena);

    private string? DescifrarContrasena(string? contrasenaProtegida)
    {
        if (string.IsNullOrWhiteSpace(contrasenaProtegida)) return null;
        try { return _protector.Unprotect(contrasenaProtegida); }
        catch { return null; }
    }
}

public sealed record CatalogosSageResultado(bool Instancia, bool Gestion, bool Comun, string Mensaje);
