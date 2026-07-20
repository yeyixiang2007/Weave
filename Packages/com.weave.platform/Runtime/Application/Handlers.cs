#nullable enable

using System.Threading;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Application
{
    public interface ICommandHandler<in TCommand>
        where TCommand : ICommand
    {
        Result Handle(TCommand command, CancellationToken cancellationToken);
    }

    public interface IQueryHandler<in TQuery, TResult>
        where TQuery : IQuery<TResult>
    {
        Result<TResult> Handle(TQuery query, CancellationToken cancellationToken);
    }

    public interface ICommandDispatcher
    {
        Result Dispatch<TCommand>(TCommand command, CancellationToken cancellationToken = default)
            where TCommand : ICommand;
    }

    public interface IQueryDispatcher
    {
        Result<TResult> Dispatch<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default)
            where TQuery : IQuery<TResult>;
    }
}
