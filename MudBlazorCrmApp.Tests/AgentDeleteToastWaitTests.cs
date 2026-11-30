using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.JSInterop;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// Post-destructive-click toast waiting (review M2-new / N3): the wait must key on a toast that the
/// click ITSELF produced, must survive a dead driver quickly, and must parse the probe as JSON.
/// </summary>
public class AgentDeleteToastWaitTests
{
    private const string Grid = """{"url":"/Customer","inDialog":false,"title":"مشتریان","fields":[]}""";
    private const string Blocker = "این رکورد 10 رکورد مرتبط دارد و قابل حذف نیست.";

    private static string SnapshotWithToasts(params string[] toasts) =>
        """{"url":"/Customer","inDialog":false,"title":"مشتریان","fields":[],"toasts":"""
        + JsonSerializer.Serialize(toasts) + "}";

    [Fact]
    public async Task StaleToastFromAnEarlierStep_DoesNotEndTheWaitEarly()
    {
        // MudBlazor snackbars linger for seconds. If "any visible toast" ended the wait, the first
        // poll (0 ms) would return, the snapshot would be taken before this delete's own toast
        // rendered, and the blocker would never be remembered - exactly the M2 behaviour N3 was for.
        var safety = new AgentSafetyState();
        safety.MarkRead();
        var host = new ScriptedHost
        {
            Label = "حذف",
            Risk = "destructive",
            ToastScript =
            [
                JsonSerializer.Serialize(new[] { "رکورد قبلی حذف شد" }),   // baseline (older toast)
                JsonSerializer.Serialize(new[] { "رکورد قبلی حذف شد" }),   // still nothing new
                JsonSerializer.Serialize(new[] { "حذف شد", Blocker }),     // this click's toast
            ],
            NextSnapshot = SnapshotWithToasts("حذف شد", Blocker),
        };

        await new ClickActionHandler().ExecuteAsync(
            Parse("""{"id":"btn_del","targetName":"Cybernetics Corp"}"""), Ctx(safety, host), default);

        Assert.True(host.ToastProbes >= 3,
            $"wait ended after {host.ToastProbes} probe(s): a toast from an earlier step was counted as this click's toast");
        Assert.NotNull(safety.DeleteBlockerFor("Cybernetics Corp"));
        Assert.Null(safety.DeleteBlockerFor("Globex Corp"));
    }

    [Fact]
    public async Task StaleBlockerToast_IsNotRememberedAgainstALaterSuccessfulDelete()
    {
        // Delete A was blocked and its toast still lingers. Delete B then succeeds: the snapshot still
        // shows A's blocker, which must not be stored under B's name (it would refuse a re-created B).
        var safety = new AgentSafetyState();
        safety.MarkRead();
        var host = new ScriptedHost
        {
            Label = "حذف",
            Risk = "destructive",
            ToastScript =
            [
                JsonSerializer.Serialize(new[] { Blocker }),              // baseline: A's lingering toast
                JsonSerializer.Serialize(new[] { Blocker, "حذف شد" }),    // B's own success toast
            ],
            NextSnapshot = SnapshotWithToasts(Blocker, "حذف شد"),
        };

        await new ClickActionHandler().ExecuteAsync(
            Parse("""{"id":"btn_del","targetName":"Globex Corp"}"""), Ctx(safety, host), default);

        Assert.Null(safety.DeleteBlockerFor("Globex Corp"));
    }

