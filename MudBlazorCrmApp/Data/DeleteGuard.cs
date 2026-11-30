using Microsoft.EntityFrameworkCore;

namespace MudBlazorCrmApp.Data;

/// <summary>
/// Turns "this row is referenced, the DELETE will hit a FOREIGN KEY constraint" into a
/// readable 409 payload instead of a 500 stack page (user request 2026-11-30): the Blazor
/// snackbar shows a localized message and the agent reads it from the page snapshot.
/// The response body is machine-readable: code + per-entity counts.
/// </summary>
public static class DeleteGuard
{
    public static async Task<object?> CustomerDependentsAsync(ApplicationDbContext ctx, long key)
    {
        var counts = new Dictionary<string, int>
        {
            ["activities"] = await ctx.Activity.CountAsync(x => x.CustomerId == key),
            ["contacts"] = await ctx.Contact.CountAsync(x => x.CustomerId == key),
            ["opportunities"] = await ctx.Opportunity.CountAsync(x => x.CustomerId == key),
            ["sales"] = await ctx.Sale.CountAsync(x => x.CustomerId == key),
            ["supportCases"] = await ctx.SupportCase.CountAsync(x => x.CustomerId == key),
            ["communications"] = await ctx.Communication.CountAsync(x => x.CustomerId == key),
            ["convertedLeads"] = await ctx.Lead.CountAsync(x => x.ConvertedToCustomerId == key),
        };

        var total = counts.Values.Sum();
        if (total == 0)
        {
            return null;
        }

        var summary = string.Join(", ", counts.Where(kv => kv.Value > 0).Select(kv => $"{kv.Value} {kv.Key}"));
        return new
        {
            code = "has_dependents",
            count = total,
            dependents = counts,
            message = $"This record has related records ({summary}) and cannot be deleted. Delete the related records first.",
        };
    }
}
