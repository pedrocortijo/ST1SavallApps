namespace ST1Savall.API.Services;

public static class AlbaranPdfArchivo
{
    public static string Nombre(string? empresa, string? serie, string? numero) =>
        $"ALBARAN_{Seguro(empresa)}_{Seguro(serie)}_{Seguro(numero)}.pdf";

    private static string Seguro(string? valor) => string.Concat((valor ?? string.Empty).Trim()
        .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
