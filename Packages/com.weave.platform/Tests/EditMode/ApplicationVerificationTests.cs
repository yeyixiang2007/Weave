#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using Weave.Application;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Tests
{
    public sealed class ApplicationVerificationTests
    {
        [Test]
        public void AcceptedCommandCommitsAndEntersReplay()
        {
            var handler = new RecordingCommandHandler(Result.Success());
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(handler);
            var transaction = new RecordingTransactionBoundary();
            var replay = new RecordingReplayCoordinator(Result.Success());
            var coordinator = new SessionCoordinator(
                dispatcher,
                transaction,
                replay,
                new InMemoryCommandReceiptStore());
            var command = CreateCommand("accepted");

            var result = coordinator.Execute(command);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.WasDuplicate, Is.False);
            Assert.That(handler.InvocationCount, Is.EqualTo(1));
            Assert.That(transaction.CommitCount, Is.EqualTo(1));
            Assert.That(replay.Commands, Is.EqualTo(new[] { command }));
        }

        [Test]
        public void DuplicateCommandReturnsReceiptWithoutAnotherCommit()
        {
            var handler = new RecordingCommandHandler(Result.Success());
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(handler);
            var transaction = new RecordingTransactionBoundary();
            var replay = new RecordingReplayCoordinator(Result.Success());
            var coordinator = new SessionCoordinator(
                dispatcher,
                transaction,
                replay,
                new InMemoryCommandReceiptStore());
            var command = CreateCommand("duplicate");

            var accepted = coordinator.Execute(command);
            var duplicate = coordinator.Execute(command);

            Assert.That(accepted.IsSuccess, Is.True);
            Assert.That(duplicate.IsSuccess, Is.True);
            Assert.That(duplicate.Value.WasDuplicate, Is.True);
            Assert.That(handler.InvocationCount, Is.EqualTo(1));
            Assert.That(transaction.CommitCount, Is.EqualTo(1));
            Assert.That(replay.Commands, Has.Count.EqualTo(1));
        }

        [Test]
        public void RejectedCommandUsesStableErrorWithoutCommitOrReplay()
        {
            var rejection = new Error(
                "battle.target.unavailable",
                ErrorCategory.Conflict,
                "The selected target is unavailable.",
                true);
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(new RecordingCommandHandler(Result.Failure(rejection)));
            var transaction = new RecordingTransactionBoundary();
            var replay = new RecordingReplayCoordinator(Result.Success());
            var coordinator = new SessionCoordinator(
                dispatcher,
                transaction,
                replay,
                new InMemoryCommandReceiptStore());

            var result = coordinator.Execute(CreateCommand("rejected"));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error, Is.EqualTo(rejection));
            Assert.That(transaction.CommitCount, Is.EqualTo(0));
            Assert.That(replay.Commands, Is.Empty);
        }

        [Test]
        public void ReplayRejectionPreventsCommitAndReceipt()
        {
            var replayError = new Error(
                "replay.write.unavailable",
                ErrorCategory.Unavailable,
                "Replay storage is unavailable.",
                true);
            var handler = new RecordingCommandHandler(Result.Success());
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(handler);
            var transaction = new RecordingTransactionBoundary();
            var replay = new RecordingReplayCoordinator(Result.Failure(replayError));
            var coordinator = new SessionCoordinator(
                dispatcher,
                transaction,
                replay,
                new InMemoryCommandReceiptStore());
            var command = CreateCommand("retryable");

            var rejected = coordinator.Execute(command);
            var retried = coordinator.Execute(command);

            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.Error, Is.EqualTo(replayError));
            Assert.That(retried.IsSuccess, Is.False);
            Assert.That(handler.InvocationCount, Is.EqualTo(2));
            Assert.That(transaction.CommitCount, Is.EqualTo(0));
        }

        [Test]
        public void QueryDispatcherReturnsHandlerResult()
        {
            var dispatcher = new QueryDispatcher();
            dispatcher.Register<HealthQuery, string>(new HealthQueryHandler());

            var result = dispatcher.Dispatch<HealthQuery, string>(new HealthQuery());

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo("ready"));
        }

        [Test]
        public void CommandIdentityConflictIsRejectedBeforeDispatch()
        {
            var handler = new RecordingCommandHandler(Result.Success());
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(handler);
            var coordinator = new SessionCoordinator(
                dispatcher,
                new DirectTransactionBoundary(),
                new RecordingReplayCoordinator(Result.Success()),
                new InMemoryCommandReceiptStore());
            var command = CreateCommand("original");
            var conflicting = new BattleCommand(new CommandMetadata(
                command.Metadata.CommandId,
                command.Metadata.CorrelationId,
                command.Metadata.Source,
                "changed"));

            var accepted = coordinator.Execute(command);
            var rejected = coordinator.Execute(conflicting);

            Assert.That(accepted.IsSuccess, Is.True);
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.Error.Code, Is.EqualTo("application.command.identity_conflict"));
            Assert.That(handler.InvocationCount, Is.EqualTo(1));
        }

        [Test]
        public void UnexpectedCommandHandlerFailureRemainsAnException()
        {
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(new ThrowingCommandHandler());

            Assert.That(
                () => dispatcher.Dispatch(CreateCommand("unexpected-failure")),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void CheckpointTransactionRestoresParticipantsAfterFailureAndException()
        {
            var participant = new MutableTransactionParticipant();
            var transaction = new CheckpointTransactionBoundary(new[] { participant });
            var rejection = new Error(
                "transaction.fixture.rejected",
                ErrorCategory.Conflict,
                "The transaction fixture was rejected.",
                false);

            var failed = transaction.Execute(() =>
            {
                participant.Value = 7;
                return Result.Failure(rejection);
            });

            Assert.That(failed.Error, Is.EqualTo(rejection));
            Assert.That(participant.Value, Is.Zero);
            Assert.That(() => transaction.Execute(() =>
            {
                participant.Value = 9;
                throw new InvalidOperationException("Injected transaction exception.");
            }), Throws.TypeOf<InvalidOperationException>());
            Assert.That(participant.Value, Is.Zero);
        }

        private static BattleCommand CreateCommand(string idempotencyKey)
        {
            return new BattleCommand(new CommandMetadata(
                new CommandId(Guid.Parse("c7a8918e-0bb2-4a48-962a-a675f40cfe37")),
                new CorrelationId(Guid.Parse("ef18d8e3-4fb4-4632-9233-3a769fa6b88c")),
                "verification",
                idempotencyKey));
        }

        private sealed class BattleCommand : ICommand
        {
            public BattleCommand(CommandMetadata metadata)
            {
                Metadata = metadata;
            }

            public CommandMetadata Metadata { get; }
        }

        private sealed class RecordingCommandHandler : ICommandHandler<BattleCommand>
        {
            private readonly Result _result;

            public RecordingCommandHandler(Result result)
            {
                _result = result;
            }

            public int InvocationCount { get; private set; }

            public Result Handle(BattleCommand command, CancellationToken cancellationToken)
            {
                InvocationCount++;
                return _result;
            }
        }

        private sealed class ThrowingCommandHandler : ICommandHandler<BattleCommand>
        {
            public Result Handle(BattleCommand command, CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("Command handler invariant failed.");
            }
        }

        private sealed class RecordingTransactionBoundary : ITransactionBoundary
        {
            public int CommitCount { get; private set; }

            public Result Execute(Func<Result> operation, CancellationToken cancellationToken = default)
            {
                var result = operation();
                if (result.IsSuccess)
                {
                    CommitCount++;
                }

                return result;
            }
        }

        private sealed class RecordingReplayCoordinator : IReplayCoordinator
        {
            private readonly Result _result;

            public RecordingReplayCoordinator(Result result)
            {
                _result = result;
            }

            public List<ICommand> Commands { get; } = new List<ICommand>();

            public Result Record(ICommand command, CancellationToken cancellationToken = default)
            {
                Commands.Add(command);
                return _result;
            }
        }

        private sealed class MutableTransactionParticipant : ITransactionParticipant
        {
            public int Value { get; set; }

            public ITransactionCheckpoint CaptureCheckpoint() => new MutableCheckpoint(Value);

            public void RestoreCheckpoint(ITransactionCheckpoint checkpoint)
            {
                Value = ((MutableCheckpoint)checkpoint).Value;
            }

            private sealed class MutableCheckpoint : ITransactionCheckpoint
            {
                public MutableCheckpoint(int value)
                {
                    Value = value;
                }

                public int Value { get; }
            }
        }

        private sealed class HealthQuery : IQuery<string>
        {
        }

        private sealed class HealthQueryHandler : IQueryHandler<HealthQuery, string>
        {
            public Result<string> Handle(HealthQuery query, CancellationToken cancellationToken)
            {
                return Result<string>.Success("ready");
            }
        }
    }
}
