using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// Fail-closed rules of the permission gate: outbound actions and unknown labels prompt in every
/// mode (Auto included); save/write still bypass the prompt only in Auto.
/// </summary>
public class AgentPermissionGateRiskTests
{
    private static async Task<(bool Allowed, int Prompts)> RunAsync(
        AgentMode mode, string risk, PermissionDecision decision = PermissionDecision.AllowOnce, AgentPermissionGate? gate = null)
    {
        gate ??= new AgentPermissionGate();
        var prompts = 0;
        var (allowed, _) = await gate.AuthorizeAsync(
            mode, "/Contact", false, "Send Email", risk, "", "{}",
            (_, _, _) => { prompts++; return Task.FromResult(decision); }, CancellationToken.None);
        return (allowed, prompts);
    }

    [Theory]
    [InlineData(AgentMode.Manual)]
    [InlineData(AgentMode.SemiAuto)]
    [InlineData(AgentMode.Auto)]
    public async Task Outbound_PromptsInEveryMode(AgentMode mode)
    {
        var (allowed, prompts) = await RunAsync(mode, "outbound");
        Assert.True(allowed);
        Assert.Equal(1, prompts);
    }

    [Theory]
    [InlineData(AgentMode.Manual)]
    [InlineData(AgentMode.SemiAuto)]
    [InlineData(AgentMode.Auto)]
    public async Task Unknown_PromptsInEveryMode(AgentMode mode)
    {
        foreach (var risk in new[] { "ask", "something-new" })
        {
            var (allowed, prompts) = await RunAsync(mode, risk);
            Assert.True(allowed);
            Assert.Equal(1, prompts);
        }
    }

    [Fact]
    public async Task Outbound_DeclineBlocksAndIsRemembered()
    {
        var gate = new AgentPermissionGate();
        var (first, _) = await RunAsync(AgentMode.Auto, "outbound", PermissionDecision.Deny, gate);
        var (second, promptsSecond) = await RunAsync(AgentMode.Auto, "outbound", PermissionDecision.AllowOnce, gate);

        Assert.False(first);
        Assert.False(second);
        Assert.Equal(0, promptsSecond);
    }

    [Fact]
    public async Task Outbound_AllowAlwaysIsNeverCached()
    {
        var gate = new AgentPermissionGate();
        await RunAsync(AgentMode.Auto, "outbound", PermissionDecision.AllowAlways, gate);
        var (_, prompts) = await RunAsync(AgentMode.Auto, "outbound", PermissionDecision.AllowOnce, gate);

        Assert.False(gate.HasAlwaysAllowed);
        Assert.Equal(1, prompts);
    }

    [Theory]
    [InlineData("save")]
    [InlineData("write")]
    public async Task SaveAndWrite_BypassPromptOnlyInAuto(string risk)
    {
        Assert.Equal(0, (await RunAsync(AgentMode.Auto, risk)).Prompts);
        Assert.Equal(1, (await RunAsync(AgentMode.Manual, risk)).Prompts);
        Assert.Equal(1, (await RunAsync(AgentMode.SemiAuto, risk)).Prompts);
    }

    // The full contract between 02-AgentRisk.js (which emits these values) and the gate: every risk the
    // classifier can emit, in every mode. A new risk value must be added here and in the JS test.
    [Theory]
    [InlineData("outbound", AgentMode.Manual, 1)]
    [InlineData("outbound", AgentMode.SemiAuto, 1)]
    [InlineData("outbound", AgentMode.Auto, 1)]
    [InlineData("ask", AgentMode.Manual, 1)]
    [InlineData("ask", AgentMode.SemiAuto, 1)]
    [InlineData("ask", AgentMode.Auto, 1)]
    [InlineData("confirm", AgentMode.Manual, 1)]
    [InlineData("confirm", AgentMode.SemiAuto, 1)]
    [InlineData("confirm", AgentMode.Auto, 1)]
    [InlineData("save", AgentMode.Manual, 1)]
    [InlineData("save", AgentMode.SemiAuto, 1)]
    [InlineData("save", AgentMode.Auto, 0)]
    [InlineData("write", AgentMode.Manual, 1)]
    [InlineData("write", AgentMode.SemiAuto, 1)]
    [InlineData("write", AgentMode.Auto, 0)]
    [InlineData("report", AgentMode.Manual, 1)]
    [InlineData("report", AgentMode.SemiAuto, 1)]
    [InlineData("report", AgentMode.Auto, 1)]
    [InlineData("read", AgentMode.Manual, 0)]
    [InlineData("read", AgentMode.SemiAuto, 0)]
    [InlineData("read", AgentMode.Auto, 0)]
    public async Task EveryClassifierRisk_HasTheExpectedPromptInEveryMode(string risk, AgentMode mode, int expectedPrompts)
    {
        var (allowed, prompts) = await RunAsync(mode, risk);
        Assert.True(allowed);
        Assert.Equal(expectedPrompts, prompts);
    }

    [Theory]
    [InlineData(AgentMode.Manual)]
    [InlineData(AgentMode.Auto)]
    public async Task Read_NeverPrompts(AgentMode mode)
    {
        var (allowed, prompts) = await RunAsync(mode, "read");
        Assert.True(allowed);
        Assert.Equal(0, prompts);
    }
}
