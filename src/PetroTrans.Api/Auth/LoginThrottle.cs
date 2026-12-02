using System.Collections.Concurrent;

namespace PetroTrans.Api.Auth;

/// <summary>
/// Slows down password guessing. After <see cref="MaxFailures"/> wrong passwords for one user name
/// inside <see cref="Window"/>, that name is locked for <see cref="LockFor"/>. Kept in memory on purpose:
/// it needs no database change, and a restart of the app simply clears it.
/// </summary>
public sealed class LoginThrottle
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(5);

    private sealed class State
    {
        public int Failures;
        public DateTime WindowStart;
        public DateTime? LockedUntil;
    }

    private readonly ConcurrentDictionary<string, State> _states = new();
    private readonly Func<DateTime> _now;

    public LoginThrottle() : this(() => DateTime.UtcNow)
    {
    }

    public LoginThrottle(Func<DateTime> now)
    {
        _now = now;
    }

    /// <summary>Minutes left on the lock, or 0 when the user name may try now.</summary>
    public int MinutesLocked(string? userName)
    {
        if (!_states.TryGetValue(Key(userName), out var state))
        {
            return 0;
        }

        lock (state)
        {
            var left = state.LockedUntil - _now();
            return left is { } span && span > TimeSpan.Zero ? (int)Math.Ceiling(span.TotalMinutes) : 0;
        }
    }

    public void RecordFailure(string? userName)
    {
        var now = _now();
        var state = _states.GetOrAdd(Key(userName), _ => new State { WindowStart = now });
        lock (state)
        {
            if (now - state.WindowStart > Window)
            {
                state.Failures = 0;
                state.WindowStart = now;
            }

            state.Failures++;
            if (state.Failures >= MaxFailures)
            {
                state.LockedUntil = now + LockFor;
                state.Failures = 0;
                state.WindowStart = now;
            }
        }
    }

    public void RecordSuccess(string? userName) => _states.TryRemove(Key(userName), out _);

    // Unknown names are counted too, so the lock never tells an attacker which names exist.
    // The key is capped so a flood of random names cannot grow the table without limit.
    private string Key(string? userName)
    {
        var key = (userName ?? string.Empty).Trim().ToUpperInvariant();
        if (key.Length > 64)
        {
            key = key[..64];
        }

        if (_states.Count > 1000 && !_states.ContainsKey(key))
        {
            return "*";
        }

        return key;
    }
}
