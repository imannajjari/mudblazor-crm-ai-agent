using System.Text.Json;
using System.Text.Json.Nodes;
using MudBlazorCrmApp.Services.Agent;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// Duplicate-record guard and the snapshot form probe: the guard must stop a second add after an
/// add dialog already saved, and must never fire on labels that merely contain "add".
/// </summary>
public class AgentDuplicateRecordGuardTests
{
    private const string Outside = """{"url":"/Customer","inDialog":false,"title":"مشتریان","fields":[]}""";
    private const string InsideAdd = """{"url":"/Customer","inDialog":true,"title":"افزودن مشتری","fields":[{"value":"ali"}]}""";

    [Theory]
    [InlineData("افزودن مشتری", true)]
    [InlineData("Add Customer", true)]
    [InlineData("New", true)]
    [InlineData("Address", false)]
    [InlineData("Renew", false)]
    [InlineData("ذخیره", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAddLikeLabel_MatchesRealAddLabelsOnly(string? label, bool expected) =>
        Assert.Equal(expected, AgentSafetyState.IsAddLikeLabel(label));

    [Theory]
    [InlineData("افزودن", true)]
    [InlineData("ویرایش", false)]
    public async Task SavedDialogClosing_ArmsTheGuardOnlyForAFlowThatOpenedAnAddDialog(string openLabel, bool shouldArm)
    {
        var safety = new AgentSafetyState();
        var host = new StubUiHost { Label = openLabel, Risk = "read", NextSnapshot = InsideAdd };

        await new ClickActionHandler().ExecuteAsync(Parse("""{"id":"btn_open"}"""), Ctx(safety, host, Outside), default);
        Assert.Equal(shouldArm, safety.AddDialogOpen); // only an add-like opening click is remembered

        host.Label = "ذخیره";
        host.Risk = "save";
        host.NextSnapshot = Outside;
        await new ClickActionHandler().ExecuteAsync(Parse("""{"id":"btn_save"}"""), Ctx(safety, host, InsideAdd), default);

        Assert.Equal(shouldArm, safety.JustSavedNewRecord);
        Assert.False(safety.AddDialogOpen);
    }

    [Fact]
    public async Task ClickOutsideAnyDialog_DropsAStaleAddDialogFlag()
    {
        var safety = new AgentSafetyState();
        safety.MarkAddDialogOpen(); // e.g. the add dialog was dismissed with Esc, no closing click ever happened
        var host = new StubUiHost { Label = "بستن", Risk = "read", NextSnapshot = Outside };

        await new ClickActionHandler().ExecuteAsync(Parse("""{"id":"btn_close"}"""), Ctx(safety, host, Outside), default);

        Assert.False(safety.AddDialogOpen);
        Assert.False(safety.JustSavedNewRecord);
    }

    [Fact]
    public void RepeatAddGuard_ArmsAfterAnAddDialogClosesAndClearsOnVerification()
    {
        var safety = new AgentSafetyState();
        Assert.Null(safety.CheckRepeatAdd());

        safety.MarkAddDialogOpen();
        safety.MarkJustSavedNewRecord();
        Assert.NotNull(safety.CheckRepeatAdd());

        safety.ClearJustSavedNewRecord();
        Assert.Null(safety.CheckRepeatAdd());

        safety.MarkAddDialogOpen();
        safety.Reset();
        Assert.False(safety.AddDialogOpen);
        Assert.False(safety.JustSavedNewRecord);
    }

    [Fact]
    public void RepeatAddGuard_NeverArmsWithoutASavedAddDialog()
    {
        var safety = new AgentSafetyState();
        safety.MarkAddDialogOpen();
        Assert.Null(safety.CheckRepeatAdd());
    }

    [Theory]
    [InlineData("""{"title":"افزودن مشتری","fields":[{"value":""},{"value":"   "}]}""", false, true)]
    [InlineData("""{"title":"افزودن مشتری","fields":[{"value":"ali"}]}""", true, true)]
    [InlineData("""{"title":"ویرایش","fields":[{"value":42}]}""", true, true)]
    [InlineData("""{"title":"صفحه","fields":[]}""", false, false)]
    [InlineData("""{"title":"صفحه"}""", false, false)]
    public void SnapshotProbe_ReadsFormState(string snapshot, bool hasNonEmptyField, bool hasFields)
    {
        var form = AgentSnapshotProbe.ReadForm(snapshot)!;
        Assert.Equal(hasFields, form.HasFields);
        Assert.Equal(hasNonEmptyField, form.HasNonEmptyField);
    }

    [Fact]
    public void SnapshotProbe_KeepsTheDialogTitleForTheResetComparison() =>
        Assert.Equal("افزودن مشتری - 12", AgentSnapshotProbe.ReadForm("""{"title":"افزودن مشتری - 12","fields":[{"value":"x"}]}""")!.Title);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void SnapshotProbe_ReturnsNullWhenThePayloadIsNotASnapshot(string? snapshot) =>
        Assert.Null(AgentSnapshotProbe.ReadForm(snapshot));

    private static JsonElement Parse(string argsJson) => JsonDocument.Parse(argsJson).RootElement;

    private static UiToolContext Ctx(AgentSafetyState safety, StubUiHost host, string snapshot) =>
        new(snapshot, AgentMode.Auto, [], safety,
            (_, _, _) => Task.FromResult(PermissionDecision.AllowOnce),
            (_, _, _) => Task.FromResult("ok"),
            (_, _, _, _, _) => Task.CompletedTask, host);

    private sealed class StubUiHost : IAgentUiHost
    {
        public string Label { get; set; } = "";
        public string Risk { get; set; } = "read";
        public string NextSnapshot { get; set; } = "{}";

        public Task<string> CaptureSnapshotAsync(CancellationToken ct = default) => Task.FromResult(NextSnapshot);
        public Task<(string? Route, NavRouteDto[] Available)> ResolveRouteAsync(string input, CancellationToken ct) =>
            Task.FromResult<(string?, NavRouteDto[])>((null, []));
        public Task<string> InvokeDriverStringAsync(string fn, CancellationToken ct, params object?[] args) =>
            Task.FromResult("""{"ok":true}""");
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
        public JsonNode? TryParseNode(string json) { try { return JsonNode.Parse(json); } catch (JsonException) { return null; } }
        public Task<(bool Allowed, string? BlockReason)> AuthorizeAsync(AgentMode mode, string route, bool inDialog,
            string actionText, string risk, string targetName, string snapshotJson,
            Func<string, string, CancellationToken, Task<PermissionDecision>> askPermissionAsync, CancellationToken ct) =>
            Task.FromResult<(bool, string?)>((true, null));
    }
}
