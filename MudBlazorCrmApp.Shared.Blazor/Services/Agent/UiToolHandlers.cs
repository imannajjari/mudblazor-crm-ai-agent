using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.JSInterop;

namespace MudBlazorCrmApp.Shared.Blazor.Services.Agent;

public sealed record UiToolResult(string ResultJson, bool IsFinish, string? Summary, string UpdatedSnapshot);

public sealed record NavRouteDto(string Href, string Text);

public sealed record LookResponseDto(string? Text, LookUsageDto? Usage, string? Error);

public sealed record LookUsageDto(int InputTokens, int OutputTokens, int CachedInputTokens, int Calls, decimal? Cost);

public sealed record AttachmentDownloadDto(string? Id, string? FileName, string? ContentType, string? Content);

public interface IAgentUiHost
{
    Task<string> CaptureSnapshotAsync(CancellationToken ct = default);
    /// <summary>Snapshot that also lists the navigable pages; only the first snapshot of a task and scan_screen use it.</summary>
    Task<string> CaptureSnapshotWithRoutesAsync(int maxRows, CancellationToken ct = default) => CaptureSnapshotAsync(ct);
    Task<(string? Route, NavRouteDto[] Available)> ResolveRouteAsync(string input, CancellationToken ct);
    Task<string> InvokeDriverStringAsync(string fn, CancellationToken ct, params object?[] args);
    Task InvokeDriverVoidAsync(string fn, CancellationToken ct, params object?[] args);
    void NavigateTo(string route);
    Task<LookResponseDto?> PostLookAsync(string text, string question, CancellationToken ct);
    Task<LookResponseDto?> PostLookAsync(string text, string question, string? imageBase64, string? mediaType, CancellationToken ct) =>
        PostLookAsync(text, question, ct);
    Task<AttachmentDownloadDto?> GetAttachmentAsync(string id, CancellationToken ct);
    (string Url, bool InDialog) ReadUrlAndDialog(string snapshotJson);
    (string Text, string Risk) LookupAction(string snapshotJson, string id);
    string LookupFieldLabel(string snapshotJson, string id);
    bool EvaluateSaveIncomplete(string clickResultJson, string snapshotJson, bool wasInDialog, string risk,
        string? previousTitle, bool previousHadNonEmptyField);
    string Translate(string key);
    string LookupTerm(string term);
    /// <summary>Debug channel for the driver-side plumbing; the real host logs it (review L-new-2).</summary>
    void LogUiDebug(string message, Exception? exception = null) { }
    JsonNode? TryParseNode(string json);
    bool IsVisionEnabled => true;
    Task ClearPanelStateAsync(CancellationToken ct = default) => Task.CompletedTask;
    Task<(bool Allowed, string? BlockReason)> AuthorizeAsync(
        AgentMode mode, string route, bool inDialog, string actionText, string risk, string targetName,
        string snapshotJson, Func<string, string, CancellationToken, Task<PermissionDecision>> askPermissionAsync, CancellationToken ct);
}

public sealed record UiToolContext(
    string CurrentSnapshotJson,
    AgentMode Mode,
    List<string> Ledger,
    AgentSafetyState Safety,
    Func<string, string, CancellationToken, Task<PermissionDecision>> AskPermissionAsync,
    Func<string, string[]?, CancellationToken, Task<string>> AskUserAsync,
    Func<int, int, int, int, decimal?, Task> OnLookUsageAsync,
    IAgentUiHost Host);

public interface IUiToolHandler
{
    string ToolName { get; }
    Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct);
}

internal static class UiToolArgs
{
    public static bool IsOk(string resultJson, IAgentUiHost host) =>
        host.TryParseNode(resultJson) is JsonObject obj &&
        obj["ok"] is JsonValue v &&
        v.TryGetValue<bool>(out var ok) &&
        ok;

    public static string GetString(JsonElement args, string prop)
    {
        if (!args.TryGetProperty(prop, out var el)) return string.Empty;
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString() ?? string.Empty,
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => el.ToString(),
            _ => string.Empty
        };
    }
}

