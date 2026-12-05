using System.Text.RegularExpressions;

namespace ST1Savall.Shared.Data;

public static class AvisoObservaciones
{
    private const string Marcador = @"\[(?:Aviso [0-9a-f]{32}|Fin aviso|Aviso-Inicio|Aviso - Fin)\]";
    private const string MarcadoresConsecutivos = @"\[(?:Fin aviso|Aviso - Fin)\]\r?\n\[(?:Aviso [0-9a-f]{32}|Aviso-Inicio)\]";
    private const string Token = $"{MarcadoresConsecutivos}|{Marcador}|---------";
    public static string? Mostrar(string? texto) => texto is null ? null : Regex.Replace(texto, Token, "---------");

    public static string? ConservarMarcadores(string? original, string? editado)
    {
        if (editado is null) return null;
        var marcadores = Regex.Matches(original ?? string.Empty, Marcador).Select(m => m.Value).ToArray();
        var separadoresOriginales = Regex.Matches(Mostrar(original) ?? string.Empty, "---------").Count;
        if (marcadores.Length == 0 || Regex.Matches(editado, "---------").Count != separadoresOriginales) return editado;
        var originales = Regex.Matches(original ?? string.Empty, Token).Select(m => m.Value).ToArray();
        var indice = 0;
        return Regex.Replace(editado, "---------", _ => originales[indice++]);
    }
}
