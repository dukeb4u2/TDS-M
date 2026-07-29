using System.Diagnostics;

namespace TDSMacroStudio;

public sealed class PauseController
{
    private readonly object _gate = new();
    private bool _isPaused;
    private TaskCompletionSource _resume =
        CompletedSource();

    public bool IsPaused
    {
        get
        {
            lock (_gate) return _isPaused;
        }
    }

    public bool Pause()
    {
        lock (_gate)
        {
            if (_isPaused) return false;
            _isPaused = true;
            _resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return true;
        }
    }

    public bool Resume()
    {
        TaskCompletionSource? resume;
        lock (_gate)
        {
            if (!_isPaused) return false;
            _isPaused = false;
            resume = _resume;
            _resume = CompletedSource();
        }
        resume.TrySetResult();
        return true;
    }

    public async Task WaitIfPausedAsync(CancellationToken cancellation)
    {
        Task wait;
        lock (_gate) wait = _isPaused ? _resume.Task : Task.CompletedTask;
        await wait.WaitAsync(cancellation);
    }

    public async Task DelayAsync(int milliseconds, CancellationToken cancellation)
    {
        var remaining = Math.Max(0, milliseconds);
        while (remaining > 0)
        {
            await WaitIfPausedAsync(cancellation);
            var slice = Math.Min(remaining, 100);
            var clock = Stopwatch.StartNew();
            await Task.Delay(slice, cancellation);
            if (!IsPaused)
                remaining -= Math.Min(slice, (int)clock.ElapsedMilliseconds);
        }
    }

    private static TaskCompletionSource CompletedSource()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }
}