public sealed class ScanScreenHandler : IUiToolHandler
{
    public string ToolName => "scan_screen";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var rows = args.TryGetProperty("rows", out var rEl) && rEl.TryGetInt32(out var r) ? Math.Clamp(r, 1, 50) : 15;
        await ctx.Host.InvokeDriverVoidAsync("waitForSettle", ct, 800);
        var snap = await ctx.Host.CaptureSnapshotWithRoutesAsync(rows, ct);
        ctx.Safety.MarkRead();
        ctx.Safety.ClearJustSavedNewRecord();
        return new(JsonSerializer.Serialize(new { ok = true, snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class GoToPageHandler : IUiToolHandler
{
    public string ToolName => "go_to_page";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var unsavedErr = ctx.Safety.CheckFinishOrNavAllowed();
        if (unsavedErr != null)
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = unsavedErr }), false, null, ctx.CurrentSnapshotJson);

        var target = UiToolArgs.GetString(args, "name");
        var (route, available) = await ctx.Host.ResolveRouteAsync(target, ct);
        if (route == null)
            return new(JsonSerializer.Serialize(new { ok = false, error = $"Unknown or blocked page '{target}'.", availableRoutes = available }), false, null, ctx.CurrentSnapshotJson);

        ctx.Host.NavigateTo(route);
        ctx.Safety.SelectedRecordHint = null;
        ctx.Safety.ClearJustSavedNewRecord();
        ctx.Safety.ClearAddDialogOpen();
        await ctx.Host.InvokeDriverVoidAsync("waitForSettle", ct, 1500);
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { ok = true, navigatedTo = route, snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class SelectTabHandler : IUiToolHandler
{
    public string ToolName => "select_tab";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var res = await ctx.Host.InvokeDriverStringAsync("selectTab", ct, UiToolArgs.GetString(args, "id"));
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class SetFieldHandler : IUiToolHandler
{
    public string ToolName => "set_field";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var id = UiToolArgs.GetString(args, "id");
        var val = UiToolArgs.GetString(args, "value");
        var delegatedBy = UiToolArgs.GetString(args, "delegatedBy");
        var wrongRecordErr = ctx.Safety.CheckWrongRecord(ctx.CurrentSnapshotJson, null);
        if (wrongRecordErr != null)
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = wrongRecordErr }), false, null, ctx.CurrentSnapshotJson);

        if (AgentSafetyState.IsFileLikeFieldValue(val))
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = "File paths or raw binary values are not allowed in text fields. Use upload_file_to_screen." }), false, null, ctx.CurrentSnapshotJson);

        if (!AgentSafetyState.IsProvidedValue(val) && !ctx.Safety.IsUserQuote(delegatedBy))
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = $"Placeholder or empty value '{val}' is not allowed. delegatedBy must quote the user's own words from the task goal or their ask_user answers (the bare word 'user' is not evidence)." }), false, null, ctx.CurrentSnapshotJson);

        if (AgentSafetyState.IsSyntheticEmail(val) && !ctx.Safety.IsUserQuote(val))
        {
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = $"Synthetic email domain '{val}' is not allowed. Ask the user for the real value or leave the field blank." }), false, null, ctx.CurrentSnapshotJson);
        }

        // Date fields must use ISO 8601 (YYYY-MM-DD). Reject ambiguous local formats so the model
        // does not store "2025/04/01", "6/3/2025", "04-01-2025" etc. in a date column.
        if (IsLikelyDate(val) && !IsIsoDate(val))
        {
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = $"Date value '{val}' is not in ISO 8601 format (YYYY-MM-DD). Use '2025-04-01' or ask the user for the exact date." }), false, null, ctx.CurrentSnapshotJson);
        }

        var isSensitive = AgentSafetyState.IsSensitiveField(ctx.CurrentSnapshotJson, id);
        var res = await ctx.Host.InvokeDriverStringAsync("setField", ct, id, val);
        var parsedRes = ctx.Host.TryParseNode(res);
        var readBack = parsedRes?["fieldValue"] is JsonValue fv && fv.TryGetValue<string>(out var fvs) ? fvs : null;
        var ok = UiToolArgs.IsOk(res, ctx.Host);
        var mismatch = ok && !isSensitive && readBack != null && !ValuesMatch(val, readBack);

        if (ok)
        {
            ctx.Safety.MarkDirty();
            var fieldLabel = ctx.Host.LookupFieldLabel(ctx.CurrentSnapshotJson, id);
            var loggedVal = isSensitive ? "(hidden)" : val;
            ctx.Ledger.Add($"مقداردهی فیلد|{fieldLabel}: «{loggedVal}»");
        }
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = parsedRes, readBackMismatch = mismatch, snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }

    private static bool ValuesMatch(string input, string readBack)
    {
        var a = input.Trim();
        var b = readBack.Trim();
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        if (b is "true" or "false")
        {
            var expectedBool = a.ToLowerInvariant() switch
            {
                "true" or "1" or "yes" or "on" or "بله" => "true",
                "false" or "0" or "no" or "off" or "خیر" => "false",
                _ => null
            };
            return expectedBool == b;
        }
        return false;
    }

    /// <summary>True when the value looks like a date in any common (non-ISO) local format.</summary>
    private static bool IsLikelyDate(string val)
    {
        var v = val.Trim();
        if (string.IsNullOrEmpty(v)) return false;
        if (DateTime.TryParseExact(v, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out _)) return false;
        if (DateTime.TryParseExact(v, "yyyy/MM/dd", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "dd/MM/yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "MM/dd/yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "yyyy-M-d", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "M/d/yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "d/M/yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        // Dash-separated local formats (e.g. "04-01-2025", "12-31-2025") are also ambiguous.
        if (DateTime.TryParseExact(v, "MM-dd-yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "dd-MM-yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "M-d-yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "d-M-yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        // Month-name formats (e.g. "Apr 1 2025", "1 Apr 2025").
        if (DateTime.TryParseExact(v, "MMM d yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "MMM dd yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "dd MMM yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        if (DateTime.TryParseExact(v, "d MMM yyyy", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        // Compact numeric (e.g. "20250401").
        if (DateTime.TryParseExact(v, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out _)) return true;
        return false;
    }

    /// <summary>True when the value is a strict ISO 8601 date (YYYY-MM-DD).</summary>
    private static bool IsIsoDate(string val) =>
        DateTime.TryParseExact(val.Trim(), "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out _);
}

public sealed class OpenComboHandler : IUiToolHandler
{
    public string ToolName => "open_combo";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var res = await ctx.Host.InvokeDriverStringAsync("openCombo", ct, UiToolArgs.GetString(args, "id"));
        return new(res, false, null, ctx.CurrentSnapshotJson);
    }
}

public sealed class PickOptionHandler : IUiToolHandler
{
    public string ToolName => "pick_option";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var opt = UiToolArgs.GetString(args, "option");
        var multi = args.TryGetProperty("multiSelect", out var mEl) && mEl.ValueKind == JsonValueKind.True;
        var optList = args.TryGetProperty("options", out var oEl) && oEl.ValueKind == JsonValueKind.Array
            ? oEl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToArray()
            : null;
        if (optList is { Length: > 0 })
        {
            if (optList.Any(item => !AgentSafetyState.IsProvidedValue(item)))
                return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = "Placeholder or empty option in 'options' array is not allowed." }), false, null, ctx.CurrentSnapshotJson);
        }
        else if (!AgentSafetyState.IsProvidedValue(opt))
        {
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = $"Placeholder option '{opt}' is not allowed." }), false, null, ctx.CurrentSnapshotJson);
        }

        var res = await ctx.Host.InvokeDriverStringAsync("pickOption", ct, opt, multi, optList);
        if (UiToolArgs.IsOk(res, ctx.Host))
        {
            ctx.Safety.MarkDirty();
            var summaryOpt = optList is { Length: > 0 } ? string.Join(", ", optList) : opt;
            ctx.Ledger.Add($"انتخاب گزینه|{summaryOpt}");
        }
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class CloseComboHandler : IUiToolHandler
{
    public string ToolName => "close_combo";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var res = await ctx.Host.InvokeDriverStringAsync("closeCombo", ct);
        return new(res, false, null, ctx.CurrentSnapshotJson);
    }
}

