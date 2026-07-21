#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.UI
{
    public enum UITransitionKind
    {
        Enter,
        Exit,
        Suspend,
        Resume
    }

    public enum UITransitionResult
    {
        Completed,
        ReducedMotion
    }

    public readonly struct UITransitionContext
    {
        public UITransitionContext(
            UIScreenKey screen,
            UIScreenPresentation presentation,
            UITransitionKind kind,
            bool reducedMotion = false)
        {
            Screen = screen;
            Presentation = presentation;
            Kind = kind;
            ReducedMotion = reducedMotion;
        }

        public UIScreenKey Screen { get; }

        public UIScreenPresentation Presentation { get; }

        public UITransitionKind Kind { get; }

        public bool ReducedMotion { get; }
    }

    public sealed class UIViewDiagnostic
    {
        public UIViewDiagnostic(UIScreenKey screen, UIScreenPresentation presentation, UIScreenLifecycle lifecycle, bool isDisposed)
        {
            Screen = screen;
            Presentation = presentation;
            Lifecycle = lifecycle;
            IsDisposed = isDisposed;
        }

        public UIScreenKey Screen { get; }

        public UIScreenPresentation Presentation { get; }

        public UIScreenLifecycle Lifecycle { get; }

        public bool IsDisposed { get; }
    }

    public sealed class UITransitionDiagnostic
    {
        public UITransitionDiagnostic(UIScreenKey screen, UITransitionKind kind, bool isRunning, bool wasCancelled, Error? error)
        {
            Screen = screen;
            Kind = kind;
            IsRunning = isRunning;
            WasCancelled = wasCancelled;
            Error = error;
        }

        public UIScreenKey Screen { get; }

        public UITransitionKind Kind { get; }

        public bool IsRunning { get; }

        public bool WasCancelled { get; }

        public Error? Error { get; }
    }

    public interface IUIViewHandle : IDisposable
    {
        UIScreenKey Screen { get; }

        UIViewDiagnostic Diagnostics { get; }

        void SetInputBlocked(bool isBlocked);

        void RememberFocus();

        void RestoreFocus();
    }

    public interface IUIViewFactory
    {
        Task<Result<IUIViewHandle>> CreateAsync(
            UIScreenRequest request,
            ContentId contentId,
            UIScreenScope scope,
            CancellationToken cancellationToken);
    }

    public interface IUITransitionDriver
    {
        Task<Result<UITransitionResult>> RunAsync(
            IUIViewHandle view,
            UITransitionContext context,
            CancellationToken cancellationToken);
    }

    public sealed class UIViewDiagnostics
    {
        public UIViewDiagnostics(
            IReadOnlyList<UIViewDiagnostic> views,
            IReadOnlyList<UITransitionDiagnostic> transitions,
            int activeScopes,
            int activeBindings,
            int activeHandles,
            int discardedLateResults,
            Error? lastError)
        {
            Views = views ?? throw new ArgumentNullException(nameof(views));
            Transitions = transitions ?? throw new ArgumentNullException(nameof(transitions));
            ActiveScopes = activeScopes;
            ActiveBindings = activeBindings;
            ActiveHandles = activeHandles;
            DiscardedLateResults = discardedLateResults;
            LastError = lastError;
        }

        public IReadOnlyList<UIViewDiagnostic> Views { get; }

        public IReadOnlyList<UITransitionDiagnostic> Transitions { get; }

        public int ActiveScopes { get; }

        public int ActiveBindings { get; }

        public int ActiveHandles { get; }

        public int DiscardedLateResults { get; }

        public Error? LastError { get; }
    }
}