    [Theory]
    [InlineData("save", true)]
    [InlineData("outbound", false)]
    public async Task EmptyRequiredField_BlocksASaveButNotAnUnrelatedOutboundClick(string risk, bool expectedBlocked)
    {
        const string snapshot = """{"url":"/Report","inDialog":false,"title":"Report","fields":[{"id":"f1","label":"From","required":true,"value":""}]}""";
        var safety = new AgentSafetyState();
        var host = new ScriptedHost { Label = "Download", Risk = risk, NextSnapshot = snapshot };
        var ctx = new UiToolContext(snapshot, AgentMode.Auto, [], safety,
            (_, _, _) => Task.FromResult(PermissionDecision.AllowOnce),
            (_, _, _) => Task.FromResult("ok"),
            (_, _, _, _, _) => Task.CompletedTask, host);

        var result = await new ClickActionHandler().ExecuteAsync(Parse("""{"id":"btn_x"}"""), ctx, default);

        Assert.Equal(expectedBlocked, result.ResultJson.Contains("Required field", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeadDriverProbe_StopsWaitingAndIsLoggedNotSwallowed()
    {
        var safety = new AgentSafetyState();
        safety.MarkRead();
        var host = new ScriptedHost { Label = "حذف", Risk = "destructive", ThrowOnToastProbe = true, NextSnapshot = Grid };

        var sw = Stopwatch.StartNew();
        await new ClickActionHandler().ExecuteAsync(
            Parse("""{"id":"btn_del","targetName":"Cybernetics Corp"}"""), Ctx(safety, host), default);
        sw.Stop();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1),
            "the driver is gone: the whole polling budget must not be burned (and the click itself must not fail)");
        Assert.Contains(host.DebugLogs, m => m.Contains("getToastTexts", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MalformedProbePayload_IsToleratedAndReported()
    {
        // Regression guard for M1-new: the driver must hand back a JSON string. If it ever breaks
        // again, the handler must degrade (no exception, no hang) and say so.
        var safety = new AgentSafetyState();
        safety.MarkRead();
        var host = new ScriptedHost
        {
            Label = "حذف",
            Risk = "destructive",
            ToastScript = ["[\"bad json", JsonSerializer.Serialize(new[] { Blocker })],
            NextSnapshot = SnapshotWithToasts(Blocker),
        };

        await new ClickActionHandler().ExecuteAsync(
            Parse("""{"id":"btn_del","targetName":"Cybernetics Corp"}"""), Ctx(safety, host), default);

        Assert.Contains(host.DebugLogs, m => m.Contains("non-JSON", StringComparison.Ordinal));
        Assert.NotNull(safety.DeleteBlockerFor("Cybernetics Corp"));
    }

    private static JsonElement Parse(string argsJson) => JsonDocument.Parse(argsJson).RootElement;

    private static UiToolContext Ctx(AgentSafetyState safety, ScriptedHost host) =>
        new(Grid, AgentMode.Auto, [], safety,
            (_, _, _) => Task.FromResult(PermissionDecision.AllowOnce),
            (_, _, _) => Task.FromResult("ok"),
            (_, _, _, _, _) => Task.CompletedTask, host);

    private sealed class ScriptedHost : IAgentUiHost
    {
        public string Label { get; set; } = "";
        public string Risk { get; set; } = "read";
        public string NextSnapshot { get; set; } = Grid;
        public List<string> ToastScript { get; set; } = ["[]"];
        public bool ThrowOnToastProbe { get; set; }
        public int ToastProbes { get; private set; }
        public List<string> DebugLogs { get; } = [];

        public Task<string> CaptureSnapshotAsync(CancellationToken ct = default) => Task.FromResult(NextSnapshot);
        public Task<(string? Route, NavRouteDto[] Available)> ResolveRouteAsync(string input, CancellationToken ct) =>
            Task.FromResult<(string?, NavRouteDto[])>((null, []));

        public Task<string> InvokeDriverStringAsync(string fn, CancellationToken ct, params object?[] args)
        {
            if (fn == "getToastTexts")
            {
                var index = Math.Min(ToastProbes, ToastScript.Count - 1);
                ToastProbes++;
                if (ThrowOnToastProbe)
                    throw new JSException("crmAgentDriver.getToastTexts is not available");
                return Task.FromResult(ToastScript[index]);
            }
            return Task.FromResult("""{"ok":true}""");
        }

        public Task InvokeDriverVoidAsync(string fn, CancellationToken ct, params object?[] args) => Task.CompletedTask;
        public void NavigateTo(string route) { }
        public Task<LookResponseDto?> PostLookAsync(string text, string question, CancellationToken ct) =>
            Task.FromResult<LookResponseDto?>(null);
        public Task<AttachmentDownloadDto?> GetAttachmentAsync(string id, CancellationToken ct) =>
            Task.FromResult<AttachmentDownloadDto?>(null);
        public (string Url, bool InDialog) ReadUrlAndDialog(string snapshotJson)
        {
            using var doc = JsonDocument.Parse(snapshotJson);
            var root = doc.RootElement;
            return (root.TryGetProperty("url", out var u) ? u.GetString() ?? string.Empty : string.Empty,
                root.TryGetProperty("inDialog", out var d) && d.ValueKind == JsonValueKind.True);
        }
        public (string Text, string Risk) LookupAction(string snapshotJson, string id) => (Label, Risk);
        public string LookupFieldLabel(string snapshotJson, string id) => id;
        public bool EvaluateSaveIncomplete(string clickResultJson, string snapshotJson, bool wasInDialog, string risk,
            string? previousTitle, bool previousHadNonEmptyField) => false;
        public string Translate(string key) => key;
        public string LookupTerm(string term) => term;
        public void LogUiDebug(string message, Exception? exception = null) => DebugLogs.Add(message);
        public JsonNode? TryParseNode(string json) { try { return JsonNode.Parse(json); } catch (JsonException) { return null; } }
        public Task<(bool Allowed, string? BlockReason)> AuthorizeAsync(AgentMode mode, string route, bool inDialog,
            string actionText, string risk, string targetName, string snapshotJson,
            Func<string, string, CancellationToken, Task<PermissionDecision>> askPermissionAsync, CancellationToken ct) =>
            Task.FromResult<(bool, string?)>((true, null));
    }
}