public sealed class ClickActionHandler : IUiToolHandler
{
    // Polling budget for the post-click toast: a fixed 600ms sleep missed slow API responses and
    // let a refused delete go unremembered, so poll the snackbar and exit as soon as it appears
    // (review N3, 2026-11-30). Success toasts land just as fast, so the happy path stays quick.
    private const int DestructiveToastWaitMs = 1500;
    private const int DestructiveToastPollMs = 150;

    public string ToolName => "click_action";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var id = UiToolArgs.GetString(args, "id");
        var targetName = UiToolArgs.GetString(args, "targetName");
        var (route, wasInDialog) = ctx.Host.ReadUrlAndDialog(ctx.CurrentSnapshotJson);
        var (actionText, risk) = ctx.Host.LookupAction(ctx.CurrentSnapshotJson, id);
        var prevForm = AgentSnapshotProbe.ReadForm(ctx.CurrentSnapshotJson);
        // A dialog dismissed with Esc/cancel never produced a closing click, so an add dialog that is
        // no longer on screen must not stay latched and arm the guard for an unrelated later save.
        if (!wasInDialog && ctx.Safety.AddDialogOpen)
            ctx.Safety.ClearAddDialogOpen();
        var addDialogWasOpen = ctx.Safety.AddDialogOpen;

