using System.Text.RegularExpressions;

namespace MudBlazorCrmApp.Shared.Blazor.Services.Agent;

/// <summary>
/// Duplicate-record half of <see cref="AgentSafetyState"/>: tracks the add dialog so a saved record
/// cannot be added a second time, and keeps the label vocabulary for that guard in one place.
/// </summary>
public sealed partial class AgentSafetyState
{
    /// <summary>True while the dialog opened by an add-like button is still waiting for its save.</summary>
    public bool AddDialogOpen { get; private set; }

    /// <summary>True after that add dialog closed on a successful save: the record exists, it must not be added twice.</summary>
    public bool JustSavedNewRecord { get; private set; }

    public void MarkAddDialogOpen() => AddDialogOpen = true;
    public void ClearAddDialogOpen() => AddDialogOpen = false;
    public void MarkJustSavedNewRecord() => JustSavedNewRecord = true;
    public void ClearJustSavedNewRecord() => JustSavedNewRecord = false;

    // Word boundaries keep "Renew"/"Address" out of the duplicate-add guard; Persian labels need none.
    [GeneratedRegex(@"(?<![a-z])(add|new)(?![a-z])|جدید|افزودن", RegexOptions.IgnoreCase)]
    private static partial Regex AddLikePattern();

    public static bool IsAddLikeLabel(string? label) => AddLikePattern().IsMatch(label ?? string.Empty);

    /// <summary>
    /// Duplicate-record guard: the add dialog was already saved and closed, yet the model still sees
    /// an add button on the list page and re-clicks it. scan_screen/go_to_page clear the flag, so this
    /// blocks at most one click before the model verifies the grid.
    /// </summary>
    public string? CheckRepeatAdd() =>
        JustSavedNewRecord
            ? "A new record was just saved successfully (the add dialog closed). Do not click the add button again on the list page unless the user explicitly asks to add another record. Check the grid rows (or call `scan_screen`) to verify the record is there, then `finish`."
            : null;
}
