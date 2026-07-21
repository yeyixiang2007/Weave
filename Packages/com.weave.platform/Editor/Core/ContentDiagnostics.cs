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
            string recommendation,
            int line = 0,
            int column = 0,
            string? graphNodeId = null)
        {
            Code = Require(code, nameof(code));
            Severity = severity;
            ContentId = Require(contentId, nameof(contentId));
            FieldPath = Require(fieldPath, nameof(fieldPath));
            Source = Require(source, nameof(source));
            Message = Require(message, nameof(message));
            Recommendation = Require(recommendation, nameof(recommendation));
            if (line < 0) throw new ArgumentOutOfRangeException(nameof(line));
            if (column < 0) throw new ArgumentOutOfRangeException(nameof(column));
            Line = line;
            Column = column;
            GraphNodeId = string.IsNullOrWhiteSpace(graphNodeId) ? null : graphNodeId.Trim();
        }

        public string Code { get; }

        public ContentDiagnosticSeverity Severity { get; }

        public string ContentId { get; }

        public string FieldPath { get; }

        public string Source { get; }

        public string Message { get; }

        public string Recommendation { get; }
        public int Line { get; }
        public int Column { get; }
        public string? GraphNodeId { get; }

        private static string Require(string value, string parameter)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("A diagnostic value is required.", parameter)
                : value;
        }
    }
}
