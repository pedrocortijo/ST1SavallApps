namespace ST1Savall.Shared.Data;

public sealed class ResultadoBusquedaDireccion
{
    public string Estado { get; set; } = "error";
    public double Latitud { get; set; }
    public double Longitud { get; set; }
    public List<SugerenciaDireccion> Sugerencias { get; set; } = [];
    public SugerenciaDireccion? Seleccion { get; set; }
    public bool ActualizarDireccion { get; set; }
    public bool Encontrada => Estado == "encontrada";
    public string Mensaje(string direccion) => Estado == "error"
        ? $"No se pudo consultar el servicio de búsqueda para «{direccion}». No se han asignado coordenadas."
        : $"No se encontró la dirección «{direccion}». No se han asignado coordenadas.";
}

public sealed class SugerenciaDireccion
{
    public string Descripcion { get; set; } = "";
    public string? Direccion { get; set; }
    public string? Poblacion { get; set; }
    public string? CodigoPostal { get; set; }
    public double Latitud { get; set; }
    public double Longitud { get; set; }
}
