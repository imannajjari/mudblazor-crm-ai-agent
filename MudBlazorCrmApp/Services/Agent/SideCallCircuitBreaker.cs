namespace MudBlazorCrmApp.Services.Agent;

/// <summary>
/// Stops optional model side calls (help keywords, help distillation) for a while after
/// repeated failures, so a down or throttled model server does not add its retry delays to
/// every how-to question. A success closes it again; the caller falls back to the local guide text.
/// </summary>
public sealed class SideCallCircuitBreaker(int failureThreshold = 3, TimeSpan? openFor = null, Func<DateTime>? utcNow = null)
{
    private readonly TimeSpan _openFor = openFor ?? TimeSpan.FromMinutes(2);
    private readonly Func<DateTime> _utcNow = utcNow ?? (() => DateTime.UtcNow);
    private readonly object _gate = new();
    private int _consecutiveFailures;
    private DateTime _openUntil = DateTime.MinValue;

    public bool IsOpen
    {
        get { lock (_gate) return _utcNow() < _openUntil; }
    }

    public void RecordSuccess()
    {
        lock (_gate)
        {
            _consecutiveFailures = 0;
            _openUntil = DateTime.MinValue;
        }
    }

    public void RecordFailure()
    {
        lock (_gate)
        {
            if (++_consecutiveFailures >= failureThreshold)
            {
                _openUntil = _utcNow() + _openFor;
                _consecutiveFailures = 0;
            }
        }
    }
}
