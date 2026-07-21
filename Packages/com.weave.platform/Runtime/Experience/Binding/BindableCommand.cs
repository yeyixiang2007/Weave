#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Binding
{
    public sealed class BindableCommand : IBindableCommand
    {
        private readonly object _gate = new object();
        private readonly Func<CancellationToken, Task> _execute;
        private readonly Func<bool> _canExecute;
        private readonly Dictionary<long, Action<bool>> _canExecuteObservers = new Dictionary<long, Action<bool>>();
        private readonly Dictionary<long, Action<bool>> _executingObservers = new Dictionary<long, Action<bool>>();
        private long _observerIdentity;
        private bool _canExecuteState;
        private bool _isExecuting;
        private bool _isDisposed;
        private CancellationTokenSource? _executionCancellation;
        private CommandExecutionResult _lastResult;

        public BindableCommand(Func<CancellationToken, Task> execute, Func<bool>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute ?? (() => true);
            _canExecuteState = EvaluateCanExecute();
            ExecutionPolicy = BindableCommandExecutionPolicy.RejectWhileExecuting;
        }

        public BindableCommand(Action execute, Func<bool>? canExecute = null)
            : this(CreateAsyncAction(execute), canExecute)
        {
        }

        public BindableCommandExecutionPolicy ExecutionPolicy { get; }

        public bool CanExecute
        {
            get
            {
                lock (_gate)
                {
                    return !_isDisposed && _canExecuteState;
                }
            }
        }

        public bool IsExecuting
        {
            get
            {
                lock (_gate)
                {
                    return _isExecuting;
                }
            }
        }

        public CommandExecutionResult LastResult
        {
            get
            {
                lock (_gate)
                {
                    return _lastResult;
                }
            }
        }

        public IDisposable ObserveCanExecute(Action<bool> observer, bool publishCurrent = true)
        {
            return Observe(_canExecuteObservers, observer, publishCurrent, CanExecute);
        }

        public IDisposable ObserveIsExecuting(Action<bool> observer, bool publishCurrent = true)
        {
            return Observe(_executingObservers, observer, publishCurrent, IsExecuting);
        }

        public void RefreshCanExecute()
        {
            Action<bool>[]? observers = null;
            bool value = false;
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                var next = EvaluateCanExecute();
                if (next == _canExecuteState)
                {
                    return;
                }

                _canExecuteState = next;
                value = _canExecuteState;
                observers = CopyObservers(_canExecuteObservers);
            }

            Notify(observers, value);
        }

        public async Task<CommandExecutionResult> ExecuteAsync(CancellationToken cancellationToken = default)
        {
            CancellationTokenSource? executionCancellation;
            Action<bool>[]? executingObservers;
            Action<bool>[]? canExecuteObservers;
            lock (_gate)
            {
                if (_isDisposed || !_canExecuteState || _isExecuting)
                {
                    return new CommandExecutionResult(CommandExecutionStatus.Rejected, null);
                }

                _isExecuting = true;
                executionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _executionCancellation = executionCancellation;
                executingObservers = CopyObservers(_executingObservers);
                canExecuteObservers = CopyObservers(_canExecuteObservers);
            }

            Notify(executingObservers, true);
            Notify(canExecuteObservers, false);

            CommandExecutionResult result;
            try
            {
                await _execute(executionCancellation.Token).ConfigureAwait(false);
                result = new CommandExecutionResult(CommandExecutionStatus.Succeeded, null);
            }
            catch (OperationCanceledException) when (executionCancellation.IsCancellationRequested)
            {
                result = new CommandExecutionResult(CommandExecutionStatus.Cancelled, null);
            }
            catch (Exception exception)
            {
                result = new CommandExecutionResult(CommandExecutionStatus.Faulted, exception);
            }

            Action<bool>[]? completionExecutingObservers;
            Action<bool>[]? completionCanExecuteObservers;
            bool nextCanExecute;
            lock (_gate)
            {
                if (ReferenceEquals(_executionCancellation, executionCancellation))
                {
                    _executionCancellation = null;
                }

                _isExecuting = false;
                _lastResult = result;
                _canExecuteState = !_isDisposed && EvaluateCanExecute();
                nextCanExecute = !_isDisposed && _canExecuteState;
                completionExecutingObservers = CopyObservers(_executingObservers);
                completionCanExecuteObservers = CopyObservers(_canExecuteObservers);
            }

            executionCancellation.Dispose();
            Notify(completionExecutingObservers, false);
            Notify(completionCanExecuteObservers, nextCanExecute);
            return result;
        }

        public void Cancel()
        {
            lock (_gate)
            {
                _executionCancellation?.Cancel();
            }
        }

        public void Dispose()
        {
            CancellationTokenSource? cancellation;
            Action<bool>[]? canExecuteObservers;
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                cancellation = _executionCancellation;
                _executionCancellation = null;
                canExecuteObservers = CopyObservers(_canExecuteObservers);
                _canExecuteObservers.Clear();
                _executingObservers.Clear();
            }

            cancellation?.Cancel();
            Notify(canExecuteObservers, false);
        }

        private static Func<CancellationToken, Task> CreateAsyncAction(Action execute)
        {
            if (execute == null)
            {
                throw new ArgumentNullException(nameof(execute));
            }

            return _ =>
            {
                execute();
                return Task.CompletedTask;
            };
        }

        private IDisposable Observe(
            Dictionary<long, Action<bool>> observers,
            Action<bool> observer,
            bool publishCurrent,
            bool current)
        {
            if (observer == null)
            {
                throw new ArgumentNullException(nameof(observer));
            }

            long identity;
            lock (_gate)
            {
                if (_isDisposed)
                {
                    throw new ObjectDisposedException(nameof(BindableCommand));
                }

                identity = ++_observerIdentity;
                observers.Add(identity, observer);
            }

            var subscription = new Subscription(this, observers, identity);
            if (!publishCurrent)
            {
                return subscription;
            }

            try
            {
                observer(current);
                return subscription;
            }
            catch
            {
                subscription.Dispose();
                throw;
            }
        }

        private bool EvaluateCanExecute()
        {
            try
            {
                return !_isExecuting && _canExecute();
            }
            catch
            {
                return false;
            }
        }

        private static Action<bool>[] CopyObservers(Dictionary<long, Action<bool>> observers)
        {
            var copy = new Action<bool>[observers.Count];
            observers.Values.CopyTo(copy, 0);
            return copy;
        }

        private static void Notify(Action<bool>[]? observers, bool value)
        {
            if (observers == null)
            {
                return;
            }

            foreach (var observer in observers)
            {
                try
                {
                    observer(value);
                }
                catch
                {
                    // Binding observers cannot invalidate a command invocation.
                }
            }
        }

        private void Remove(Dictionary<long, Action<bool>> observers, long identity)
        {
            lock (_gate)
            {
                observers.Remove(identity);
            }
        }

        private sealed class Subscription : IDisposable
        {
            private BindableCommand? _owner;
            private Dictionary<long, Action<bool>>? _observers;
            private readonly long _identity;

            public Subscription(BindableCommand owner, Dictionary<long, Action<bool>> observers, long identity)
            {
                _owner = owner;
                _observers = observers;
                _identity = identity;
            }

            public void Dispose()
            {
                var owner = Interlocked.Exchange(ref _owner, null);
                var observers = Interlocked.Exchange(ref _observers, null);
                if (owner != null && observers != null)
                {
                    owner.Remove(observers, _identity);
                }
            }
        }
    }
}