        var replacedDeleteErr = ctx.Safety.CheckReplacedDelete(risk);
        if (replacedDeleteErr != null)
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = replacedDeleteErr }), false, null, ctx.CurrentSnapshotJson);

        // Only add-like labels can trip the duplicate-record guard; every other click means the task
        // moved on, so it clears the flag instead of blocking (see AgentSafetyState.CheckRepeatAdd).
        var isAddLike = AgentSafetyState.IsAddLikeLabel(actionText);
        var repeatAddErr = isAddLike ? ctx.Safety.CheckRepeatAdd() : null;
        if (repeatAddErr != null)
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = repeatAddErr }), false, null, ctx.CurrentSnapshotJson);
        if (!isAddLike && ctx.Safety.JustSavedNewRecord)
            ctx.Safety.ClearJustSavedNewRecord();

        var wrongRecordErr = ctx.Safety.CheckWrongRecord(ctx.CurrentSnapshotJson, targetName);
        if (wrongRecordErr != null)
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = wrongRecordErr }), false, null, ctx.CurrentSnapshotJson);

        if (risk is "save" or "outbound")
        {
            var fileSaveErr = ctx.Safety.CheckFileSaveConfirmationNeeded(risk);
            if (fileSaveErr != null)
                return new(JsonSerializer.Serialize(new { ok = false, blocked = true, needsConfirmation = true, reason = fileSaveErr }), false, null, ctx.CurrentSnapshotJson);
        }

        // Only a real save is blocked by an empty required field: an outbound click (Download, Pay, ...)
        // on a page that happens to contain an unrelated empty required filter must not be refused.
        if (risk == "save")
        {
            var missingReq = AgentSafetyState.FindEmptyRequiredField(ctx.CurrentSnapshotJson);
            if (missingReq != null)
                return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = $"Required field '{missingReq}' is empty. Fill it or ask the user before saving." }), false, null, ctx.CurrentSnapshotJson);
        }

        if (risk == "destructive")
        {
            var readPrereqErr = ctx.Safety.CheckDeleteReadPrerequisite();
            if (readPrereqErr != null)
                return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = readPrereqErr }), false, null, ctx.CurrentSnapshotJson);

            var deleteBlocker = ctx.Safety.DeleteBlockerFor(targetName)
                ?? AgentSafetyState.CheckDeleteBlockers(ctx.CurrentSnapshotJson, targetName);
            if (deleteBlocker != null)
            {
                ctx.Safety.MarkDeleteRefused();
                return new(JsonSerializer.Serialize(new { ok = false, blocked = true, deleteRefused = true, reason = deleteBlocker }), false, null, ctx.CurrentSnapshotJson);
            }
        }

        // Report generation always requires explicit user permission, even in Auto mode. Seed the
        // "report" risk for any action whose label names a report (create/generate/view report,
        // گزارش / گزارش‌ساختن / گزارش سازی usw.) so the permission gate never auto-bypasses it.
        var actionTextLower = (actionText ?? string.Empty).ToLowerInvariant();
        if (risk != "destructive" && risk != "confirm" && risk != "outbound"
            && (actionTextLower.Contains("report") || actionTextLower.Contains("گزارش")
                || actionTextLower.Contains("گزارش‌ساختن") || actionTextLower.Contains("گزارش سازی")
                || actionTextLower.Contains("create report") || actionTextLower.Contains("generate report")))
        {
            risk = "report";
        }

        var (allowed, blockReason) = await ctx.Host.AuthorizeAsync(
            ctx.Mode, route, wasInDialog, actionText ?? string.Empty, risk, targetName, ctx.CurrentSnapshotJson, ctx.AskPermissionAsync, ct);
        if (!allowed)
        {
            if (risk == "destructive") ctx.Safety.MarkDeleteRefused();
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, deleteRefused = risk == "destructive", reason = blockReason }), false, null, ctx.CurrentSnapshotJson);
        }

        // Taken BEFORE the click: a toast that renders while the click settles is then recognised as
        // this click's own (fast wait), and a toast that was already visible can never be blamed on it.
        var toastBaseline = risk == "destructive"
            ? await ReadToastTextsAsync(ctx, ct, true) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : null;
        var res = await ctx.Host.InvokeDriverStringAsync("clickAction", ct, id);
        var targetNote = string.IsNullOrWhiteSpace(targetName) ? "" : $" ({targetName})";
        ctx.Ledger.Add($"کلیک دکمه|{actionText}{targetNote} [{risk}]");
        // A destructive click fires an async API call; its toast (success or "قابل حذف نیست")
        // renders after the fetch settles. Wait for it to appear instead of sleeping blindly.
        if (risk == "destructive")
            await WaitForToastAsync(ctx, toastBaseline!, ct);
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        if (risk == "destructive")
        {
            // Remember the failure per target so a retry of THIS record is refused with the real
            // reason, while a later delete of a different record is not contaminated by this toast.
            var blockerText = ExtractBlockerText(snap, toastBaseline!);
            if (blockerText != null)
                ctx.Safety.RememberDeleteBlocker(targetName, blockerText);
        }
        var saveDidNotComplete = ctx.Host.EvaluateSaveIncomplete(res, snap, wasInDialog, risk,
            prevForm?.Title, prevForm?.HasNonEmptyField == true);
        var (_, nowInDialog) = ctx.Host.ReadUrlAndDialog(snap);
        if (isAddLike && !wasInDialog && nowInDialog)
            ctx.Safety.MarkAddDialogOpen();
        if (wasInDialog && !nowInDialog)
        {
            ctx.Safety.SelectedRecordHint = null;
            ctx.Safety.ClearAddDialogOpen();
            // Arms the duplicate-record guard only for an add dialog that closed on a real save, so a
            // closed edit or cancelled dialog never blocks the next legitimate add click. The title
            // fallback keeps the guard working when the dialog was opened by the user (or by a label
            // that is not add-like), where no opening click was ever seen.
            if (risk == "save" && !saveDidNotComplete &&
                (addDialogWasOpen || AgentSafetyState.IsAddLikeLabel(prevForm?.Title)))
                ctx.Safety.MarkJustSavedNewRecord();
        }
        // An add page (not a dialog) saved by its own Add button also leaves the record in place: arm the same guard.
        if (risk == "save" && !saveDidNotComplete && isAddLike && !nowInDialog)
            ctx.Safety.MarkJustSavedNewRecord();
        if (risk == "save" && !saveDidNotComplete)
            ctx.Safety.MarkRecordSaved();
        if ((risk is "save" or "destructive" && !saveDidNotComplete) || (wasInDialog && !nowInDialog))
            ctx.Safety.MarkSaved();
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), saveDidNotComplete, snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }

    /// <summary>
    /// Waits for a toast that THIS click produced. Baseline matters (review M2-new): snackbars linger
    /// for seconds, so any visible toast from an earlier step would end the wait before this delete's
    /// own toast rendered, and the blocker would never be remembered. Only a NEW text releases the wait.
    /// </summary>
    private static async Task WaitForToastAsync(UiToolContext ctx, HashSet<string> baseline, CancellationToken ct)
    {
        var deadline = Environment.TickCount64 + DestructiveToastWaitMs;
        while (true)
        {
            var current = await ReadToastTextsAsync(ctx, ct, false);
            if (current == null)
                return; // driver went away mid-click: no toast will ever arrive, stop burning the budget
            if (current.Except(baseline).Any())
                return;
            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0)
                return;
            await Task.Delay(Math.Min(DestructiveToastPollMs, (int)remaining), ct);
        }
    }

    /// <summary>Visible snackbar texts as a set; null when the driver call itself failed.</summary>
    private static async Task<HashSet<string>?> ReadToastTextsAsync(UiToolContext ctx, CancellationToken ct, bool firstProbe)
    {
        try
        {
            var json = await ctx.Host.InvokeDriverStringAsync("getToastTexts", ct);
            var texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(json))
                return texts;
            // Parse, never string-compare: a formatting change in the JS would break an "[]" check.
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                foreach (var t in doc.RootElement.EnumerateArray())
                    if (t.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(t.GetString()))
                        texts.Add(t.GetString()!);
            return texts;
        }
        catch (JsonException ex)
        {
            ctx.Host.LogUiDebug("getToastTexts returned a non-JSON payload (driver contract broken?).", ex);
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JSException ex)
        {
            ctx.Host.LogUiDebug((firstProbe ? "initial " : "") + "getToastTexts probe failed: driver unavailable.", ex);
            return null;
        }
    }

    /// <summary>First blocker phrase in the snapshot's inUseSummary or toasts (post-delete failure).</summary>
    private static string? ExtractBlockerText(string snapshotJson, IReadOnlySet<string> staleToasts)
    {
        try
        {
            using var doc = JsonDocument.Parse(snapshotJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("inUseSummary", out var sum) && sum.ValueKind == JsonValueKind.String
                && AgentSafetyState.IsDeleteBlockerText(sum.GetString()))
                return sum.GetString();
            if (root.TryGetProperty("toasts", out var toasts) && toasts.ValueKind == JsonValueKind.Array)
                foreach (var t in toasts.EnumerateArray())
                    if (t.ValueKind == JsonValueKind.String && AgentSafetyState.IsDeleteBlockerText(t.GetString())
                        && !staleToasts.Contains(t.GetString()!))
                        return t.GetString();
        }
        catch (JsonException) { /* invalid snapshot: no blocker claim */ }
        return null;
    }
}

