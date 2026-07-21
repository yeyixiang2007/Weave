#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Application
{
    public sealed class CommandDispatcher : ICommandDispatcher
    {
        private static readonly Error MissingHandler = new Error(
            "application.command.handler_missing",
            ErrorCategory.NotFound,
            "No command handler is registered.",
            false);

        private readonly Dictionary<Type, ICommandInvoker> _handlers = new Dictionary<Type, ICommandInvoker>();

        public void Register<TCommand>(ICommandHandler<TCommand> handler)
            where TCommand : ICommand
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            var commandType = typeof(TCommand);
            if (_handlers.ContainsKey(commandType))
            {
                throw new InvalidOperationException("A command handler is already registered for this command type.");
            }

            _handlers.Add(commandType, new CommandInvoker<TCommand>(handler));
        }

        public Result Dispatch<TCommand>(TCommand command, CancellationToken cancellationToken = default)
            where TCommand : ICommand
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!_handlers.TryGetValue(typeof(TCommand), out var handler))
            {
                return Result.Failure(MissingHandler);
            }

            return handler.Invoke(command, cancellationToken);
        }

        private interface ICommandInvoker
        {
            Result Invoke(ICommand command, CancellationToken cancellationToken);
        }

        private sealed class CommandInvoker<TCommand> : ICommandInvoker
            where TCommand : ICommand
        {
            private readonly ICommandHandler<TCommand> _handler;

            public CommandInvoker(ICommandHandler<TCommand> handler)
            {
                _handler = handler;
            }

            public Result Invoke(ICommand command, CancellationToken cancellationToken)
            {
                return _handler.Handle((TCommand)command, cancellationToken);
            }
        }
    }

    public sealed class QueryDispatcher : IQueryDispatcher
    {
        private readonly Dictionary<Type, IQueryInvoker> _handlers = new Dictionary<Type, IQueryInvoker>();

        public void Register<TQuery, TResult>(IQueryHandler<TQuery, TResult> handler)
            where TQuery : IQuery<TResult>
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            var queryType = typeof(TQuery);
            if (_handlers.ContainsKey(queryType))
            {
                throw new InvalidOperationException("A query handler is already registered for this query type.");
            }

            _handlers.Add(queryType, new QueryInvoker<TQuery, TResult>(handler));
        }

        public Result<TResult> Dispatch<TQuery, TResult>(
            TQuery query,
            CancellationToken cancellationToken = default)
            where TQuery : IQuery<TResult>
        {
            if (query == null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!_handlers.TryGetValue(typeof(TQuery), out var handler))
            {
                return Result<TResult>.Failure(new Error(
                    "application.query.handler_missing",
                    ErrorCategory.NotFound,
                    "No query handler is registered.",
                    false));
            }

            return ((QueryInvoker<TQuery, TResult>)handler).Invoke(query, cancellationToken);
        }

        private interface IQueryInvoker
        {
        }

        private sealed class QueryInvoker<TQuery, TResult> : IQueryInvoker
            where TQuery : IQuery<TResult>
        {
            private readonly IQueryHandler<TQuery, TResult> _handler;

            public QueryInvoker(IQueryHandler<TQuery, TResult> handler)
            {
                _handler = handler;
            }

            public Result<TResult> Invoke(TQuery query, CancellationToken cancellationToken)
            {
                return _handler.Handle(query, cancellationToken);
            }
        }
    }
}
