namespace MudBlazorCrmApp.Shared;

/// <summary>
/// Single source of truth for the structured API error codes exchanged between the API side
/// (<c>DeleteGuard</c>, <c>ApiExceptionFilter</c>) and the Blazor client
/// (<c>AppService.DescribeApiError</c>). Adding a code here means adding a client mapping in
/// one place; the values cross the wire in the JSON "code" property.
/// </summary>
public static class ApiErrorCodes
{
    /// <summary>The record still references other records, so the delete was refused (guard policy, not an FK crash).</summary>
    public const string HasDependents = "has_dependents";

    /// <summary>A FOREIGN KEY constraint blocked a DELETE: the row is still in use.</summary>
    public const string FkConstraint = "fk_constraint";

    /// <summary>A FOREIGN KEY constraint blocked a create/update: the referenced parent does not exist.</summary>
    public const string FkInvalidReference = "fk_invalid_reference";

    /// <summary>The row changed underneath us (optimistic concurrency).</summary>
    public const string ConcurrencyConflict = "concurrency_conflict";
}
