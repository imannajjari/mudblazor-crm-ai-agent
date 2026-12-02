using Microsoft.Extensions.Options;
using MudBlazorCrmApp.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public sealed class AgentModelPriceTests
{
    private static readonly AgentOptions Fallback = new() { InputPricePerMillionTokensUsd = 7m, OutputPricePerMillionTokensUsd = 9m };

    [Theory]
    [InlineData("gpt-4o-mini-2024-07-18", 0.15, 0.60)]
    [InlineData("gpt-4o", 2.50, 10.00)]
    [InlineData("GPT-4.1-MINI", 0.40, 1.60)]
    [InlineData("gpt-4.1", 2.00, 8.00)]
    [InlineData("claude-sonnet-4-20250514", 3.00, 15.00)]
    [InlineData("gemini-2.5-flash", 0.15, 0.60)]
    public void KnownModel_UsesTheStaticTable_MostSpecificPrefixFirst(string model, double input, double output)
    {
        var rates = AgentModelPrice.Resolve(model, Fallback);

        Assert.Equal((decimal)input, rates.InputPerMillion);
        Assert.Equal((decimal)output, rates.OutputPerMillion);
    }

    [Theory]
    [InlineData("local-coder")]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownModel_UsesTheConfiguredFallbackPrice_NotATablePrice(string? model)
    {
        var rates = AgentModelPrice.Resolve(model, Fallback);

        Assert.Equal(7m, rates.InputPerMillion);
        Assert.Equal(9m, rates.OutputPerMillion);
        Assert.Equal(1.75m, rates.CachedInputPerMillion);
    }

    [Fact]
    public void CacheWritePrice_FallsBackToTheInputRate_WhenTheTableHasNoSeparateFee()
    {
        Assert.Equal(0.15m, AgentModelPrice.Resolve("gpt-4o-mini", Fallback).EffectiveCacheWritePerMillion);
        Assert.Equal(3.75m, AgentModelPrice.Resolve("claude-sonnet-4", Fallback).EffectiveCacheWritePerMillion);
    }
}
