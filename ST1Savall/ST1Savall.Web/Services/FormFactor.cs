using ST1Savall.Shared.Services;
using System;
using System.Threading.Tasks;

namespace ST1Savall.Web.Services
{
    public class FormFactor : IFormFactor
    {
        public string? GetApplicationVersion() => null;
        public string GetFormFactor()
        {
            return "Web";
        }

        public string GetPlatform()
        {
            return Environment.OSVersion.ToString();
        }

        public Task OpenUrlAsync(string url)
        {
            return Task.CompletedTask;
        }

        public Task OpenFileAsync(string path) => Task.CompletedTask;

        public Task<DeviceLocation?> GetCurrentLocationAsync()
        {
            // En web la ubicación se solicita desde el navegador mediante JS interop.
            return Task.FromResult<DeviceLocation?>(null);
        }

        public Task<CapturedPhoto?> CapturePhotoAsync() => Task.FromResult<CapturedPhoto?>(null);

        public Task<CapturedPhoto?> PickPhotoAsync() => Task.FromResult<CapturedPhoto?>(null);

        public Task<string?> PickPdfPathAsync() => Task.FromResult<string?>(null);

        public Task<string?> PickFolderPathAsync() => Task.FromResult<string?>(null);

        public Task<string?> MoveFileToDirectoryAsync(string sourcePath, string destinationDirectory) =>
            Task.FromResult<string?>(sourcePath);

        public Task<string> CopyFileToDirectoryAsync(string sourcePath, string destinationDirectory) =>
            Task.FromException<string>(new InvalidOperationException("La copia local de facturas solo está disponible en la aplicación Windows."));

        public Task DeleteFileAsync(string path) => Task.CompletedTask;

        public Task<(string Text, decimal? Confidence)> RecognizeTextAsync(byte[] imageData) =>
            Task.FromException<(string Text, decimal? Confidence)>(new InvalidOperationException("El OCR local solo está disponible en la aplicación Windows o Android."));
    }
}
