using System;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Desktop_Frames
{
    /// <summary>Bounds delivery work while allowing a burst of sensor alarms to drain independently.</summary>
    public sealed class MonitorActionQueue : IAsyncDisposable
    {
        private sealed record Work(Func<CancellationToken, Task> Action, CancellationToken Cancellation);
        private readonly Channel<Work> _queue;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task[] _workers;
        private readonly Action<Exception> _error;

        public MonitorActionQueue(Action<Exception> error, int capacity = 128, int concurrency = 4)
        {
            if (capacity < 1 || concurrency < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            _error = error;
            _queue = Channel.CreateBounded<Work>(new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.Wait });
            _workers = Enumerable.Range(0, concurrency).Select(_ => Task.Run(RunAsync)).ToArray();
        }

        public bool TryEnqueue(Func<CancellationToken, Task> action, CancellationToken cancellation) =>
            !cancellation.IsCancellationRequested && _queue.Writer.TryWrite(new Work(action, cancellation));

        private async Task RunAsync()
        {
            try
            {
                await foreach (var work in _queue.Reader.ReadAllAsync(_stop.Token))
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, work.Cancellation);
                    try { linked.Token.ThrowIfCancellationRequested(); await work.Action(linked.Token); }
                    catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
                    catch (Exception ex) { _error(ex); }
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        }

        public async ValueTask DisposeAsync()
        {
            _queue.Writer.TryComplete();
            await _stop.CancelAsync();
            await Task.WhenAll(_workers);
            _stop.Dispose();
        }
    }
}
