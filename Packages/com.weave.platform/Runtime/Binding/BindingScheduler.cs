#nullable enable

using System;
using System.Threading;

namespace Weave.Binding
{
    public interface IBindingScheduler
    {
        IDisposable Schedule(BindingSlot slot, Action callback, CancellationToken cancellationToken = default);
    }

    public sealed class ImmediateBindingScheduler : IBindingScheduler
    {
        public static readonly ImmediateBindingScheduler Instance = new ImmediateBindingScheduler();

        public IDisposable Schedule(BindingSlot slot, Action callback, CancellationToken cancellationToken = default)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (!cancellationToken.IsCancellationRequested)
            {
                callback();
            }

            return EmptyLease.Instance;
        }

        private sealed class EmptyLease : IDisposable
        {
            public static readonly EmptyLease Instance = new EmptyLease();

            public void Dispose()
            {
            }
        }
    }
}
