#nullable enable

using System;
using System.Threading;

namespace Weave.Accessibility
{
    public sealed class InlineAccessibilityEventDispatcher : IAccessibilityEventDispatcher
    {
        public static InlineAccessibilityEventDispatcher Instance { get; } = new InlineAccessibilityEventDispatcher();

        private InlineAccessibilityEventDispatcher() { }

        public void Dispatch(Action notification)
        {
            if (notification == null) throw new ArgumentNullException(nameof(notification));
            notification();
        }
    }

    public sealed class SynchronizationContextAccessibilityEventDispatcher : IAccessibilityEventDispatcher
    {
        private readonly SynchronizationContext _context;

        public SynchronizationContextAccessibilityEventDispatcher(SynchronizationContext context) =>
            _context = context ?? throw new ArgumentNullException(nameof(context));

        public void Dispatch(Action notification)
        {
            if (notification == null) throw new ArgumentNullException(nameof(notification));
            if (ReferenceEquals(SynchronizationContext.Current, _context))
            {
                notification();
                return;
            }

            _context.Post(InvokeNotification, notification);
        }

        private static void InvokeNotification(object? state) => ((Action)state!).Invoke();
    }
}
