#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Modules
{
    public enum ModuleDiagnosticSeverity
    {
        Error,
        Warning
    }

    public sealed class ModuleDiagnostic
    {
        public ModuleDiagnostic(
            string code,
            ModuleDiagnosticSeverity severity,
            string message,
            string? moduleId = null,
            ModuleLifecycleStage? stage = null,
            Exception? exception = null)
        {
            Code = string.IsNullOrWhiteSpace(code)
                ? throw new ArgumentException("Diagnostic code is required.", nameof(code))
                : code;
            Severity = severity;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            ModuleId = moduleId;
            Stage = stage;
            Exception = exception;
        }

        public string Code { get; }

        public ModuleDiagnosticSeverity Severity { get; }

        public string Message { get; }

        public string? ModuleId { get; }

        public ModuleLifecycleStage? Stage { get; }

        public Exception? Exception { get; }
    }

    public sealed class ModuleOperationResult
    {
        private ModuleOperationResult(bool succeeded, IReadOnlyList<ModuleDiagnostic> diagnostics)
        {
            Succeeded = succeeded;
            Diagnostics = diagnostics;
        }

        public bool Succeeded { get; }

        public bool IsSuccess => Succeeded;

        public IReadOnlyList<ModuleDiagnostic> Diagnostics { get; }

        public static ModuleOperationResult Success()
        {
            return new ModuleOperationResult(true, Array.Empty<ModuleDiagnostic>());
        }

        public static ModuleOperationResult Failure(IReadOnlyList<ModuleDiagnostic> diagnostics)
        {
            if (diagnostics == null)
            {
                throw new ArgumentNullException(nameof(diagnostics));
            }

            return new ModuleOperationResult(false, diagnostics);
        }
    }
}
