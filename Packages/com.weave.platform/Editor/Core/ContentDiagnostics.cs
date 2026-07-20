#nullable enable

using System;

namespace Weave.Editor.Core
{
    public enum ContentDiagnosticSeverity
    {
        Warning,
        Error
    }

    public sealed class ContentDiagnostic
    {
        public ContentDiagnostic(
            string code,
            ContentDiagnosticSeverity severity,
            string contentId,
            string fieldPath,
            string source,
            string message,
            string recommendation)
        {
            Code = Require(code, nameof(code));
            Severity = severity;
            ContentId = Require(contentId, nameof(contentId));
            FieldPath = Require(fieldPath, nameof(fieldPath));
            Source = Require(source, nameof(source));
            Message = Require(message, nameof(message));
            Recommendation = Require(recommendation, nameof(recommendation));
        }

        public string Code { get; }

        public ContentDiagnosticSeverity Severity { get; }

        public string ContentId { get; }

        public string FieldPath { get; }

        public string Source { get; }

        public string Message { get; }

        public string Recommendation { get; }

        private static string Require(string value, string parameter)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("A diagnostic value is required.", parameter)
                : value;
        }
    }
}
