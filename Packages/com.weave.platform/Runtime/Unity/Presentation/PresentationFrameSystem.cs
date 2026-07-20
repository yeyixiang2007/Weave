#nullable enable

using System;
using Weave.Presentation;
using Weave.Unity.Adapter;

namespace Weave.Unity.Presentation
{
    public sealed class PresentationFrameSystem<TEvent, TCue> : IWeaveFrameSystem, IDisposable
    {
        private readonly ICommittedEventFeed<TEvent> _eventFeed;
        private readonly CommittedEventPresenter<TEvent, TCue> _presenter;
        private readonly IMainThreadDispatcher _mainThreadDispatcher;
        private bool _isDisposed;

        public PresentationFrameSystem(
            ICommittedEventFeed<TEvent> eventFeed,
            CommittedEventPresenter<TEvent, TCue> presenter,
            IMainThreadDispatcher mainThreadDispatcher)
        {
            _eventFeed = eventFeed ?? throw new ArgumentNullException(nameof(eventFeed));
            _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
        }

        public WeaveFramePhase Phase => WeaveFramePhase.Presentation;

        public PresentationDispatchReport? LastReport { get; private set; }

        public void Execute(WeaveFrameContext context)
        {
            if (_isDisposed)
            {
                return;
            }

            _mainThreadDispatcher.VerifyAccess();
            LastReport = _presenter.Present(_eventFeed.ReadCommittedEvents());
        }

        public void Dispose()
        {
            _mainThreadDispatcher.VerifyAccess();
            _isDisposed = true;
        }
    }

    public sealed class UnityPresentationCueSink<TCue> : IPresentationCueSink<TCue>, IDisposable
    {
        private readonly IMainThreadDispatcher _mainThreadDispatcher;
        private readonly Action<TCue> _consumer;
        private bool _isDisposed;

        public UnityPresentationCueSink(
            IMainThreadDispatcher mainThreadDispatcher,
            Action<TCue> consumer)
        {
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
            _consumer = consumer ?? throw new ArgumentNullException(nameof(consumer));
        }

        public void Present(TCue cue)
        {
            _mainThreadDispatcher.VerifyAccess();
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(UnityPresentationCueSink<TCue>));
            }

            _consumer(cue);
        }

        public void Dispose()
        {
            _mainThreadDispatcher.VerifyAccess();
            _isDisposed = true;
        }
    }
}
