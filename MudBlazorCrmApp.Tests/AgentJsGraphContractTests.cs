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
    public void Snapshot_SendsNavRoutesOnlyWhenAskedAndReportsViewportWidth()
    {
        var js = ReadAgentFile("agent", "03-AgentSnapshot.js");
        Assert.Contains("function captureSnapshot(maxRowsParam, includeNavRoutes)", js);
        Assert.Contains("includeNavRoutes ? { navRoutes: getNavRouteList() } : {}", js);
        Assert.Contains("viewportWidth: window.innerWidth", js);
        Assert.DoesNotContain("ariaRowCount", js);
        Assert.Contains("captions[captions.length - 1]", js);
    }

    [Fact]
    public void OnlyTheFirstSnapshotAndScanScreenAskForNavRoutes()
    {
        var services = Path.Combine(LocateSharedBlazor().FullName, "Services");
        var callers = Directory.GetFiles(services, "*.cs", SearchOption.AllDirectories)
            .Where(p => File.ReadAllText(p).Contains(".CaptureSnapshotWithRoutesAsync(", StringComparison.Ordinal))
            .Select(p => Path.GetFileName(p)!)
            .Order()
            .ToArray();

        Assert.Equal(["AgentClientService.cs", "UiToolHandlers.cs"], callers);
        Assert.Contains("CaptureSnapshotWithRoutesAsync(15, ct)", File.ReadAllText(Path.Combine(services, "AgentClientService.cs")));
        Assert.Contains("CaptureSnapshotWithRoutesAsync(rows, ct)", File.ReadAllText(Path.Combine(services, "Agent", "UiToolHandlers.cs")));
    }

    [Fact]
    public void WaitForSettle_RequiresAQuietDomWindow_IgnoringPanelAndAttributeOnlyChanges()
    {
        var js = ReadAgentFile("agent", "01-AgentCore.js");

        Assert.Contains("new MutationObserver(", js);
        Assert.Contains("childList: true, subtree: true, characterData: true", js);
        Assert.DoesNotContain("attributes: true", js);
        Assert.Contains("!isExcluded(el)", js);
        Assert.Contains("Date.now() - state.lastMutationAt >= QUIET_MS", js);
    }

    [Fact]
    public void Boot_ImportsEveryModuleInTheAgentFolder()
    {
        var agentDir = Path.Combine(LocateSharedBlazor().FullName, "wwwroot", "js", "agent");
        var boot = Boot();
        var missing = Directory.GetFiles(agentDir, "*.js")
            .Select(p => Path.GetFileName(p)!)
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
    public void EveryStringInvokedDriverFunction_ReturnsAString()
    {
        // Sister test of EveryDriverNameInvokedFromCSharp: existence is not enough, the channel
        // matters. Anything reached through InvokeDriverStringAsync / InvokeAsync<string> is
        // deserialized as a C# string, so returning a bare array or object throws JsonException on
        // the .NET side and the whole tool call fails (review M1-new, 2026-11-30: getToastTexts
        // returned a raw Array.from(...) and EVERY destructive click broke).
        var stringFns = InvokedDriverNames(stringChannelOnly: true);
        Assert.True(stringFns.Count >= 15, "the string-channel scan looks broken, only found: " + stringFns.Count);

        var jsSources = AgentJsSources();
        var offenders = new List<string>();
        foreach (var fn in stringFns)
        {
            var bodies = jsSources
                .Select(src => FunctionBody(src, fn))
                .Where(b => b != null)
                .ToList();
            Assert.True(bodies.Count > 0, $"no JS definition found for crmAgentDriver.{fn}");

            foreach (var body in bodies)
            {
                // String-producing shapes used by this driver: JSON.stringify, string literals,
                // joined text, or a Promise resolving one (Blazor awaits it). Anything else that
                // hands back a JS array/object is a contract break.
                var ok = body!.Contains("JSON.stringify(") || body.Contains(".join(")
                    || Regex.IsMatch(body, @"return\s*['""`]") || body.Contains("new Promise(")
                    || Regex.IsMatch(body, @"return\s+[A-Za-z_$][A-Za-z0-9_$]*\(");   // delegates to a helper
                if (!ok)
                    offenders.Add(fn + "  [" + FirstReturn(body) + "]");
            }
        }

        Assert.False(offenders.Count > 0,
            "invoked from C# as InvokeAsync<string> but the JS body never produces a string: "
            + string.Join(", ", offenders));
    }

    /// <summary>Driver fn names C# reaches, optionally only through the string-returning channel.</summary>
    private static SortedSet<string> InvokedDriverNames(bool stringChannelOnly)
    {
        var repoRoot = LocateSharedBlazor().Parent!.FullName;
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(repoRoot, "*.cs", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(repoRoot, "*.razor", SearchOption.AllDirectories)))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var text = File.ReadAllText(file);
            if (!stringChannelOnly)
                foreach (Match m in Regex.Matches(text, "\"crmAgentDriver\\.([A-Za-z_][A-Za-z0-9_]*)\""))
                    names.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, stringChannelOnly
                         ? "InvokeDriverStringAsync\\(\\s*\"([A-Za-z_][A-Za-z0-9_]*)\""
                         : "InvokeDriver(?:String|Void)Async\\(\\s*\"([A-Za-z_][A-Za-z0-9_]*)\""))
                names.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, "InvokeAsync<string>\\(\\s*\"crmAgentDriver\\.([A-Za-z_][A-Za-z0-9_]*)\""))
                names.Add(m.Groups[1].Value);
        }
        return names;
    }

    private static List<string> AgentJsSources()
    {
        var jsDir = Path.Combine(LocateSharedBlazor().FullName, "wwwroot", "js");
        return Directory.GetFiles(jsDir, "*.js", SearchOption.AllDirectories).Select(File.ReadAllText).ToList();
    }

    /// <summary>
    /// Body of `function name(...) { ... }` (async allowed) with brace matching that ignores
    /// comments and string literals — driver modules contain apostrophes inside comments, which a
    /// naive scanner reads as an unterminated string.
    /// </summary>
    private static string? FunctionBody(string js, string name)
    {
        var m = Regex.Match(js, @"(?:async\s+)?function\s+" + Regex.Escape(name) + @"\s*\([^)]*\)\s*\{");
        if (!m.Success) return null;

        var i = m.Index + m.Length;
        var start = i;
        var depth = 1;
        while (i < js.Length && depth > 0)
        {
            var c = js[i];
            if (c == '/' && i + 1 < js.Length && js[i + 1] == '/')
            {
                while (i < js.Length && js[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < js.Length && js[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < js.Length && !(js[i] == '*' && js[i + 1] == '/')) i++;
                i += 2;
                continue;
            }
            if (c is '\'' or '"')
            {
                var quote = c;
                var j = i + 1;
                while (j < js.Length && js[j] != quote && js[j] != '\n')
                    j += js[j] == '\\' ? 2 : 1;
                // No closing quote on the same line: it was an apostrophe inside prose, not a string.
                if (j >= js.Length || js[j] != quote) { i++; continue; }
                i = j + 1;
                continue;
            }
            if (c == '`')
            {
                var j = i + 1;
                while (j < js.Length && js[j] != '`') j += js[j] == '\\' ? 2 : 1;
                i = j + 1;
                continue;
            }
            if (c == '{') depth++;
            else if (c == '}') depth--;
            i++;
        }
        return depth == 0 ? js[start..(i - 1)] : null;
    }

    private static string FirstReturn(string body)
    {
        var m = Regex.Match(body, @"return\s*[^\r\n]{0,60}");
        return m.Success ? m.Value.Trim() : "(no return)";
    }

    [Fact]
    public void GetToastTexts_ReturnsJsonStringNotARawArray()
    {
        // The exact M1-new regression, pinned directly so a fix cannot silently regress.
        var body = FunctionBody(ReadAgentFile("agent", "03-AgentSnapshot.js"), "getToastTexts");
        Assert.NotNull(body);
        Assert.Matches(@"return\s*JSON\.stringify\(", body!);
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
