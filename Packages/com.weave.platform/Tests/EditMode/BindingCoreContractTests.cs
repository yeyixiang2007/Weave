#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Binding;

namespace Weave.Tests
{
    public sealed class BindingCoreContractTests
    {
        [Test]
        public void PropertyPublishesInitialValueAndSuppressesEqualWrites()
        {
            using var property = new BindableProperty<string>("Harbor", StringComparer.OrdinalIgnoreCase);
            var received = new List<string>();
            using var subscription = property.Observe(received.Add);

            Assert.That(property.TrySet("harbor"), Is.False);
            Assert.That(property.TrySet("Workshop"), Is.True);

            Assert.That(received, Is.EqualTo(new[] { "Harbor", "Workshop" }));
            Assert.That(property.Version, Is.EqualTo(1));
        }

        [Test]
        public void PropertyIsolatesObserverFailuresAndSerializesReentrantWrites()
        {
            using var property = new BindableProperty<int>(0);
            var received = new List<string>();
            using var first = property.Observe(value =>
            {
                received.Add($"first:{value}");
                if (value == 1)
                {
                    property.TrySet(2);
                }
            }, publishCurrent: false);
            using var broken = property.Observe(_ => throw new InvalidOperationException("render failure"), publishCurrent: false);
            using var second = property.Observe(value => received.Add($"second:{value}"), publishCurrent: false);

            Assert.That(() => property.TrySet(1), Throws.TypeOf<AggregateException>());
            Assert.That(received, Is.EqualTo(new[] { "first:1", "second:1", "first:2", "second:2" }));
            Assert.That(property.Current, Is.EqualTo(2));
        }

        [Test]
        public void PropertyRejectsUseAfterDisposeAndSubscriptionsAreIdempotent()
        {
            var property = new BindableProperty<string>("ready");
            var subscription = property.Observe(_ => { }, publishCurrent: false);
            subscription.Dispose();
            subscription.Dispose();
            property.Dispose();
            property.Dispose();

            Assert.That(() => property.TrySet("done"), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => property.Observe(_ => { }), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _ = property.Current, Throws.TypeOf<ObjectDisposedException>());
        }

        [Test]
        public void ListPublishesTypedIncrementalChangesAndImmutableSnapshots()
        {
            using var list = new BindableList<string>(new[] { "A", "B" });
            var changes = new List<BindableListChange<string>>();
            using var subscription = list.Observe(changes.Add);

            list.Add("C");
            list.Move(2, 1);
            var replaced = list.Replace(0, "D");
            var removed = list.RemoveAt(2);
            list.Reset(new[] { "E", "F" });

            Assert.That(replaced, Is.EqualTo("A"));
            Assert.That(removed, Is.EqualTo("B"));
            Assert.That(changes.ConvertAll(change => change.Kind), Is.EqualTo(new[]
            {
                BindableListChangeKind.Add,
                BindableListChangeKind.Move,
                BindableListChangeKind.Replace,
                BindableListChangeKind.Remove,
                BindableListChangeKind.Reset,
            }));
            Assert.That(changes[0].Index, Is.EqualTo(2));
            Assert.That(changes[1].OldIndex, Is.EqualTo(2));
            Assert.That(changes[1].Index, Is.EqualTo(1));
            Assert.That(changes[2].OldValue, Is.EqualTo("A"));
            Assert.That(changes[2].NewValue, Is.EqualTo("D"));
            Assert.That(changes[4].Snapshot, Is.EqualTo(new[] { "E", "F" }));
            Assert.That(list.Snapshot, Is.EqualTo(new[] { "E", "F" }));
            Assert.That(list.Version, Is.EqualTo(5));
        }

        [Test]
        public void ListRejectsInvalidIndicesAndContinuesAfterObserverFailure()
        {
            using var list = new BindableList<int>(new[] { 1 });
            var updates = 0;
            using var broken = list.Observe(_ => throw new InvalidOperationException("row failure"));
            using var healthy = list.Observe(_ => updates++);

            Assert.That(() => list.Move(1, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => list.Add(2), Throws.TypeOf<AggregateException>());
            Assert.That(updates, Is.EqualTo(1));
            Assert.That(list.Snapshot, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void CommandTracksEligibilityExecutionCancellationAndFailure()
        {
            var allowed = false;
            var invocations = 0;
            using var command = new BindableCommand(
                async token =>
                {
                    invocations++;
                    await Task.Delay(Timeout.Infinite, token);
                },
                () => allowed);
            var eligibility = new List<bool>();
            using var subscription = command.ObserveCanExecute(eligibility.Add);

            var rejected = command.ExecuteAsync().GetAwaiter().GetResult();
            allowed = true;
            command.RefreshCanExecute();
            var running = command.ExecuteAsync();
            var duplicate = command.ExecuteAsync().GetAwaiter().GetResult();
            command.Cancel();
            var cancelled = running.GetAwaiter().GetResult();

            Assert.That(rejected.Status, Is.EqualTo(CommandExecutionStatus.Rejected));
            Assert.That(duplicate.Status, Is.EqualTo(CommandExecutionStatus.Rejected));
            Assert.That(cancelled.Status, Is.EqualTo(CommandExecutionStatus.Cancelled));
            Assert.That(invocations, Is.EqualTo(1));
            Assert.That(command.IsExecuting, Is.False);
            Assert.That(command.CanExecute, Is.True);
            Assert.That(eligibility, Is.EqualTo(new[] { false, true, false, true }));

            using var failing = new BindableCommand(() => throw new InvalidOperationException("command failure"));
            var failed = failing.ExecuteAsync().GetAwaiter().GetResult();
            Assert.That(failed.Status, Is.EqualTo(CommandExecutionStatus.Faulted));
            Assert.That(failed.Error, Is.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void CommandCannotExecuteAfterDispose()
        {
            var invocations = 0;
            var command = new BindableCommand(() => invocations++);
            command.Dispose();

            var result = command.ExecuteAsync().GetAwaiter().GetResult();

            Assert.That(result.Status, Is.EqualTo(CommandExecutionStatus.Rejected));
            Assert.That(invocations, Is.EqualTo(0));
        }
    }
}
