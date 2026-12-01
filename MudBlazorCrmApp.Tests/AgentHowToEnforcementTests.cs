using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MudBlazorCrmApp.Services.Agent;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// A how-to question is answered from help. The model is only offered the how-to tools, but the system
/// prompt names every tool, so a model can still ask for click_action or go_to_page. The server refuses those
/// calls instead of passing them to the screen.
/// </summary>
public class AgentHowToEnforcementTests
{
    private static string Calls(params (string Id, string Name, string Args)[] calls) =>
        new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = null,
            ["tool_calls"] = new JsonArray(calls.Select(c => (JsonNode)new JsonObject
            {
                ["id"] = c.Id,
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = c.Name, ["arguments"] = c.Args }
            }).ToArray())
        }.ToJsonString();

    private static async Task<AgentStepResponseModel> StepAsync(string goal, string assistantReply, int callsSoFar = 0, OneShotProvider? provider = null)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var svc = new AgentService(
            provider ?? new OneShotProvider(assistantReply),
            new MemoryCacheRateLimiter(cache),
            [],
            Options.Create(new AgentOptions { Enabled = true }),
            NullLogger<AgentService>.Instance);
        var messages = AgentClientTranscriptHelper.BuildInitialMessages([], goal, "{}");
        return await svc.StepAsync(new AgentStepRequestModel { Messages = messages, ModelCallsSoFar = callsSoFar }, "howto-u1", CancellationToken.None);
    }

    [Fact]
    public async Task HowTo_ClickAction_IsRefusedOnTheServer_AndTheModelIsToldWhy()
    {
        var res = await StepAsync("How do I use the Pipeline Board?", Calls(("c1", "click_action", """{"id":"/pipeline"}""")));

        Assert.Null(res.Error);
        var refused = Assert.Single(res.ServerToolResults);
        using var doc = JsonDocument.Parse(refused);
        Assert.Equal("tool", doc.RootElement.GetProperty("role").GetString());
        Assert.Equal("c1", doc.RootElement.GetProperty("tool_call_id").GetString());
        var content = doc.RootElement.GetProperty("content").GetString()!;
        Assert.Contains("\"blocked\":true", content);
        Assert.Contains("click_action", content);
    }

    [Fact]
    public async Task HowTo_FinishNextToABlockedCall_StillFinishes_AndOnlyTheBlockedCallIsRefused()
    {
        var res = await StepAsync("How do I use the Pipeline Board?", Calls(
            ("c1", "go_to_page", """{"name":"Pipeline"}"""),
            ("c2", "finish", """{"summary":"Open the Pipeline page."}""")));

        var refused = Assert.Single(res.ServerToolResults);
        Assert.Contains("\"tool_call_id\":\"c1\"", refused);
        Assert.Contains("finish", res.Assistant);
    }

    [Fact]
    public async Task HowTo_AllowedTools_AreNotRefused()
    {
        var res = await StepAsync("How do I use the Pipeline Board?", Calls(("c1", "scan_menus", "{}"), ("c2", "finish", """{"summary":"x"}""")));

        Assert.Empty(res.ServerToolResults);
    }

    [Fact]
    public async Task AnActionTask_KeepsEveryTool()
    {
        var res = await StepAsync("Open the pipeline board", Calls(("c1", "go_to_page", """{"name":"Pipeline"}""")));

        Assert.Empty(res.ServerToolResults);
    }

    [Fact]
    public async Task HowTo_AskedForItsFinalAnswer_AfterTheHowToCallBudget_WithNoTools()
    {
        var plain = """{"role":"assistant","content":"Open the Pipeline page and drag a card."}""";

        var within = new OneShotProvider(plain);
        await StepAsync("How do I use the Pipeline Board?", plain, AgentServerGuard.HowToModelCallBudget - 2, within);
        Assert.NotNull(within.LastTools);

        var over = new OneShotProvider(plain);
        var res = await StepAsync("How do I use the Pipeline Board?", plain, AgentServerGuard.HowToModelCallBudget, over);
        Assert.Null(over.LastTools);
        Assert.Contains("Pipeline", res.Assistant);
    }

    [Fact]
    public async Task AnActionTask_IsNotCutShortByTheHowToBudget()
    {
        var plain = """{"role":"assistant","content":"Done."}""";
        var provider = new OneShotProvider(plain);

        await StepAsync("Open the pipeline board", plain, AgentServerGuard.HowToModelCallBudget + 2, provider);

        Assert.NotNull(provider.LastTools);
    }

    private sealed class OneShotProvider(string reply) : IAgentLlmProvider
    {
        public JsonElement[]? LastTools { get; private set; }
        public int Calls { get; private set; }

        public Task<LlmCallResult> CompleteAsync(IReadOnlyList<JsonObject> messages, JsonElement[]? tools, CancellationToken cancellationToken)
        {
            LastTools = tools;
            Calls++;
            return Task.FromResult(new LlmCallResult(reply, new AgentUsageModel { Calls = 1 }, null));
        }
    }
}