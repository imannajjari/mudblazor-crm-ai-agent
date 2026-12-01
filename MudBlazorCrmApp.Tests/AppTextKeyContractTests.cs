using System.Text.RegularExpressions;
using MudBlazorCrmApp.Shared.Blazor.Services;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// AppText.Get returns the key itself for an unknown key, so a typo shows up as "ENT_NAMEE" on screen
/// and nowhere else. This walks every literal key used through an AppText indexer in the shared
/// Blazor project and requires a Persian and an English caption for it.
/// </summary>
public partial class AppTextKeyContractTests
{
    private static DirectoryInfo SharedBlazor()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "MudBlazorCrmApp.Shared.Blazor")))
            dir = dir.Parent;
        return new DirectoryInfo(Path.Combine(dir!.FullName, "MudBlazorCrmApp.Shared.Blazor"));
    }

    [GeneratedRegex("""\b(?:L|appText|text|AppText)\["([A-Z][A-Z0-9_]{3,})"\]""")]
    private static partial Regex KeyUse();

    [Fact]
    public void EveryLiteralAppTextKeyInTheSharedProject_HasAPersianAndAnEnglishCaption()
    {
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var files = Directory.GetFiles(SharedBlazor().FullName, "*.*", SearchOption.AllDirectories)
            .Where(p => (p.EndsWith(".razor") || p.EndsWith(".cs")) && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

        foreach (var file in files)
            foreach (Match m in KeyUse().Matches(File.ReadAllText(file)))
            {
                var captions = AppText.AllCaptionsFor(m.Groups[1].Value);
                if (captions.Count != 2 || captions.Any(string.IsNullOrWhiteSpace))
                    missing.Add($"{m.Groups[1].Value} ({Path.GetFileName(file)})");
            }

        Assert.True(missing.Count == 0, "Keys without both captions: " + string.Join(", ", missing));
    }

    [Fact]
    public void LedgerLines_FollowTheUiLanguage_AndLegacyLinesPassThrough()
    {
        var text = new AppText();
        text.SetLanguage("en");
        Assert.Equal("Set field|Name: «Acme»", AgentClientTranscriptHelper.LocalizeLedgerItem("AGENT_LEDGER_SET_FIELD|Name: «Acme»", k => text[k]));

        text.SetLanguage("fa");
        Assert.StartsWith(text["AGENT_LEDGER_SET_FIELD"] + "|", AgentClientTranscriptHelper.LocalizeLedgerItem("AGENT_LEDGER_SET_FIELD|Name: «Acme»", k => text[k]));

        const string legacy = "مقداردهی فیلد|Name: «Acme»";
        Assert.Equal(legacy, AgentClientTranscriptHelper.LocalizeLedgerItem(legacy, k => text[k]));

        text.SetLanguage("en");
        var summary = AgentClientTranscriptHelper.AppendLedger("Done.", ["AGENT_LEDGER_CLICK|Save [save]"], "Actions:", k => text[k]);
        Assert.Contains("- Click button|Save [save]", summary);
        Assert.Equal("Stopped:\n- Pick option|Red", AgentClientTranscriptHelper.BuildStopSummary(["AGENT_LEDGER_PICK_OPTION|Red"], "Stopped:", k => text[k]));
    }
}
