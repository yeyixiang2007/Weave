#nullable enable

using System;
using System.Threading;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Application
{
    public interface IReplayCommandSink
    {
        Result Append(ICommand command, CancellationToken cancellationToken);
    }

    public interface IReplayCoordinator
    {
        Result Record(ICommand command, CancellationToken cancellationToken = default);
    }

    public sealed class ReplayCoordinator : IReplayCoordinator
    {
        private readonly IReplayCommandSink _sink;

        public ReplayCoordinator(IReplayCommandSink sink)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        }

        public Result Record(ICommand command, CancellationToken cancellationToken = default)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return _sink.Append(command, cancellationToken);
        }
    }
}
