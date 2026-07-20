#nullable enable

using System;
using NUnit.Framework;
using Weave.Binding;

namespace Weave.Tests
{
    public sealed class BindingContractTests
    {
        [Test]
        public void RebindingSlotDisconnectsPreviousSource()
        {
            using var source = new ObservableSnapshot<string>("harbor");
            using var replacement = new ObservableSnapshot<string>("workshop");
            using var scope = new BindingScope();
            var rendered = string.Empty;

            using var staleLease = scope.Bind(new BindingSlot("location.title"), source, value => rendered = value);
            using var currentLease = scope.Bind(new BindingSlot("location.title"), replacement, value => rendered = value);
            source.Publish("ignored");
            replacement.Publish("forge");

            Assert.That(rendered, Is.EqualTo("forge"));
        }

        [Test]
        public void DisposingScopeCancelsWorkAndDisconnectsBindings()
        {
            using var source = new ObservableSnapshot<string>("ready");
            var scope = new BindingScope();
            var lifetime = scope.Lifetime;
            var renderCount = 0;
            scope.Bind(new BindingSlot("status.text"), source, _ => renderCount++);

            scope.Dispose();
            source.Publish("ignored");

            Assert.That(lifetime.IsCancellationRequested, Is.True);
            Assert.That(renderCount, Is.EqualTo(1));
            Assert.That(scope.IsDisposed, Is.True);
        }

        [Test]
        public void RepeatedBindingLifetimeLeavesNoObserversConnected()
        {
            const int NavigationChurn = 256;
            using var source = new ObservableSnapshot<string>("ready");
            var renderCount = 0;

            for (var visit = 0; visit < NavigationChurn; visit++)
            {
                using var scope = new BindingScope();
                scope.Bind(new BindingSlot("status.text"), source, _ => renderCount++);
            }

            source.Publish("complete");
            Assert.That(renderCount, Is.EqualTo(NavigationChurn));
        }

        [Test]
        public void ObserverFailureDoesNotPreventOtherViewsFromUpdating()
        {
            using var source = new ObservableSnapshot<string>("ready");
            using var failing = source.Observe(_ => { }, publishCurrent: false);
            using var healthy = source.Observe(_ => { }, publishCurrent: false);
            var healthyUpdates = 0;
            failing.Dispose();
            using var throwing = source.Observe(_ => throw new InvalidOperationException("render failed"), publishCurrent: false);
            healthy.Dispose();
            using var active = source.Observe(_ => healthyUpdates++, publishCurrent: false);

            Assert.That(() => source.Publish("complete"), Throws.TypeOf<AggregateException>());
            Assert.That(healthyUpdates, Is.EqualTo(1));
        }
    }
}
