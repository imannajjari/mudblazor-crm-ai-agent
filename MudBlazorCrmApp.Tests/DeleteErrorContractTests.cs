using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MudBlazorCrmApp.Data;
using MudBlazorCrmApp.Shared;
using MudBlazorCrmApp.Shared.Blazor.Services;
using MudBlazorCrmApp.Shared.Blazor.Services.Agent;
using MudBlazorCrmApp.Shared.Models;
using Xunit;

namespace MudBlazorCrmApp.Tests;

/// <summary>
/// Contract tests for the structured delete-error chain (review M1, 2026-11-30):
/// the shared error codes, the DeleteGuard payload shape, the client code->caption mapping,
/// and the coupling between the AppText delete-block captions and the agent delete-blocker
/// regex in wwwroot/js/agent/03-AgentSnapshot.js (detectDeleteBlocker).
/// </summary>
public class DeleteErrorContractTests
{
    private static string ReadAgentJs(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "MudBlazorCrmApp.Shared.Blazor");
            if (Directory.Exists(candidate))
                return File.ReadAllText(Path.Combine(new[] { candidate, "wwwroot", "js" }.Concat(parts).ToArray()));
            dir = dir.Parent;
        }
        throw new FileNotFoundException("MudBlazorCrmApp.Shared.Blazor was not found walking up from " + AppContext.BaseDirectory);
    }

    /// <summary>
    /// The blocker pattern is read from the JS source itself, not mirrored by hand (review N4):
    /// a hand-copy is exactly the drift M1 was meant to close.
    /// </summary>
    private static Regex JsBlockerPattern()
    {
        var js = ReadAgentJs("agent", "03-AgentSnapshot.js");
        var m = Regex.Match(js, @"const blockerPattern = /(.+);");
        Assert.True(m.Success, "detectDeleteBlocker no longer declares 'const blockerPattern = /.../i;' in 03-AgentSnapshot.js");
        var literal = m.Groups[1].Value;
        Assert.True(literal.EndsWith("/i", StringComparison.Ordinal), "blockerPattern lost its /i flags: " + literal);
        return new Regex(literal[..^2], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    [Theory]
    [InlineData("UI_DELETE_HAS_DEPENDENTS")]
    [InlineData("UI_DELETE_FK_BLOCKED")]
    public void DeleteBlockerCaptions_MustMatchAgentSnapshotPattern(string key)
    {
        var pattern = JsBlockerPattern();
        var captions = AppText.AllCaptionsFor(key);
        Assert.NotEmpty(captions);
        foreach (var caption in captions)
            Assert.Matches(pattern, string.Format(caption, 3));
    }

    [Fact]
    public void FkInvalidReferenceCaption_MustNotTriggerTheDeleteBlocker()
    {
        var pattern = JsBlockerPattern();
        var captions = AppText.AllCaptionsFor("UI_FK_INVALID_REFERENCE");
        Assert.NotEmpty(captions);
        foreach (var caption in captions)
            Assert.DoesNotMatch(pattern, caption);
    }

    [Fact]
    public void CSharpDeleteBlockerPattern_AcceptsWhatTheJsPatternAccepts()
    {
        var js = JsBlockerPattern();
        // The C# copy in AgentSafetyState feeds ExtractBlockerText; it must agree with JS on the
        // captions the client actually renders.
        foreach (var key in new[] { "UI_DELETE_HAS_DEPENDENTS", "UI_DELETE_FK_BLOCKED" })
            foreach (var caption in AppText.AllCaptionsFor(key))
            {
                var rendered = string.Format(caption, 3);
                Assert.True(js.IsMatch(rendered), key + " en/fa caption drifted from the JS blocker regex");
                Assert.True(AgentSafetyState.IsDeleteBlockerText(rendered), key + " en/fa caption drifted from the C# blocker regex");
            }
    }

    // Enumerated by reflection: a new ApiErrorCodes constant without a case in DescribeApiError fails here.
    public static IEnumerable<object[]> AllApiErrorCodes() =>
        typeof(ApiErrorCodes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => new object[] { (string)f.GetRawConstantValue()! });

    [Theory]
    [MemberData(nameof(AllApiErrorCodes))]
    public void DescribeApiError_MapsEverySharedCodeToACaption(string code)
    {
        var body = "{\"code\":\"" + code + "\",\"count\":10}";
        var text = new AppText();
        text.SetLanguage("en");
        var described = AppService.DescribeApiError(body, text);
        // Every ApiErrorCodes entry must have a live case in the switch: the fallback would just
        // echo the JSON body back to the snackbar.
        Assert.DoesNotContain(code, described, StringComparison.Ordinal);
        Assert.DoesNotContain("{", described, StringComparison.Ordinal);
        Assert.NotEqual(body, described);
        Assert.False(string.IsNullOrWhiteSpace(described));
    }

    [Fact]
    public void DescribeApiError_NeverEchoesHtmlOrUnknownBodiesVerbatim()
    {
        var text = new AppText();
        text.SetLanguage("en");
        Assert.Equal(text["UI_SERVER_ERROR"], AppService.DescribeApiError("<html><body>500</body></html>", text));
        Assert.Equal(text["UI_SERVER_ERROR"], AppService.DescribeApiError("", text));
        // Unknown JSON keeps its own message rather than the raw payload.
        Assert.Equal("Something specific", AppService.DescribeApiError("{\"message\":\"Something specific\"}", text));
    }

    [Theory]
    [InlineData("SQLite Error 19: 'FOREIGN KEY constraint failed'.")]
    [InlineData("System.InvalidOperationException: boom\n   at Foo.Bar() in C:\\src\\Foo.cs:line 12")]
    [InlineData("{\"detail\":\"Microsoft.EntityFrameworkCore.DbUpdateException: An error occurred\"}")]
    [InlineData("{\"title\":\"x\",\"detail\":\"line1\\n   at Microsoft.AspNetCore.Mvc.Foo()\"}")]
    public void DescribeApiError_HidesExceptionDumpsFromTheSnackbarAndTheAgent(string body)
    {
        var text = new AppText();
        text.SetLanguage("en");
        Assert.Equal(text["UI_SERVER_ERROR"], AppService.DescribeApiError(body, text));
        Assert.Equal(text["UI_SERVER_ERROR"], AppService.DescribeApiError(new string('x', 400), text));
    }

    [Fact]
    public void DeleteBlockerFor_MatchesTheSameRecordOnly()
    {
        // Review N2: two-way Contains let "Acme" capture "Acme Corp", and a false hit sets
        // DeleteRefused which locks every remaining write in the task.
        var safety = new AgentSafetyState();
        safety.RememberDeleteBlocker("Acme Corp", "این رکورد 10 رکورد مرتبط دارد و قابل حذف نیست.");

        Assert.NotNull(safety.DeleteBlockerFor("Acme Corp"));
        Assert.NotNull(safety.DeleteBlockerFor("acme corp"));          // case-insensitive exact
        Assert.NotNull(safety.DeleteBlockerFor("Acme Corp Ltd"));      // remembered name as leading tokens
        Assert.Null(safety.DeleteBlockerFor("Globex"));                // different record
        Assert.Null(safety.DeleteBlockerFor("Corp"));                  // trailing word is not the record
        Assert.Null(safety.DeleteBlockerFor("Acme"));                  // a shorter name is a different record
        Assert.Null(safety.DeleteBlockerFor(null));

        // AgentSafetyState.Reset() (called by the dispatcher's per-task ResetSafety) clears it
        // (review N7: documented lifetime).
        safety.Reset();
        Assert.Null(safety.DeleteBlockerFor("Acme Corp"));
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
        Assert.DoesNotContain("Delete the related records", message, StringComparison.OrdinalIgnoreCase);

        var clean = new Customer { Name = "Ghost" };
        db.Customer.Add(clean);
        await db.SaveChangesAsync();
        Assert.Null(await guard.CustomerDependentsAsync(clean.Id!.Value));
    }
}
