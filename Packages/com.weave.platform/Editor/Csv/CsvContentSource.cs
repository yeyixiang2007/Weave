#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using Weave.Editor.Core;

namespace Weave.Editor.Csv
{
    public sealed class CsvContentSource : ICsvRowSource
    {
        private const string ContentIdHeader = "ContentId";
        private const string SchemaHeader = "Schema";
        private readonly string _content;

        public CsvContentSource(string source, string content)
        {
            Source = string.IsNullOrWhiteSpace(source)
                ? throw new ArgumentException("CSV source name is required.", nameof(source))
                : source;
            _content = content ?? throw new ArgumentNullException(nameof(content));
        }

        public string Source { get; }

        public static CsvContentSource FromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("CSV path is required.", nameof(path));
            }

            try
            {
                using var reader = new StreamReader(
                    path,
                    new UTF8Encoding(false, true),
                    false);
                return new CsvContentSource(path, reader.ReadToEnd());
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is DecoderFallbackException)
            {
                throw new ContentSourceReadException(path, "CSV source is not readable UTF-8 text.", exception);
            }
        }

        public IReadOnlyList<ContentSourceRow> ReadRows()
        {
            try
            {
                var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
                {
                    BadDataFound = context => throw new CsvHelperException(context.Context, "CSV contains malformed data."),
                    DetectColumnCountChanges = true,
                    DetectDelimiter = false,
                    HasHeaderRecord = true,
                    IgnoreBlankLines = true,
                    MissingFieldFound = null,
                    PrepareHeaderForMatch = context => context.Header.Trim(),
                    TrimOptions = TrimOptions.Trim
                };
                using var textReader = new StringReader(_content);
                using var csv = new CsvReader(textReader, configuration);
                if (!csv.Read() || !csv.ReadHeader())
                {
                    throw new ContentSourceReadException(Source, "CSV requires a header row.");
                }

                var headers = csv.HeaderRecord ?? Array.Empty<string>();
                ValidateHeaders(headers);
                var valueHeaders = headers
                    .Where(header => header != ContentIdHeader && header != SchemaHeader)
                    .OrderBy(header => header, StringComparer.Ordinal)
                    .ToArray();
                var rows = new List<ContentSourceRow>();
                while (csv.Read())
                {
                    var values = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var header in valueHeaders)
                    {
                        values.Add(header, csv.GetField(header) ?? string.Empty);
                    }

                    rows.Add(new ContentSourceRow(
                        Source,
                        csv.GetField(ContentIdHeader) ?? string.Empty,
                        csv.GetField(SchemaHeader) ?? string.Empty,
                        values,
                        (int)csv.Context.Parser.Row));
                }

                return rows;
            }
            catch (ContentSourceReadException)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is CsvHelperException
                || exception is InvalidOperationException
                || exception is ArgumentException)
            {
                throw new ContentSourceReadException(Source, "CSV syntax or row values are invalid.", exception);
            }
        }

        private void ValidateHeaders(IReadOnlyCollection<string> headers)
        {
            if (!headers.Contains(ContentIdHeader) || !headers.Contains(SchemaHeader))
            {
                throw new ContentSourceReadException(
                    Source,
                    $"CSV headers must include '{ContentIdHeader}' and '{SchemaHeader}'.");
            }

            var duplicate = headers.GroupBy(header => header, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate != null)
            {
                throw new ContentSourceReadException(Source, $"CSV header '{duplicate.Key}' is duplicated.");
            }
        }
    }
}
