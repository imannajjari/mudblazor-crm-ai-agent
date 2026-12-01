using System.Reflection;
using System.Text.RegularExpressions;
using MudBlazorCrmApp.Services.Agent;
using MudBlazorCrmApp.Shared.Models;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public sealed class AgentSchemaParameterContractTests
{
    private static DirectoryInfo RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "MudBlazorCrmApp.Shared.Blazor")))
            dir = dir.Parent;
        return dir ?? throw new DirectoryNotFoundException("Repository root not found from " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, HashSet<string>> SchemaParameters() =>
        AgentToolSchemas.GetTools().ToDictionary(
            t => t.GetProperty("function").GetProperty("name").GetString()!,
            t =>
            {
                var fn = t.GetProperty("function");
                var names = new HashSet<string>(StringComparer.Ordinal);
                if (fn.TryGetProperty("parameters", out var p) && p.TryGetProperty("properties", out var props))
                    foreach (var prop in props.EnumerateObject()) names.Add(prop.Name);
                return names;
            });

    private static string AgentSources(params string[] relativeDirs)
    {
        var root = RepoRoot().FullName;
        return string.Concat(relativeDirs
            .SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.EndsWith("AgentToolSchemas.cs", StringComparison.Ordinal))
            .Select(File.ReadAllText));
    }

    [Fact]
    public void EverySchemaParameter_IsNamedByCodeThatHandlesTheTool()
    {
        var sources = AgentSources(
            Path.Combine("MudBlazorCrmApp.Shared.Blazor", "Services", "Agent"),
            Path.Combine("MudBlazorCrmApp", "Services", "Agent"));

        var orphans = SchemaParameters()
            .SelectMany(kv => kv.Value.Select(p => (Tool: kv.Key, Param: p)))
            .Where(x => !Regex.IsMatch(sources, $"(?:Get\\w*|TryGetProperty|GetProperty|TryRead\\w*)\\(\\s*(?:args\\s*,\\s*)?\"{Regex.Escape(x.Param)}\""))
            .Select(x => $"{x.Tool}.{x.Param}")
            .ToList();

        Assert.True(orphans.Count == 0, "Schema parameters no handler reads (Get*/TryGetProperty/TryRead* with the literal name): " + string.Join(", ", orphans));
    }

    [Fact]
    public void EveryArgumentTheClientHandlersRead_IsDeclaredInSomeSchema()
    {
        var handlers = AgentSources(Path.Combine("MudBlazorCrmApp.Shared.Blazor", "Services", "Agent"));
        var read = Regex.Matches(handlers, @"UiToolArgs\.Get\w+\(args,\s*""(\w+)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        var declared = SchemaParameters().Values.SelectMany(v => v).ToHashSet(StringComparer.Ordinal);

        var undeclared = read.Where(r => !declared.Contains(r)).OrderBy(r => r).ToList();

        Assert.True(undeclared.Count == 0, "Handler arguments missing from every schema: " + string.Join(", ", undeclared));
    }

    [Fact]
    public void EveryDataSourceSearchField_ExistsAsAStringPropertyOnItsEntity()
    {
        var sources = typeof(AgentDataService)
            .GetField("Sources", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        var entityTypes = typeof(Lead).Assembly.GetTypes().Where(t => t.Namespace == typeof(Lead).Namespace)
            .ToDictionary(t => t.Name, StringComparer.Ordinal);

        var bad = new List<string>();
        foreach (var def in ((System.Collections.IDictionary)sources).Values)
        {
            var t = def.GetType();
            var searchField = (string?)t.GetProperty("SearchField")!.GetValue(def);
            if (searchField is null) continue;
            var entity = (string)t.GetProperty("EndpointOrEntity")!.GetValue(def)!;
            var name = (string)t.GetProperty("Name")!.GetValue(def)!;
            var prop = entityTypes.TryGetValue(entity, out var type) ? type.GetProperty(searchField) : null;
            if (prop is null || prop.PropertyType != typeof(string))
                bad.Add($"{name} -> {entity}.{searchField}");
        }

        Assert.True(bad.Count == 0, "Search fields that are not string properties of the entity: " + string.Join(", ", bad));
    }

    [Fact]
    public void UiToolFailure_ReturnsTheFixedText_AndNeverSerializesTheException()
    {
        Assert.Equal(
            "The tool failed unexpectedly. Take a fresh screen snapshot, then try a different step or ask the user.",
            MudBlazorCrmApp.Shared.Blazor.Services.Agent.AgentUiToolDispatcher.ToolFailedMessage);

        var source = File.ReadAllText(Path.Combine(RepoRoot().FullName,
            "MudBlazorCrmApp.Shared.Blazor", "Services", "Agent", "AgentUiToolDispatcher.cs"));
        Assert.DoesNotContain("error = ex.", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ex.Message", source, StringComparison.Ordinal);
    }
}