#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Unity.Bootstrap
{
    public enum BootstrapStartupStatus
    {
        Validating,
        Starting,
        Running,
        Rejected,
        Stopped
    }

    public sealed class BootstrapStartupState : IStartupDiagnosticsPort, IDisposable
    {
        private readonly object _gate = new object();
        private readonly Queue<StartupDiagnostic> _diagnostics;
        private readonly int _capacity;
        private BootstrapStartupStatus _status;
        private bool _isDisposed;

        public BootstrapStartupState(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Diagnostic capacity must be positive.");
            }

            _capacity = capacity;
            _diagnostics = new Queue<StartupDiagnostic>(capacity);
            _status = BootstrapStartupStatus.Validating;
        }

        public BootstrapStartupStatus Status
        {
            get
            {
                lock (_gate)
                {
                    return _status;
                }
            }
        }

        public IReadOnlyList<StartupDiagnostic> Diagnostics
        {
            get
            {
                lock (_gate)
                {
                    return _diagnostics.ToArray();
                }
            }
        }

        public void Record(StartupDiagnostic diagnostic)
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                if (_diagnostics.Count == _capacity)
                {
                    _diagnostics.Dequeue();
                }

                _diagnostics.Enqueue(diagnostic);
            }
        }

        public bool TryMarkStarting()
        {
            lock (_gate)
            {
                if (_isDisposed || _status == BootstrapStartupStatus.Rejected)
                {
                    return false;
                }

                _status = BootstrapStartupStatus.Starting;
                return true;
            }
        }

        public bool TryMarkRunning()
        {
            lock (_gate)
            {
                if (_isDisposed || _status != BootstrapStartupStatus.Starting)
                {
                    return false;
                }

                _status = BootstrapStartupStatus.Running;
                return true;
            }
        }

        public void Reject(IEnumerable<StartupDiagnostic> diagnostics)
        {
            if (diagnostics == null)
            {
                throw new ArgumentNullException(nameof(diagnostics));
            }

            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                foreach (var diagnostic in diagnostics)
                {
                    if (_diagnostics.Count == _capacity)
                    {
                        _diagnostics.Dequeue();
                    }

                    _diagnostics.Enqueue(diagnostic);
                }

                _status = BootstrapStartupStatus.Rejected;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                _status = BootstrapStartupStatus.Stopped;
            }
        }
    }
}
