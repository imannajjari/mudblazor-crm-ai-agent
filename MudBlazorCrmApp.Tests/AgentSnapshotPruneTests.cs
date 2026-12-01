using System.Text.Json;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public class AgentSnapshotPruneTests
{
    private static string Tool(string id, object body) =>
        AgentClientTranscriptHelper.SerializeToolResult(id, JsonSerializer.Serialize(body));

    [Fact]
    public void PruneOldToolSnapshots_KeepsOnlyNewestSnapshot()
    {
        var a = Tool("1", new { ok = true, snapshot = new { big = "AAA" } });
        var b = Tool("2", new { ok = true, snapshot = new { big = "BBB" } });
        var c = Tool("3", new { ok = true });
        var msgs = new List<string> { a, b, c };

        AgentClientTranscriptHelper.PruneOldToolSnapshots(msgs);

        Assert.DoesNotContain("AAA", msgs[0]);
        Assert.Contains("older snapshot omitted", msgs[0]);
        Assert.Contains("BBB", msgs[1]);
        Assert.Equal(c, msgs[2]);
    }

    [Fact]
    public void PruneOldToolSnapshots_WordInToastIsNotASnapshot()
    {
        var a = Tool("1", new { ok = true, snapshot = new { big = "AAA" } });
        var toast = Tool("2", new { ok = true, toasts = new[] { "snapshot saved" } });
        var msgs = new List<string> { a, toast };

        AgentClientTranscriptHelper.PruneOldToolSnapshots(msgs);

        Assert.Contains("AAA", msgs[0]);
        Assert.Equal(toast, msgs[1]);
    }

    [Fact]
    public void PruneOldToolSnapshots_KeepsPersianReadableAndIsIdempotent()
    {
        var a = Tool("1", new { ok = true, toasts = new[] { "ذخیره شد" }, snapshot = new { big = "AAA" } });
        var b = Tool("2", new { ok = true, snapshot = new { big = "BBB" } });
        var msgs = new List<string> { a, b };

        AgentClientTranscriptHelper.PruneOldToolSnapshots(msgs);
        var first = msgs[0];
        AgentClientTranscriptHelper.PruneOldToolSnapshots(msgs);

        Assert.Contains("ذخیره شد", first);
        Assert.DoesNotContain("\\u", first);
        Assert.Equal(first, msgs[0]);
    }

    [Fact]
    public void PruneOldToolSnapshots_LeavesOpenComboOptionsAlone()
    {
        var combo = Tool("1", new { ok = true, id = "x", lookupOptions = new[] { "دسته 8" } });
        var snap = Tool("2", new { ok = true, snapshot = new { big = "BBB" } });
        var msgs = new List<string> { combo, snap };

        AgentClientTranscriptHelper.PruneOldToolSnapshots(msgs);

        Assert.Equal(combo, msgs[0]);
    }

    [Fact]
    public void SavedThisTask_OnlySetByRecordSaved_AndClearedOnReset()
    {
        var safety = new AgentSafetyState();
        safety.MarkSaved();
        Assert.False(safety.SavedThisTask);
        safety.MarkRecordSaved();
        Assert.True(safety.SavedThisTask);
        safety.Reset();
        Assert.False(safety.SavedThisTask);
    }
}
