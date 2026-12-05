using ST1Savall.Shared.Services;

namespace ST1Savall.Web.Services;

/// <summary>
/// Configuración del extremo de la API para la aplicación web.
/// La dirección inicial se obtiene de Api:BaseUrl en appsettings.
/// </summary>
public sealed class WebApiEndpointConfiguration : IApiEndpointConfiguration
{
    private string? baseUrl;

    public WebApiEndpointConfiguration(IConfiguration configuration)
    {
        baseUrl = Normalize(configuration["Api:BaseUrl"]);
    }

    public string? BaseUrl => baseUrl;

    public bool IsConfigured => Uri.TryCreate(baseUrl, UriKind.Absolute, out _);

    public void SetBaseUrl(string baseUrl)
    {
        this.baseUrl = Normalize(baseUrl)
            ?? throw new ArgumentException("Indique una URL HTTP o HTTPS válida.", nameof(baseUrl));
    }

    private static string? Normalize(string? value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }

        return new Uri(uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath.TrimEnd('/') + "/").AbsoluteUri;
    }
}
