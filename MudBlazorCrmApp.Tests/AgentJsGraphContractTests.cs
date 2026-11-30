using System.Text.RegularExpressions;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// The driver JS is a plain module graph with no bundler and no compile step, so drift is caught
/// only here: every module file must be imported by 99-AgentBoot.js, every crmAgentDriver.* name the
/// C# side invokes must exist in the assembled api, and index.html must load the entry as a module.
/// </summary>
public class AgentJsGraphContractTests
{
    private const string EntryTag = "type=\"module\" src=\"_content/MudBlazorCrmApp.Shared.Blazor/js/agentDriver.js\"";

    private static DirectoryInfo LocateSharedBlazor()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "MudBlazorCrmApp.Shared.Blazor");
            if (Directory.Exists(candidate)) return new DirectoryInfo(candidate);
            dir = dir.Parent;
        }
        throw new FileNotFoundException("MudBlazorCrmApp.Shared.Blazor was not found walking up from " + AppContext.BaseDirectory);
    }

    private static string ReadAgentFile(params string[] parts)
    {
        var path = Path.Combine(new[] { LocateSharedBlazor().FullName, "wwwroot", "js" }.Concat(parts).ToArray());
        return File.ReadAllText(path);
    }

    private static string Boot() => ReadAgentFile("agent", "99-AgentBoot.js");

    [Fact]
    public void Boot_ImportsEveryModuleInTheAgentFolder()
    {
        var agentDir = Path.Combine(LocateSharedBlazor().FullName, "wwwroot", "js", "agent");
        var boot = Boot();
        var missing = Directory.GetFiles(agentDir, "*.js")
            .Select(Path.GetFileName)
            .Where(f => !f!.Equals("99-AgentBoot.js", StringComparison.Ordinal))
            .Where(f => !boot.Contains($"import './{f}';", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        Assert.False(missing.Count > 0, "99-AgentBoot.js never imports: " + string.Join(", ", missing));
    }

    [Fact]
    public void Boot_ImportsCoreFirstAndInNumericOrder_AndPublishesTheDriver()
    {
        var boot = Boot();
        var imports = Regex.Matches(boot, @"import '\./([0-9A-Za-z-]+)\.js'")
            .Select(m => m.Groups[1].Value).ToList();

        Assert.True(imports.Count > 0, "99-AgentBoot.js has no module imports.");
        // Every module reads window.__agent while it executes, so Core must come first and the
        // numeric prefix order must be kept.
        Assert.Equal("01-AgentCore", imports[0]);
        Assert.Equal(imports.OrderBy(x => x, StringComparer.Ordinal).ToList(), imports);
        Assert.Contains("window.crmAgentDriver = api;", boot, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryDriverNameInvokedFromCSharp_ExistsInTheAssembledApi()
    {
        var repoRoot = LocateSharedBlazor().Parent!.FullName;
        var invoked = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(repoRoot, "*.cs", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(repoRoot, "*.razor", SearchOption.AllDirectories)))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, "\"crmAgentDriver\\.([A-Za-z_][A-Za-z0-9_]*)\""))
                invoked.Add(m.Groups[1].Value);
            // The dispatcher prepends the namespace, so handler call sites name the function bare.
            foreach (Match m in Regex.Matches(text, "InvokeDriver(?:String|Void)Async\\(\\s*\"([A-Za-z_][A-Za-z0-9_]*)\""))
                invoked.Add(m.Groups[1].Value);
        }

        // Guards the scanner itself: an empty scan would make the parity check vacuous.
        foreach (var probe in new[] { "captureSnapshot", "clickAction", "loadPanelState", "isReady" })
            Assert.True(invoked.Contains(probe), "The C# scan did not find crmAgentDriver." + probe);
        var boot = Boot();
        var missing = invoked.Where(n => !Regex.IsMatch(boot, @"^\s*" + n + ":", RegexOptions.Multiline)).ToList();

        Assert.False(missing.Count > 0, "crmAgentDriver api has no: " + string.Join(", ", missing));
    }

    [Fact]
    public void VoiceStartResult_StillCarriesTheStartedFlagThePanelParses()
    {
        var voice = ReadAgentFile("agent", "10-AgentVoice.js");
        Assert.Contains("started: true", voice, StringComparison.Ordinal);
        Assert.Contains("started: false", voice, StringComparison.Ordinal);
    }

    [Fact]
    public void Entry_IsLoadedAsAModule_AndNoDocumentWriteLoaderRemains()
    {
        var repoRoot = LocateSharedBlazor().Parent!.FullName;
        var index = File.ReadAllText(Path.Combine(repoRoot, "MudBlazorCrmApp.Blazor", "wwwroot", "index.html"));
        Assert.Contains(EntryTag, index, StringComparison.Ordinal);

        Assert.DoesNotContain("document.write", ReadAgentFile("agentDriver.js"), StringComparison.OrdinalIgnoreCase);
    }
}
