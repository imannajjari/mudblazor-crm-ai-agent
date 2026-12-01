using System.Text.Json;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public class AgentSnapshotPruneTests
{
    [Fact]
    public void PruneOldToolSnapshots_KeepsOnlyNewestSnapshot()
    {
        var a = AgentClientTranscriptHelper.SerializeToolResult("1", JsonSerializer.Serialize(new { ok = true, snapshot = new { big = "AAA" } }));
        var b = AgentClientTranscriptHelper.SerializeToolResult("2", JsonSerializer.Serialize(new { ok = true, snapshot = new { big = "BBB" } }));
        var c = AgentClientTranscriptHelper.SerializeToolResult("3", JsonSerializer.Serialize(new { ok = true }));
        var msgs = new List<string> { a, b, c };

        AgentClientTranscriptHelper.PruneOldToolSnapshots(msgs);

        Assert.DoesNotContain("AAA", msgs[0]);
        Assert.Contains("older snapshot omitted", msgs[0]);
        Assert.Contains("BBB", msgs[1]);
        Assert.Equal(c, msgs[2]);
    }
}
