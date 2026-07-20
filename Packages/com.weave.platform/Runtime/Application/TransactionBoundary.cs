#nullable enable

using System;
using System.Threading;
using Weave.Kernel;

namespace Weave.Application
{
    public interface ITransactionBoundary
    {
        Result Execute(Func<Result> operation, CancellationToken cancellationToken = default);
    }

    public sealed class DirectTransactionBoundary : ITransactionBoundary
    {
        public Result Execute(Func<Result> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null)
            {
                throw new ArgumentNullException(nameof(operation));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return operation();
        }
    }
}