public sealed class ReadGridHeadersHandler : IUiToolHandler
{
    public string ToolName => "read_grid_headers";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var find = args.TryGetProperty("find", out _) ? UiToolArgs.GetString(args, "find") : null;
        var res = await ctx.Host.InvokeDriverStringAsync("readGridHeaders", ct, find);
        return new(res, false, null, ctx.CurrentSnapshotJson);
    }
}

public sealed class SelectGridRowHandler : IUiToolHandler
{
    public string ToolName => "select_grid_row";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var rowId = UiToolArgs.GetString(args, "rowId");
        var res = await ctx.Host.InvokeDriverStringAsync("selectGridRow", ct, rowId);
        if (UiToolArgs.IsOk(res, ctx.Host))
        {
            ctx.Safety.MarkRead();
            ctx.Safety.SelectedRecordHint = ExtractRowTextHint(ctx.CurrentSnapshotJson, rowId);
        }
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }

    private static string? ExtractRowTextHint(string snapshotJson, string rowId)
    {
        try
        {
            using var doc = JsonDocument.Parse(snapshotJson);
            if (!doc.RootElement.TryGetProperty("grids", out var grids) || grids.ValueKind != JsonValueKind.Array) return null;
            foreach (var g in grids.EnumerateArray())
            {
                if (!g.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) continue;
                foreach (var r in rows.EnumerateArray())
                {
                    if (r.TryGetProperty("rowId", out var rid) && rid.GetString() == rowId &&
                        r.TryGetProperty("cells", out var cells) && cells.ValueKind == JsonValueKind.Array)
                    {
                        return cells.EnumerateArray()
                            .Select(c => c.GetString() ?? "")
                            // The Id column is masked as '***' on every list page (sensitive-label "شناسه");
                            // a masked cell is a useless hint and made CheckWrongRecord block every save.
                            .FirstOrDefault(s => s.Trim().Length >= 2 && s.Trim() is not ("***" or "(hidden)"));
                    }
                }
            }
        }
        catch (JsonException) { /* ignore invalid snapshot */ }
        return null;
    }
}

