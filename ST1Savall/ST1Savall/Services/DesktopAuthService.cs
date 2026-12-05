using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.Authorization;
using ST1Savall.Shared.Services;
using System.Net.Http.Json;
using Microsoft.Maui.Storage;

namespace ST1Savall.Services
{
    public class DesktopAuthService : IAuthService
    {
        private readonly AuthenticationStateProvider _authStateProvider;
        private readonly HttpClient _http;
        private readonly SemaphoreSlim _refreshLock = new(1, 1);

        public DesktopAuthService(AuthenticationStateProvider authStateProvider, HttpClient http)
        {
            _authStateProvider = authStateProvider;
            _http = http;
        }

        public async Task LoginAsync(string email, string token, string? refreshToken = null)
        {
            if (!string.IsNullOrWhiteSpace(refreshToken)) await SecureStorage.Default.SetAsync("auth_refresh_token", refreshToken);
            else SecureStorage.Default.Remove("auth_refresh_token");
            if (_authStateProvider is DesktopAuthenticationStateProvider desktopProvider)
            {
                desktopProvider.MarkUserAsAuthenticated(email, token);
            }
        }

        public async Task<bool> RefreshAsync()
        {
            await _refreshLock.WaitAsync();
            try
            {
                var refreshToken = await SecureStorage.Default.GetAsync("auth_refresh_token");
                var user = (await _authStateProvider.GetAuthenticationStateAsync()).User;
                var email = user.Identity?.Name;
                if (string.IsNullOrWhiteSpace(refreshToken) || string.IsNullOrWhiteSpace(email)) return false;
                using var response = await _http.PostAsJsonAsync("refresh", new { refreshToken });
                if (!response.IsSuccessStatusCode) return false;
                var tokens = await response.Content.ReadFromJsonAsync<RefreshResponse>();
                if (string.IsNullOrWhiteSpace(tokens?.AccessToken) || string.IsNullOrWhiteSpace(tokens.RefreshToken)) return false;
                await LoginAsync(email, tokens.AccessToken, tokens.RefreshToken);
                _http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tokens.AccessToken);
                return true;
            }
            catch { return false; }
            finally { _refreshLock.Release(); }
        }
        private sealed record RefreshResponse(string? AccessToken, string? RefreshToken);

        public Task LogoutAsync()
        {
            SecureStorage.Default.Remove("auth_refresh_token");
            if (_authStateProvider is DesktopAuthenticationStateProvider desktopProvider)
            {
                desktopProvider.MarkUserAsLoggedOut();
            }
            return Task.CompletedTask;
        }
    }
}
