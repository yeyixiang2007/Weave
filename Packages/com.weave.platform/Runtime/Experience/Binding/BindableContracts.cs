#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Binding
{
    public interface IReadOnlyBindable<T>
    {
        T Current { get; }

        long Version { get; }

        IDisposable Observe(Action<T> observer, bool publishCurrent = true);
    }

    public interface IBindable<T> : IReadOnlyBindable<T>
    {
        bool TrySet(T value);
    }

    public interface IReadOnlyBindableList<T>
    {
        IReadOnlyList<T> Snapshot { get; }

        long Version { get; }

        IDisposable Observe(Action<BindableListChange<T>> observer, bool publishCurrent = false);
    }

    public enum BindableListChangeKind
    {
        Add,
        Remove,
        Move,
        Replace,
        Reset,
    }

    public sealed class BindableListChange<T>
    {
        internal BindableListChange(
            BindableListChangeKind kind,
            int index,
            int oldIndex,
            T oldValue,
            T newValue,
            long version,
            IReadOnlyList<T>? snapshot)
        {
            Kind = kind;
            Index = index;
            OldIndex = oldIndex;
            OldValue = oldValue;
            NewValue = newValue;
            Version = version;
            Snapshot = snapshot;
        }

        public BindableListChangeKind Kind { get; }

        public int Index { get; }

        public int OldIndex { get; }

        public T OldValue { get; }

        public T NewValue { get; }

        public long Version { get; }

        // Reset carries a new immutable snapshot; incremental mutations do not.
        public IReadOnlyList<T>? Snapshot { get; }
    }

    public enum BindableCommandExecutionPolicy
    {
        RejectWhileExecuting,
    }

    public enum CommandExecutionStatus
    {
        None,
        Succeeded,
        Cancelled,
        Faulted,
        Rejected,
    }

    public readonly struct CommandExecutionResult
    {
        internal CommandExecutionResult(CommandExecutionStatus status, Exception? error)
        {
            Status = status;
            Error = error;
        }

        public CommandExecutionStatus Status { get; }

        public Exception? Error { get; }

        public bool IsSuccess => Status == CommandExecutionStatus.Succeeded;
    }

    public interface IBindableCommand : IDisposable
    {
        bool CanExecute { get; }

        bool IsExecuting { get; }

        CommandExecutionResult LastResult { get; }

        IDisposable ObserveCanExecute(Action<bool> observer, bool publishCurrent = true);

        IDisposable ObserveIsExecuting(Action<bool> observer, bool publishCurrent = true);

        Task<CommandExecutionResult> ExecuteAsync(CancellationToken cancellationToken = default);

        void RefreshCanExecute();

        void Cancel();
    }
}
