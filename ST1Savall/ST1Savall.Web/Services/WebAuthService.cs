using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using ST1Savall.Shared.Services;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace ST1Savall.Web.Services
{
    public class WebAuthService : IAuthService
    {
        private readonly AuthenticationStateProvider _authStateProvider;
        private readonly NavigationManager _navigationManager;
        private readonly HttpClient _http;
        private readonly ProtectedLocalStorage _storage;
        private readonly SemaphoreSlim _refreshLock = new(1, 1);

        public WebAuthService(AuthenticationStateProvider authStateProvider, NavigationManager navigationManager, HttpClient http, ProtectedLocalStorage storage)
        {
            _authStateProvider = authStateProvider;
            _navigationManager = navigationManager;
            _http = http;
            _storage = storage;
        }

        public async Task LoginAsync(string email, string token, string? refreshToken = null)
        {
            if (!string.IsNullOrWhiteSpace(refreshToken)) await _storage.SetAsync("auth_refresh_token", refreshToken);
            else await _storage.DeleteAsync("auth_refresh_token");
            if (_authStateProvider is WebAuthenticationStateProvider webProvider)
            {
                await webProvider.MarkUserAsAuthenticated(email, token);
            }
        }

        public async Task<bool> RefreshAsync()
        {
            await _refreshLock.WaitAsync();
            try
            {
                var saved = await _storage.GetAsync<string>("auth_refresh_token");
                var user = (await _authStateProvider.GetAuthenticationStateAsync()).User;
                var email = user.Identity?.Name;
                if (!saved.Success || string.IsNullOrWhiteSpace(saved.Value) || string.IsNullOrWhiteSpace(email)) return false;
                using var response = await _http.PostAsJsonAsync("refresh", new { refreshToken = saved.Value });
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

        public async Task LogoutAsync()
        {
            try { await _storage.DeleteAsync("auth_refresh_token"); } catch { }
            if (_authStateProvider is WebAuthenticationStateProvider webProvider)
            {
                await webProvider.MarkUserAsLoggedOut();
            }
            _navigationManager.NavigateTo("login");
        }
    }
}
