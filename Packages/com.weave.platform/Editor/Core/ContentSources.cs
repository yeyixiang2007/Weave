#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Weave.Editor.Core
{
    public interface IContentRowSource
    {
        IReadOnlyList<ContentSourceRow> ReadRows();
    }

    // Kept as a source-compatible adapter contract for existing callers.
    public interface ICsvRowSource : IContentRowSource
    {
    }

    public sealed class ContentSourceReadException : Exception
    {
        public ContentSourceReadException(string source, string message, Exception? innerException = null)
            : base(message, innerException)
        {
            SourceName = string.IsNullOrWhiteSpace(source) ? "csv-source" : source;
        }

        public string SourceName { get; }
    }

    public sealed class ContentSourceRow
    {
        private readonly IReadOnlyDictionary<string, string> _values;

        public ContentSourceRow(
            string source,
            string contentId,
            string schema,
            IReadOnlyDictionary<string, string> values,
            int line = 0)
        {
            Source = Require(source, nameof(source));
            ContentId = Require(contentId, nameof(contentId));
            Schema = Require(schema, nameof(schema));
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            _values = new ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(values, StringComparer.Ordinal));
            if (line < 0) throw new ArgumentOutOfRangeException(nameof(line));
            Line = line;
        }

        public string Source { get; }

        public string ContentId { get; }

        public string Schema { get; }

        public IReadOnlyDictionary<string, string> Values => _values;
        public int Line { get; }

        public bool TryGetValue(string field, out string value) =>
            _values.TryGetValue(field, out value!);

        private static string Require(string value, string parameter)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("A value is required.", parameter)
                : value.Trim();
        }
    }
}
