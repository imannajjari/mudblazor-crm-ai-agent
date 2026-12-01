using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;

namespace MudBlazorCrmApp.Services.Agent;

/// <summary>
/// Server-side tally of model calls and cost per agent task, so the per-task caps do not depend on the
/// counters the client sends. State is in memory (reset on restart, single instance), like the rate limiter.
/// A client that fakes a first step (or changes the goal text) starts a fresh tally: that is bounded by the daily step quota, not by this class.
/// </summary>
public sealed class AgentTaskBudgetTracker(IMemoryCache cache)
{
    private static readonly TimeSpan IdleExpiry = TimeSpan.FromMinutes(30);
    private static readonly object OpenGate = new();

    public sealed class Tally
    {
        private readonly object _gate = new();
        private int _calls;
        private decimal _cost;

        public (int Calls, decimal Cost) Read()
        {
            lock (_gate) return (_calls, _cost);
        }

        public void Add(int calls, decimal cost)
        {
            lock (_gate)
            {
                _calls += calls;
                _cost += cost;
            }
        }
    }

    /// <summary>The tally of the task this transcript belongs to. The first step of a task (no assistant reply after the goal message) starts a new tally.</summary>
    public Tally Open(string userKey, string? chatKey, IReadOnlyList<JsonObject> messages)
    {
        var goalIndex = LastGoalIndex(messages);
        var goalText = goalIndex >= 0 ? AgentServerGuard.ExtractGoalText(Content(messages[goalIndex])) : string.Empty;
        var key = $"agent:task:{userKey}:{chatKey}:{Hash(goalText)}";

        var continuing = goalIndex >= 0 && messages.Skip(goalIndex + 1).Any(m => Role(m) == "assistant");
        lock (OpenGate)
        {
            if (!continuing)
                cache.Remove(key);

            return cache.GetOrCreate(key, entry =>
            {
                entry.SlidingExpiration = IdleExpiry;
                return new Tally();
            })!;
        }
    }

    private static int LastGoalIndex(IReadOnlyList<JsonObject> messages)
    {
        for (var i = messages.Count - 1; i >= 0; i--)
            if (Role(messages[i]) == "user" && Content(messages[i]).StartsWith("Goal:", StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    private static string Role(JsonObject message) => message["role"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : string.Empty;

    private static string Content(JsonObject message) => message["content"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : string.Empty;

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