public sealed class ClearFiltersHandler : IUiToolHandler
{
    public string ToolName => "clear_filters";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var restore = args.TryGetProperty("restore", out var rEl) && rEl.ValueKind == JsonValueKind.True;
        if (!restore)
        {
            // Clearing rewrites the user's saved list filters, so it needs the same light permission as other state changes.
            var (route, inDialog) = ctx.Host.ReadUrlAndDialog(ctx.CurrentSnapshotJson);
            var (allowed, blockReason) = await ctx.Host.AuthorizeAsync(
                ctx.Mode, route, inDialog, "Clear filters", "light", null, ctx.CurrentSnapshotJson, ctx.AskPermissionAsync, ct);
            if (!allowed)
                return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = blockReason }), false, null, ctx.CurrentSnapshotJson);
        }
        var res = await ctx.Host.InvokeDriverStringAsync(restore ? "restoreFilters" : "clearFilters", ct);
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class SortGridHandler : IUiToolHandler
{
    public string ToolName => "sort_grid";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var col = UiToolArgs.GetString(args, "column");
        if (string.IsNullOrWhiteSpace(col))
            return new(JsonSerializer.Serialize(new { ok = false, error = "Column name is required." }), false, null, ctx.CurrentSnapshotJson);

        var dir = args.TryGetProperty("direction", out _) ? UiToolArgs.GetString(args, "direction") : null;
        var res = await ctx.Host.InvokeDriverStringAsync("sortGrid", ct, col, dir);
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class RightClickHandler : IUiToolHandler
{
    public string ToolName => "right_click";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var id = UiToolArgs.GetString(args, "id");
        if (string.IsNullOrWhiteSpace(id))
            return new(JsonSerializer.Serialize(new { ok = false, error = "Element id is required." }), false, null, ctx.CurrentSnapshotJson);

        var res = await ctx.Host.InvokeDriverStringAsync("rightClick", ct, id);
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class MoveDashboardCardHandler : IUiToolHandler
{
    public string ToolName => "move_dashboard_card";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var card = UiToolArgs.GetString(args, "card");
        var other = UiToolArgs.GetString(args, "swapWith");
        if (string.IsNullOrWhiteSpace(card) || string.IsNullOrWhiteSpace(other))
            return new(JsonSerializer.Serialize(new { ok = false, error = "Both 'card' and 'swapWith' are required." }), false, null, ctx.CurrentSnapshotJson);

        var res = await ctx.Host.InvokeDriverStringAsync("swapDashboardCards", ct, card, other);
        if (UiToolArgs.IsOk(res, ctx.Host))
            ctx.Ledger.Add($"جابه‌جایی کارت|{card} ↔ {other}");
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class UploadFileToScreenHandler : IUiToolHandler
{
    public string ToolName => "upload_file_to_screen";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var id = UiToolArgs.GetString(args, "id");
        var attachmentId = UiToolArgs.GetString(args, "attachmentId");
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(attachmentId))
            return new(JsonSerializer.Serialize(new { ok = false, error = "Both field id and attachmentId are required." }), false, null, ctx.CurrentSnapshotJson);

        var (route, inDialog) = ctx.Host.ReadUrlAndDialog(ctx.CurrentSnapshotJson);
        var (allowed, blockReason) = await ctx.Host.AuthorizeAsync(
            ctx.Mode, route, inDialog, "Upload file", "write", attachmentId, ctx.CurrentSnapshotJson, ctx.AskPermissionAsync, ct);
        if (!allowed)
            return new(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = blockReason }), false, null, ctx.CurrentSnapshotJson);

        var file = await ctx.Host.GetAttachmentAsync(attachmentId, ct);
        if (file == null || string.IsNullOrWhiteSpace(file.FileName) || string.IsNullOrWhiteSpace(file.Content))
            return new(JsonSerializer.Serialize(new { ok = false, error = $"Attachment '{attachmentId}' not found or expired." }), false, null, ctx.CurrentSnapshotJson);

        var res = await ctx.Host.InvokeDriverStringAsync("uploadFileToInput", ct, id, file.FileName, file.Content, file.ContentType ?? "application/octet-stream");
        if (UiToolArgs.IsOk(res, ctx.Host))
            ctx.Safety.MarkDirty();
        var snap = await ctx.Host.CaptureSnapshotAsync(ct);
        return new(JsonSerializer.Serialize(new { result = ctx.Host.TryParseNode(res), snapshot = ctx.Host.TryParseNode(snap) }), false, null, snap);
    }
}

