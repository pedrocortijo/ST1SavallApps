using System.Net.Http.Json;
using ST1Savall.Shared.Services;

namespace ST1Savall.Services;

public sealed class ApplicationVersionService(HttpClient http, IApiEndpointConfiguration endpoint) : IApplicationVersionService
{
    public ApplicationVersionStatus Status { get; private set; } = new();

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var current = ApplicationDisplayVersion.Current;
        Status = new() { IsChecking = true, CurrentVersion = current };
        try
        {
            var platform = DeviceInfo.Current.Platform == DevicePlatform.Android ? "android" : "windows";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var policy = await http.GetFromJsonAsync<VersionPolicy>($"api/actualizaciones/{platform}", timeout.Token)
                ?? throw new InvalidOperationException("Respuesta de versiones vacía.");
            if (!policy.Enabled) { Status = new() { IsChecking = false, CurrentVersion = current }; return; }
            static Version Normalizar(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
            if (!Version.TryParse(current, out var installed) || !Version.TryParse(policy.MinimumVersion, out var minimum) ||
                !Version.TryParse(policy.LatestVersion, out var latest) || Normalizar(minimum) > Normalizar(latest))
                throw new InvalidOperationException("La política de versiones no es válida.");
            // Treat omitted revision/build components as zero (1.0 equals 1.0.0).
            var downloadUrl = new Uri(new Uri(endpoint.BaseUrl!), $"api/actualizaciones/{platform}/descarga").AbsoluteUri;
            Status = new() { IsChecking = false, CurrentVersion = current, MinimumVersion = policy.MinimumVersion,
                LatestVersion = policy.LatestVersion, IsUpdateRequired = Normalizar(installed) < Normalizar(minimum), DownloadUrl = downloadUrl };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or UriFormatException)
        {
            Status = new() { IsChecking = false, CurrentVersion = current, Error = "No se ha podido comprobar la versión. Compruebe la conexión con la API o la VPN." };
        }
    }

    public async Task OpenUpdateAsync()
    {
        if (Status.DownloadUrl is not { } url) throw new InvalidOperationException("No hay una descarga disponible.");
        if (!await Launcher.Default.OpenAsync(new Uri(url)))
            throw new InvalidOperationException("No se ha podido abrir el navegador para descargar la actualización.");
#if WINDOWS
        // La descarga continúa en el navegador. Cerrar después de abrirlo libera la aplicación para el instalador.
        MainThread.BeginInvokeOnMainThread(() => Application.Current?.Quit());
#endif
    }

    private sealed class VersionPolicy
    {
        public bool Enabled { get; set; }
        public string? MinimumVersion { get; set; }
        public string? LatestVersion { get; set; }
    }
}
