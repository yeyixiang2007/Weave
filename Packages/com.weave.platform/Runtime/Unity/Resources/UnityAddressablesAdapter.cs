#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Weave.Kernel;
using Weave.Resources;
using Weave.Unity.Adapter;

namespace Weave.Unity.Resources
{
    public sealed class UnityAddressablesAdapter : IAddressablesAdapter
    {
        private readonly IMainThreadDispatcher _mainThreadDispatcher;

        public UnityAddressablesAdapter(IMainThreadDispatcher mainThreadDispatcher)
        {
            _mainThreadDispatcher = mainThreadDispatcher ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
        }

        public async Task<Result<AddressablesAssetLease>> LoadAsync(string address, CancellationToken cancellationToken)
        {
            _mainThreadDispatcher.VerifyAccess();
            AsyncOperationHandle<UnityEngine.Object> operation;
            try
            {
                operation = Addressables.LoadAssetAsync<UnityEngine.Object>(address);
            }
            catch (Exception exception)
            {
                return Result<AddressablesAssetLease>.Failure(
                    new Error("addressables.load_failed", ErrorCategory.Unavailable, exception.Message, true));
            }

            if (!operation.IsDone)
            {
                var cancelled = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                if (await Task.WhenAny(operation.Task, cancelled).ConfigureAwait(true) != operation.Task)
                {
                    operation.Completed += ReleaseLateOperation;
                    return Result<AddressablesAssetLease>.Failure(
                        new Error("addressables.cancelled", ErrorCategory.Unavailable, "Addressables loading was cancelled.", true));
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _mainThreadDispatcher.Invoke(() => Addressables.Release(operation));
                return Result<AddressablesAssetLease>.Failure(
                    new Error("addressables.cancelled", ErrorCategory.Unavailable, "Addressables loading was cancelled.", true));
            }

            Result<AddressablesAssetLease> completed = default;
            _mainThreadDispatcher.Invoke(() => completed = CompleteOnOwnerThread(operation));
            return completed;
        }

        private static Result<AddressablesAssetLease> CompleteOnOwnerThread(
            AsyncOperationHandle<UnityEngine.Object> operation)
        {
            if (operation.Status != AsyncOperationStatus.Succeeded || operation.Result == null)
            {
                var message = operation.OperationException?.Message ?? "Addressables could not load the requested asset.";
                Addressables.Release(operation);
                return Result<AddressablesAssetLease>.Failure(
                    new Error("addressables.load_failed", ErrorCategory.Unavailable, message, true));
            }

            return Result<AddressablesAssetLease>.Success(new AddressablesAssetLease(
                operation.Result,
                () => Addressables.Release(operation)));
        }

        private static void ReleaseLateOperation(AsyncOperationHandle<UnityEngine.Object> operation) => Addressables.Release(operation);
    }
}
