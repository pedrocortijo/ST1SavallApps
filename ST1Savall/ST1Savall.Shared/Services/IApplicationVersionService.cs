namespace ST1Savall.Shared.Services;

public interface IApplicationVersionService
{
    ApplicationVersionStatus Status { get; }
    Task RefreshAsync(CancellationToken cancellationToken = default);
    Task OpenUpdateAsync();
}

public sealed class ApplicationVersionStatus
{
    public bool IsChecking { get; init; } = true;
    public bool IsUpdateRequired { get; init; }
    public string CurrentVersion { get; init; } = string.Empty;
    public string? MinimumVersion { get; init; }
    public string? LatestVersion { get; init; }
    public string? DownloadUrl { get; init; }
    public string? Error { get; init; }
}
