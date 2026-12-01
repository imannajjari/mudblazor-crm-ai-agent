using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazorCrmApp.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public sealed class SideCallCircuitBreakerTests
{
    [Fact]
    public void Opens_AfterTheThreshold_AndClosesAfterTheWindowOrASuccess()
    {
        var now = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var breaker = new SideCallCircuitBreaker(3, TimeSpan.FromMinutes(2), () => now);

        breaker.RecordFailure();
        breaker.RecordFailure();
        Assert.False(breaker.IsOpen);

        breaker.RecordFailure();
        Assert.True(breaker.IsOpen);

        now = now.AddMinutes(2).AddSeconds(1);
        Assert.False(breaker.IsOpen);

        breaker.RecordFailure();
        breaker.RecordFailure();
        breaker.RecordSuccess();
        breaker.RecordFailure();
        Assert.False(breaker.IsOpen);
    }

    [Fact]
    public void ResolvesFromTheContainerWithItsDefaults()
    {
        using var sp = new ServiceCollection().AddSingleton<SideCallCircuitBreaker>().BuildServiceProvider();

        Assert.False(sp.GetRequiredService<SideCallCircuitBreaker>().IsOpen);
    }

    [Fact]
    public async Task HelpAdvisor_StopsCallingTheModel_WhileTheBreakerIsOpen_AndStillAnswersFromTheGuide()
    {
        var provider = new FailingProvider();
        var catalog = new Catalog();
        var breaker = new SideCallCircuitBreaker(2, TimeSpan.FromMinutes(5));
        var advisor = new AgentHelpLlmAdvisor(provider, catalog, NullLogger<AgentHelpLlmAdvisor>.Instance, null, breaker);

        var (first, _) = await advisor.BuildAutoHelpContextAsync("Goal: How do I add a customer?", CancellationToken.None);
        Assert.Equal("Guide text.", first);
        Assert.Equal(2, provider.Calls);
        Assert.True(breaker.IsOpen);

        var (second, usage) = await advisor.BuildAutoHelpContextAsync("Goal: How do I add a customer?", CancellationToken.None);
        Assert.Equal("Guide text.", second);
        Assert.Equal(2, provider.Calls);
        Assert.Equal(0, usage.Calls);
    }

    private sealed class FailingProvider : IAgentLlmProvider
    {
        public int Calls { get; private set; }

        public Task<LlmCallResult> CompleteAsync(IReadOnlyList<JsonObject> messages, System.Text.Json.JsonElement[]? tools, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new LlmCallResult(null, new AgentUsageModel { Calls = 1 }, "model server down"));
        }
    }

    private sealed class Catalog : IAgentHelpCatalog
    {
        public List<HelpSearchHit> Search(string query, int maxResults = 3) => [new HelpSearchHit("Customer Guide", "Guide text.", 3)];
        public HelpSearchHit? GetPage(string titleQuery) => null;
    }
}