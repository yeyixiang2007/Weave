#nullable enable

using System;
using System.Threading;

namespace Weave.Messaging
{
    public sealed class SubscriptionToken : IDisposable
    {
        private Action? _release;

        public SubscriptionToken(Action release)
        {
            _release = release ?? throw new ArgumentNullException(nameof(release));
        }

        public bool IsDisposed => Volatile.Read(ref _release) == null;

        public void Dispose()
        {
            Interlocked.Exchange(ref _release, null)?.Invoke();
        }
    }
}
