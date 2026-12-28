#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Wino.Services.ByokAi;

public sealed class ByokRateLimiter
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan[] BackoffDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6)];

    private readonly Lock _gate = new();
    private readonly Queue<DateTimeOffset> _timestamps = new();
    private readonly Queue<TaskCompletionSource> _waiters = new();
    private int _inFlight;

    public async Task<T> ExecuteAsync<T>(
        int rpmLimit,
        int maxConcurrency,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var effectiveRpm = Math.Max(1, rpmLimit);
        var effectiveConcurrency = Math.Max(1, maxConcurrency);

        for (var attempt = 0; ; attempt++)
        {
            await AcquireConcurrencyAsync(effectiveConcurrency, cancellationToken).ConfigureAwait(false);
            var released = false;
            try
            {
                await WaitForRateWindowAsync(effectiveRpm, cancellationToken).ConfigureAwait(false);
                return await action(cancellationToken).ConfigureAwait(false);
            }
            catch (ByokRateLimitException ex) when (attempt < BackoffDelays.Length)
            {
                var delay = ex.RetryAfter is { } retry && retry > TimeSpan.Zero
                    ? TimeSpan.FromMilliseconds(Math.Clamp(retry.TotalMilliseconds, 1000, 30000))
                    : BackoffDelays[attempt];
                ReleaseConcurrency();
                released = true;
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (!released)
                    ReleaseConcurrency();
            }
        }
    }

    private async Task AcquireConcurrencyAsync(int maxConcurrency, CancellationToken cancellationToken)
    {
        TaskCompletionSource? waiter = null;
        lock (_gate)
        {
            if (_inFlight < maxConcurrency)
            {
                _inFlight++;
                return;
            }

            waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(waiter);
        }

        try
        {
            await waiter.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                if (!waiter.TrySetCanceled() && waiter.Task.IsCompletedSuccessfully)
                {
                    _inFlight = Math.Max(0, _inFlight - 1);
                    WakeNextLocked();
                }
            }

            throw;
        }
    }

    private void ReleaseConcurrency()
    {
        lock (_gate)
        {
            _inFlight = Math.Max(0, _inFlight - 1);
            WakeNextLocked();
        }
    }

    private void WakeNextLocked()
    {
        while (_waiters.TryDequeue(out var next))
        {
            if (next.TrySetResult())
            {
                _inFlight++;
                return;
            }
        }
    }

    private async Task WaitForRateWindowAsync(int rpmLimit, CancellationToken cancellationToken)
    {
        while (true)
        {
            TimeSpan wait;
            lock (_gate)
            {
                var now = DateTimeOffset.UtcNow;
                while (_timestamps.TryPeek(out var oldest) && now - oldest >= Window)
                    _timestamps.Dequeue();

                if (_timestamps.Count < rpmLimit)
                {
                    _timestamps.Enqueue(now);
                    return;
                }

                var nextSlot = _timestamps.Peek() + Window;
                wait = nextSlot - now;
                if (wait < TimeSpan.FromMilliseconds(50))
                    wait = TimeSpan.FromMilliseconds(50);
            }

            await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
        }
    }
}