public sealed class LookAtScreenHandler : IUiToolHandler
{
    public string ToolName => "look_at_screen";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var question = UiToolArgs.GetString(args, "question");
        var mode = UiToolArgs.GetString(args, "mode");
        var visibleText = await ctx.Host.InvokeDriverStringAsync("captureVisibleText", ct);
        string? imageBase64 = null;
        string? mediaType = null;
        if (ctx.Host.IsVisionEnabled && string.Equals(mode, "picture", StringComparison.OrdinalIgnoreCase))
        {
            var captured = await ctx.Host.InvokeDriverStringAsync("capturePicture", ct);
            if (!string.IsNullOrWhiteSpace(captured))
            {
                imageBase64 = captured;
                mediaType = "image/png";
            }
        }
        var lookRes = await ctx.Host.PostLookAsync(visibleText, question, imageBase64, mediaType, ct);
        if (lookRes?.Usage != null)
            await ctx.OnLookUsageAsync(lookRes.Usage.Calls, lookRes.Usage.InputTokens, lookRes.Usage.OutputTokens, lookRes.Usage.CachedInputTokens, lookRes.Usage.Cost);
        if (lookRes == null || !string.IsNullOrWhiteSpace(lookRes.Error))
            return new(JsonSerializer.Serialize(new { ok = false, error = lookRes?.Error ?? "Look failed." }), false, null, ctx.CurrentSnapshotJson);
        return new(JsonSerializer.Serialize(new { ok = true, answer = lookRes.Text, usedPicture = imageBase64 != null }), false, null, ctx.CurrentSnapshotJson);
    }
}

