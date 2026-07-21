#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Weave.Modules;

namespace Weave.ReferenceCombat
{
    public sealed class ReferenceCombatRuntimeModule : IModule
    {
        private bool _isConfigured;
        private bool _isInitialized;
        private bool _isStarted;
        private bool _isDisposed;

        public void Configure(ModuleContext context)
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(ReferenceCombatRuntimeModule));
            if (!string.Equals(context.Manifest.Id, "reference-combat.runtime", StringComparison.Ordinal)
                || context.Manifest.Determinism != DeterminismLevel.Deterministic
                || context.Manifest.Authority != AuthorityModel.Local)
            {
                throw new InvalidOperationException("Reference combat runtime manifest is incompatible.");
            }

            _isConfigured = true;
        }

        public ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_isConfigured) throw new InvalidOperationException("Reference combat runtime is not configured.");
            _isInitialized = true;
            return default;
        }

        public ValueTask StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_isInitialized) throw new InvalidOperationException("Reference combat runtime is not initialized.");
            _isStarted = true;
            return default;
        }

        public ValueTask StopAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_isStarted)
            {
                return default;
            }

            _isStarted = false;
            return default;
        }

        public void Dispose()
        {
            _isStarted = false;
            _isInitialized = false;
            _isConfigured = false;
            _isDisposed = true;
        }
    }
}
