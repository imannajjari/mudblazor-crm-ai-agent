using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MudBlazorCrmApp.Data;
using MudBlazorCrmApp.Shared;
using MudBlazorCrmApp.Shared.Blazor.Services;
using MudBlazorCrmApp.Shared.Models;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// Contract tests for the structured delete-error chain (review M1, 2026-11-30):
/// the shared error codes, the DeleteGuard payload shape, and the coupling between the
/// AppText delete-block captions and the agent delete-blocker regex in
/// wwwroot/js/agent/03-AgentSnapshot.js (detectDeleteBlocker).
/// </summary>
public class DeleteErrorContractTests
{
    // Mirror of the JS pattern; if either side changes, this test must change with it.
    private static readonly Regex BlockerPattern = new(
        @"(in use|cannot delete|cannot be deleted|referenced by|has related|در حال استفاده|قابل حذف نیست|امکان حذف)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Theory]
    [InlineData("UI_DELETE_HAS_DEPENDENTS")]
    [InlineData("UI_DELETE_FK_BLOCKED")]
    public void DeleteBlockerCaptions_MustMatchAgentSnapshotPattern(string key)
    {
        var captions = AppText.AllCaptionsFor(key);
        Assert.NotEmpty(captions);
        foreach (var caption in captions)
            Assert.Matches(BlockerPattern, string.Format(caption, 3));
    }

    [Fact]
    public void FkInvalidReferenceCaption_MustNotTriggerTheDeleteBlocker()
    {
        var captions = AppText.AllCaptionsFor("UI_FK_INVALID_REFERENCE");
        Assert.NotEmpty(captions);
        foreach (var caption in captions)
            Assert.DoesNotMatch(BlockerPattern, caption);
    }

    [Fact]
    public async Task CustomerDependents_ReturnsSharedCodeCounts_AndCleanCustomerPasses()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var customer = new Customer { Name = "Acme" };
        db.Customer.Add(customer);
        await db.SaveChangesAsync();
        db.Activity.Add(new Activity { Subject = "kickoff call", CustomerId = customer.Id });
        await db.SaveChangesAsync();

        var guard = new DeleteGuard(db);
        var payload = await guard.CustomerDependentsAsync(customer.Id!.Value);
        Assert.NotNull(payload);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(payload));
        Assert.Equal(ApiErrorCodes.HasDependents, doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("count").GetInt32());
        var message = doc.RootElement.GetProperty("message").GetString() ?? string.Empty;
        Assert.Contains("1 activities", message);
        // Review H1: the payload must never advise mass-deleting the related records.
        Assert.DoesNotContain("Delete the related records", message, System.StringComparison.OrdinalIgnoreCase);

        var clean = new Customer { Name = "Ghost" };
        db.Customer.Add(clean);
        await db.SaveChangesAsync();
        Assert.Null(await guard.CustomerDependentsAsync(clean.Id!.Value));
    }
}