public sealed class LookupTermHandler : IUiToolHandler
{
    public string ToolName => "lookup_term";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var term = UiToolArgs.GetString(args, "term");
        var (route, _) = await ctx.Host.ResolveRouteAsync(term, ct);
        return new(JsonSerializer.Serialize(new { ok = true, term, mappedRoute = route, translated = ctx.Host.LookupTerm(term) }), false, null, ctx.CurrentSnapshotJson);
    }
}

public sealed class AskUserHandler : IUiToolHandler
{
    public string ToolName => "ask_user";
    public async Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var question = UiToolArgs.GetString(args, "question");
        var options = args.TryGetProperty("options", out var optEl) && optEl.ValueKind == JsonValueKind.Array
            ? optEl.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToArray()
            : null;
        var answer = await ctx.AskUserAsync(question, options, ct);
        if (ctx.Safety.HasAttachmentsInTask && ctx.Safety.HasUnsavedChanges && IsSaveConfirmation(question, answer))
            ctx.Safety.MarkFileSaveConfirmed();
        return new(JsonSerializer.Serialize(new { ok = true, answer }), false, null, ctx.CurrentSnapshotJson);
    }

    private static bool IsSaveConfirmation(string question, string answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return false;
        var asksSave = question.Contains("save", StringComparison.OrdinalIgnoreCase)
                    || question.Contains("confirm", StringComparison.OrdinalIgnoreCase)
                    || question.Contains("ذخیره", StringComparison.Ordinal)
                    || question.Contains("تایید", StringComparison.Ordinal)
                    || question.Contains("ثبت", StringComparison.Ordinal);
        if (!asksSave) return false;

        var norm = answer.Trim().ToLowerInvariant();
        return norm is not ("no" or "n" or "cancel" or "deny" or "stop" or "خیر" or "نه" or "انصراف" or "لغو");
    }
}

public sealed class FinishHandler : IUiToolHandler
{
    public string ToolName => "finish";
    public Task<UiToolResult> ExecuteAsync(JsonElement args, UiToolContext ctx, CancellationToken ct)
    {
        var summary = UiToolArgs.GetString(args, "summary");
        if (string.IsNullOrWhiteSpace(summary))
            return Task.FromResult(new UiToolResult(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = "Non-empty summary is required for finish." }), false, null, ctx.CurrentSnapshotJson));

        if (AgentLoopGuards.AdvisesModeSwitch(summary))
        {
            if (!ctx.Safety.AutoAdviceNudged)
            {
                ctx.Safety.MarkAutoAdviceNudged();
                return Task.FromResult(new UiToolResult(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = "Do not tell the user to switch agent modes in the finish summary. Rewrite it describing what you completed or found." }), false, null, ctx.CurrentSnapshotJson));
            }
            summary = AgentLoopGuards.StripModeAdvice(summary);
            if (string.IsNullOrWhiteSpace(summary))
                return Task.FromResult(new UiToolResult(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = "Write a finish summary of the work done, without mode-switch advice." }), false, null, ctx.CurrentSnapshotJson));
        }

        var unsavedErr = ctx.Safety.CheckFinishOrNavAllowed();
        if (unsavedErr != null)
            return Task.FromResult(new UiToolResult(JsonSerializer.Serialize(new { ok = false, blocked = true, reason = unsavedErr }), false, null, ctx.CurrentSnapshotJson));

        return Task.FromResult(new UiToolResult(JsonSerializer.Serialize(new { ok = true }), true, summary, ctx.CurrentSnapshotJson));
    }
}
