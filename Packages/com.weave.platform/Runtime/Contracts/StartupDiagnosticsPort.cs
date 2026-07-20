#nullable enable

using System;

namespace Weave.Contracts
{
    public enum StartupDiagnosticSeverity
    {
        Information,
        Warning,
        Error
    }

    public readonly struct StartupDiagnostic
    {
        public StartupDiagnostic(
            DateTimeOffset timestamp,
            StartupDiagnosticSeverity severity,
            string code,
            string message,
            TraceId traceId,
            VersionMetadata version)
        {
            Timestamp = timestamp;
            Severity = severity;
            Code = string.IsNullOrWhiteSpace(code)
                ? throw new ArgumentException("Startup diagnostic code is required.", nameof(code))
                : code;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            TraceId = traceId;
            Version = version;
        }

        public DateTimeOffset Timestamp { get; }

        public StartupDiagnosticSeverity Severity { get; }

        public string Code { get; }

        public string Message { get; }

        public TraceId TraceId { get; }

        public VersionMetadata Version { get; }
    }

    public interface IStartupDiagnosticsPort
    {
        void Record(StartupDiagnostic diagnostic);
    }
}
