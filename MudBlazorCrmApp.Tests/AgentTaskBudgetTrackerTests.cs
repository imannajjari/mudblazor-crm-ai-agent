using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MudBlazorCrmApp.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public sealed class AgentTaskBudgetTrackerTests
{
    private const string Goal = """{"role":"user","content":"Goal: add customer X\nDate: 2026-12-01\nCurrent screen snapshot:\n{}"}""";
    private const string Reply = """{"role":"assistant","content":"working"}""";

    private static List<JsonObject> Parse(params string[] messages) =>
        messages.Select(m => JsonNode.Parse(m)!.AsObject()).ToList();

    private static AgentTaskBudgetTracker NewTracker() => new(new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public void ContinuingStep_SeesTheTallyOfEarlierSteps()
    {
        var tracker = NewTracker();
        tracker.Open("u1", "chat", Parse(Goal)).Add(3, 0.10m);

        var (calls, cost) = tracker.Open("u1", "chat", Parse(Goal, Reply)).Read();

        Assert.Equal(3, calls);
        Assert.Equal(0.10m, cost);
    }

    [Fact]
    public void FirstStepOfATask_StartsANewTally()
    {
        var tracker = NewTracker();
        tracker.Open("u1", "chat", Parse(Goal)).Add(9, 0.50m);

        var (calls, cost) = tracker.Open("u1", "chat", Parse(Goal)).Read();

        Assert.Equal(0, calls);
        Assert.Equal(0m, cost);
    }

    [Fact]
    public void TalliesAreSeparatePerUser()
    {
        var tracker = NewTracker();
        tracker.Open("u1", "chat", Parse(Goal)).Add(5, 0m);

        Assert.Equal(0, tracker.Open("u2", "chat", Parse(Goal, Reply)).Read().Calls);
    }

    [Fact]
    public async Task ClientSendingZeroCounters_CannotAvoidTheServerCap()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var tracker = new AgentTaskBudgetTracker(cache);
        tracker.Open("u1", "chat", Parse(Goal)).Add(40, 0m);
        var provider = new RecordingProvider();
        var service = new AgentService(
            provider,
            new MemoryCacheRateLimiter(cache),
            [],
            Options.Create(new AgentOptions { Enabled = true, MaxTaskModelCalls = 40 }),
            NullLogger<AgentService>.Instance,
            memoryCache: cache,
            taskBudget: tracker);

        var res = await service.StepAsync(new AgentStepRequestModel
        {
            ChatKey = "chat",
            Messages = [Goal, Reply],
            ModelCallsSoFar = 0,
            CostSoFarUsd = 0m
        }, "u1", CancellationToken.None);

        Assert.Null(res.Error);
        Assert.Null(provider.LastTools);
    }

    [Fact]
    public async Task ClientSendingZeroCost_CannotAvoidTheServerCostCap()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var tracker = new AgentTaskBudgetTracker(cache);
        tracker.Open("u1", "chat", Parse(Goal)).Add(2, 0.90m);
        var provider = new RecordingProvider();
        var service = new AgentService(
            provider,
            new MemoryCacheRateLimiter(cache),
            [],
            Options.Create(new AgentOptions { Enabled = true, MaxTaskCostUsd = 0.80m }),
            NullLogger<AgentService>.Instance,
            memoryCache: cache,
            taskBudget: tracker);

        var res = await service.StepAsync(new AgentStepRequestModel { ChatKey = "chat", Messages = [Goal, Reply] }, "u1", CancellationToken.None);

        Assert.Null(res.Error);
        Assert.Null(provider.LastTools);
    }

    [Fact]
    public async Task StepUsage_IsAddedToTheServerTally()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var tracker = new AgentTaskBudgetTracker(cache);
        var service = new AgentService(
            new RecordingProvider(),
            new MemoryCacheRateLimiter(cache),
            [],
            Options.Create(new AgentOptions { Enabled = true }),
            NullLogger<AgentService>.Instance,
            memoryCache: cache,
            taskBudget: tracker);

        await service.StepAsync(new AgentStepRequestModel { ChatKey = "chat", Messages = [Goal] }, "u1", CancellationToken.None);

        Assert.Equal(1, tracker.Open("u1", "chat", Parse(Goal, Reply)).Read().Calls);
    }

    private sealed class RecordingProvider : IAgentLlmProvider
    {
        public JsonElement[]? LastTools { get; private set; }

        public Task<LlmCallResult> CompleteAsync(IReadOnlyList<JsonObject> messages, JsonElement[]? tools, CancellationToken cancellationToken)
        {
            LastTools = tools;
            return Task.FromResult(new LlmCallResult("""{"role":"assistant","content":"final summary"}""", new AgentUsageModel { Calls = 1 }, null));
        }
    }
}