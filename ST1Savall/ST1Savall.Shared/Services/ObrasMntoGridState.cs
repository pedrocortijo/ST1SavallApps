using DevExpress.Blazor;
using ST1Savall.Shared.Data;

namespace ST1Savall.Shared.Services;

public sealed class ObrasMntoGridState
{
    public sealed record BorradorObra(ObraComunSage50 Obra, ObrasAux Auxiliar, HorarioObra Horario, string? EstadoInicial);
    private readonly Dictionary<string, BorradorObra> borradores = new();
    public string GuardarBorrador(BorradorObra borrador)
    {
        var clave = Guid.NewGuid().ToString("N");
        borradores[clave] = borrador;
        return clave;
    }
    public BorradorObra? RecuperarBorrador(string clave) => borradores.Remove(clave, out var borrador) ? borrador : null;

    public GridPersistentLayout? Layout { get; set; }
    public bool IsMapNavigationFromObras { get; set; }

    public void Clear()
    {
        Layout = null;
        IsMapNavigationFromObras = false;
    }
}
