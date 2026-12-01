using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using Xunit;

namespace MudBlazorCrmApp.Tests;

public class TextReplyDecisionTests
{
    private const string Unsaved = "Unsaved changes exist on the current form.";

    [Fact]
    public void ATextReply_WithNothingUnsaved_EndsTheTask()
    {
        Assert.Equal(TextReplyAction.Done, AgentClientTranscriptHelper.DecideTextReply("Here is how.", null, 0, 0));
    }

    [Fact]
    public void ATextReply_WhileTheFormIsUnsaved_IsSentBackTwice_ThenTheTaskEndsBlocked()
    {
        Assert.Equal(TextReplyAction.NudgeUnsaved, AgentClientTranscriptHelper.DecideTextReply("Done!", Unsaved, 0, 0));
        Assert.Equal(TextReplyAction.NudgeUnsaved, AgentClientTranscriptHelper.DecideTextReply("Done!", Unsaved, 0, 1));
        Assert.Equal(TextReplyAction.BlockedUnsaved, AgentClientTranscriptHelper.DecideTextReply("Done!", Unsaved, 0, 2));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyReply_IsRetriedTwice_ThenBlocked_AndNeverCountsAsUnsaved(string? reply)
    {
        Assert.Equal(TextReplyAction.RetryEmpty, AgentClientTranscriptHelper.DecideTextReply(reply, Unsaved, 0, 0));
        Assert.Equal(TextReplyAction.RetryEmpty, AgentClientTranscriptHelper.DecideTextReply(reply, null, 1, 0));
        Assert.Equal(TextReplyAction.BlockedEmpty, AgentClientTranscriptHelper.DecideTextReply(reply, null, 2, 0));
    }

    [Fact]
    public void TheStepLoop_UsesTheDecision_ForTheTextOnlyBranch()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "MudBlazorCrmApp.Shared.Blazor"))) dir = dir.Parent;
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "MudBlazorCrmApp.Shared.Blazor", "Services", "AgentClientService.cs"));

        Assert.Contains("AgentClientTranscriptHelper.DecideTextReply(textReply, unsavedErr, emptyRetries, finishRetries)", source);
        Assert.Contains("TextReplyAction.BlockedUnsaved", source);
        Assert.Contains("SerializeFinishBlockedNudge", source);
    }
}