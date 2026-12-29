using System.Collections.Concurrent;

namespace DuplicateFileFinder.Services;

/// <summary>
/// A small pool of dedicated STA threads. WPF imaging classes are happiest on STA threads, so
/// photos are decoded and thumbnails created here instead of on the regular thread pool.
/// </summary>
public sealed class StaWorkPool : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread[] _threads;
    private bool _disposed;

    public StaWorkPool(int threadCount, string namePrefix)
    {
        threadCount = Math.Max(1, threadCount);
        _threads = new Thread[threadCount];
        for (int i = 0; i < threadCount; i++)
        {
            var thread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = $"{namePrefix}-{i + 1}"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            _threads[i] = thread;
        }
    }

    private void WorkerLoop()
    {
        foreach (Action work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch
            {
                // Each work item reports its own errors through its TaskCompletionSource.
            }
        }
    }

    public Task<T> RunAsync<T>(Func<T> function)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Add(() =>
        {
            try
            {
                tcs.TrySetResult(function());
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    public Task RunAsync(Action action)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Add(() =>
        {
            try
            {
                action();
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    private void Add(Action work)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(StaWorkPool));
        _queue.Add(work);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _queue.CompleteAdding();
    }
}
