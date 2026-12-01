using Xunit;

namespace MudBlazorCrmApp.Tests;

public sealed class AgentMarkerParityTests
{
    private static DirectoryInfo RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "MudBlazorCrmApp.Shared.Blazor")))
            dir = dir.Parent;
        return dir ?? throw new DirectoryNotFoundException("Repository root not found from " + AppContext.BaseDirectory);
    }

    private static string Read(string relativeDir, string pattern)
    {
        var root = Path.Combine(RepoRoot().FullName, relativeDir);
        return string.Concat(Directory.GetFiles(root, pattern, SearchOption.AllDirectories).Select(File.ReadAllText));
    }

    private static string ServerSources() => Read(Path.Combine("MudBlazorCrmApp", "Services", "Agent"), "*.cs");

    private static string ClientSources() =>
        Read(Path.Combine("MudBlazorCrmApp.Shared.Blazor", "Services"), "*.cs")
        + Read(Path.Combine("MudBlazorCrmApp.Shared.Blazor", "wwwroot", "js", "agent"), "*.js");

    [Theory]
    [InlineData("Delete task: yes")]
    [InlineData("[final call]")]
    [InlineData("deleteRefused")]
    [InlineData("inUseSummary")]
    [InlineData("saveDidNotComplete")]
    [InlineData("[att:")]
    [InlineData("<attachment")]
    [InlineData("Goal:")]
    public void ProtocolMarker_IsNamedByBothTheServerAndTheClient(string marker)
    {
        Assert.Contains(marker, ServerSources(), StringComparison.Ordinal);
        Assert.Contains(marker, ClientSources(), StringComparison.Ordinal);
    }
}
