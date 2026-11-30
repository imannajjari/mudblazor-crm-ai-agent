using Microsoft.EntityFrameworkCore;
using MudBlazorCrmApp.Shared;

namespace MudBlazorCrmApp.Data;

/// <summary>
/// Business-level delete guard: counts the records that still reference a principal row and
/// turns "this DELETE would silently unlink (or hit the FK)" into a readable 409 payload
/// instead of a 500 stack page (user request 2026-11-30). The Blazor snackbar localizes the
/// code and the agent reads the message from the page snapshot.
///
/// Policy note (review H1, 2026-11-30): every Customer relationship in the schema is
/// DeleteBehavior.SetNull, so the DATABASE would happily unlink Sales, Support cases, etc.
/// The guard — not the FK — is what refuses the delete, on purpose: silently orphaning a
/// customer's sales and support history is unacceptable, and mass-deleting those records is
/// not offered as an automatic remedy either. The message reports the blockers; the user
/// decides what to do about them.
///
/// Scope (review M3): only Customer is guarded today. Deleting Contact/Lead/Product/... still
/// succeeds via SET NULL unlinking, and ApiExceptionFilter is the safety net should any FK
/// constraint ever fire. Extending the guard to the other principals means adding one method
/// per entity (or a per-entity policy table) — deliberately not done in this PR.
/// </summary>
public sealed class DeleteGuard(ApplicationDbContext ctx)
{
    public async Task<object?> CustomerDependentsAsync(long key)
    {
        // Seven local COUNT round-trips on SQLite are negligible here; keeping them separate
        // keeps each category debuggable. The guard->DELETE pair is not atomic: a dependent created
        // between the two is not blocked (a soft delete leaves it pointing at a hidden Customer and
        // every principal FK is SET NULL, so no constraint fires). ApiExceptionFilter only translates
        // constraint failures that do occur (e.g. a hard delete of another entity).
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
            code = ApiErrorCodes.HasDependents,
            count = total,
            dependents = counts,
            // Report the blockers; never advise mass-deleting sales/support cases as the remedy (review H1).
            message = $"This record has related records ({summary}) and cannot be deleted.",
        };
    }
}
