using System.Reflection;

namespace ST1Savall.Services;

internal static class ApplicationDisplayVersion
{
    public static string Current => typeof(ApplicationDisplayVersion).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .First(attribute => attribute.Key == "ApplicationDisplayVersion").Value!;
}
