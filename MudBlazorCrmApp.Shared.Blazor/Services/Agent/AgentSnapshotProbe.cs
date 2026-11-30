using System.Text.Json;

namespace MudBlazorCrmApp.Shared.Blazor.Services.Agent;

/// <summary>
/// Reads the dialog-form state out of a captureSnapshot payload. Shared by the save-completeness
/// evaluator and the click handler so both agree on what "the form was reset" means.
/// </summary>
public static class AgentSnapshotProbe
{
    public sealed record FormState(string? Title, bool HasFields, bool HasNonEmptyField);

    public static FormState ReadFromRoot(JsonElement root)
    {
        var title = root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString() : null;
        if (!root.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Array)
            return new FormState(title, false, false);

        var hasFields = false;
        foreach (var f in fields.EnumerateArray())
        {
            hasFields = true;
            // A non-string value (number/bool) is real content; only blank strings count as empty.
            var text = f.TryGetProperty("value", out var v)
                ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString())
                : null;
            if (!string.IsNullOrWhiteSpace(text))
                return new FormState(title, true, true);
        }
        return new FormState(title, hasFields, false);
    }

    /// <summary>Null when the payload is not a readable snapshot; callers must stay conservative.</summary>
    public static FormState? ReadForm(string? snapshotJson)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(snapshotJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? ReadFromRoot(doc.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
