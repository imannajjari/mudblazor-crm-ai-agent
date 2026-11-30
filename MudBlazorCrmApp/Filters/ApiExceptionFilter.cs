using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MudBlazorCrmApp.Shared;

namespace MudBlazorCrmApp.Filters;

/// <summary>
/// Turns database constraint failures (SQLite Error 19 FOREIGN KEY, concurrency) into a
/// readable JSON 409 instead of the developer exception 500 page, so the client snackbar
/// and the agent page snapshot both carry a real message (user request 2026-11-30).
/// Runs as an MVC filter, i.e. before the developer exception page middleware, so it also
/// wins in Development. The full exception is still logged server-side.
/// </summary>
public class ApiExceptionFilter(ILogger<ApiExceptionFilter> logger) : IAsyncExceptionFilter
{
    public Task OnExceptionAsync(ExceptionContext context)
    {
        if (context.ExceptionHandled)
        {
            return Task.CompletedTask;
        }

        // SqliteErrorCode 19 is the FK violation; the message check is the provider-portable
        // fallback for when the inner exception has been wrapped by a different provider.
        var isForeignKey = context.Exception is DbUpdateException dbEx
            && (dbEx.InnerException is SqliteException { SqliteErrorCode: 19 }
                || dbEx.InnerException?.Message.Contains("FOREIGN KEY constraint", StringComparison.Ordinal) == true);

        if (isForeignKey)
        {
            logger.LogWarning(context.Exception, "A foreign key constraint blocked the request to {Path}", context.HttpContext.Request.Path);
            // Same constraint, two different user-facing meanings (review L3): a blocked DELETE
            // means "in use"; a blocked INSERT/UPDATE means "points at a missing parent".
            var isDelete = HttpMethods.IsDelete(context.HttpContext.Request.Method);
            context.Result = new ConflictObjectResult(new
            {
                code = isDelete ? ApiErrorCodes.FkConstraint : ApiErrorCodes.FkInvalidReference,
                message = isDelete
                    ? "This record is in use and cannot be deleted."
                    : "The record this entry points to was not found.",
            });
            context.ExceptionHandled = true;
        }
        else if (context.Exception is DbUpdateConcurrencyException)
        {
            logger.LogWarning(context.Exception, "A concurrency conflict blocked the request to {Path}", context.HttpContext.Request.Path);
            context.Result = new ConflictObjectResult(new
            {
                code = ApiErrorCodes.ConcurrencyConflict,
                message = "The record was changed by someone else. Reload and try again.",
            });
            context.ExceptionHandled = true;
        }

        return Task.CompletedTask;
    }
}
