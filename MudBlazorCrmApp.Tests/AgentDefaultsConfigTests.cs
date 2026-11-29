using System.Reflection;
using System.Text.Json;
using MudBlazorCrmApp.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// appsettings.json must list EVERY AgentOptions key with its code-default value, so deployments
/// see the full knob surface and cannot silently drift from AgentOptions/Normalize() defaults.
/// </summary>
public class AgentDefaultsConfigTests
{
    private static string LocateAppSettings()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "MudBlazorCrmApp", "appsettings.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("MudBlazorCrmApp/appsettings.json was not found walking up from " + AppContext.BaseDirectory);
    }

    [Fact]
    public void AppSettings_AgentSection_ContainsEveryAgentOptionKey_WithTheCodeDefaultValue()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(LocateAppSettings()));
        Assert.True(doc.RootElement.TryGetProperty("Agent", out var agent), "appsettings.json has no 'Agent' section.");

        var jsonKeys = new HashSet<string>(agent.EnumerateObject().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        var defaults = new AgentOptions();
        var missing = new List<string>();
        var mismatched = new List<string>();

        foreach (var prop in typeof(AgentOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!jsonKeys.Contains(prop.Name))
            {
                missing.Add(prop.Name);
                continue;
            }
            var json = agent.GetProperty(prop.Name);
            var def = prop.GetValue(defaults);

            if (json.ValueKind == JsonValueKind.Null)
            {
                if (def is not null) mismatched.Add($"{prop.Name}: json null but default is {def}");
                continue;
            }

            var equal = prop.PropertyType switch
            {
                var t when t == typeof(string) => json.ValueKind == JsonValueKind.String && json.GetString() == (string?)def,
                var t when t == typeof(bool) => json.ValueKind == JsonValueKind.True && def is true || json.ValueKind == JsonValueKind.False && def is false,
                var t when t == typeof(bool?) => json.ValueKind == JsonValueKind.True && def is true || json.ValueKind == JsonValueKind.False && def is false,
                var t when t == typeof(int) => json.TryGetInt32(out var i) && def is int d && i == d,
                var t when t == typeof(decimal) => json.TryGetDecimal(out var m) && def is decimal dm && m == dm,
                _ => false,
            };
            if (!equal) mismatched.Add($"{prop.Name}: json {json.GetRawText()} but default is {def}");
        }

        Assert.True(missing.Count == 0, $"Keys missing from appsettings.json Agent section: {string.Join(", ", missing)}");
        Assert.True(mismatched.Count == 0, $"Values differ from AgentOptions defaults: {string.Join("; ", mismatched)}");
    }

    [Fact]
    public void AppSettings_AgentSection_HasNoUnknownKeys_AndKeepsAgentDisabled()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(LocateAppSettings()));
        var agent = doc.RootElement.GetProperty("Agent");
        var known = new HashSet<string>(
            typeof(AgentOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name),
            StringComparer.OrdinalIgnoreCase);

        var unknown = agent.EnumerateObject().Where(p => !known.Contains(p.Name)).Select(p => p.Name).ToList();
        Assert.True(unknown.Count == 0, $"Unknown Agent keys: {string.Join(", ", unknown)}");
        Assert.False(agent.GetProperty("Enabled").GetBoolean(), "checked-in appsettings.json must ship with Agent disabled.");
        Assert.True(agent.GetProperty("ApiKey").ValueKind == JsonValueKind.Null, "no API key may ever be checked in.");
    }
}
