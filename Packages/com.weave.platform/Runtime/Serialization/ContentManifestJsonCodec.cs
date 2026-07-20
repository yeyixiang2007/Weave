#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Weave.Contracts;
using Weave.GameData;

namespace Weave.Serialization
{
    public sealed class ContentManifestJsonCodec
    {
        public byte[] Encode(ContentManifest manifest)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException(nameof(manifest));
            }

            var builder = new StringBuilder();
            using (var textWriter = new StringWriter(builder, CultureInfo.InvariantCulture))
            using (var writer = new JsonTextWriter(textWriter))
            {
                writer.Formatting = Formatting.None;
                writer.WriteStartObject();
                WriteProperty(writer, "manifestVersion", manifest.Version.Value);
                WriteProperty(writer, "gameDataVersion", manifest.GameDataVersion.Value);
                writer.WritePropertyName("compatibility");
                WriteCompatibility(writer, manifest.Compatibility);
                writer.WritePropertyName("entries");
                writer.WriteStartArray();
                foreach (var entry in manifest.Entries)
                {
                    WriteEntry(writer, entry);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            return new UTF8Encoding(false, true).GetBytes(builder.ToString());
        }

        public ContentManifest Decode(ReadOnlyMemory<byte> payload)
        {
            try
            {
                var json = new UTF8Encoding(false, true).GetString(payload.ToArray());
                var root = JObject.Parse(json);
                var compatibilityObject = RequireObject(root, "compatibility");
                var entriesArray = RequireArray(root, "entries");
                var entries = new List<ContentManifestEntry>(entriesArray.Count);
                foreach (var token in entriesArray)
                {
                    entries.Add(ReadEntry(token as JObject
                        ?? throw new JsonException("Manifest entry must be an object.")));
                }

                return new ContentManifest(
                    new ContentManifestVersion(RequireString(root, "manifestVersion")),
                    new GameDataVersion(RequireString(root, "gameDataVersion")),
                    ReadCompatibility(compatibilityObject),
                    entries);
            }
            catch (Exception exception) when (
                exception is JsonException
                || exception is DecoderFallbackException
                || exception is ArgumentException
                || exception is InvalidOperationException
                || exception is OverflowException)
            {
                throw new ContentManifestFormatException("Content manifest JSON is malformed or incompatible.", exception);
            }
        }

        private static void WriteCompatibility(JsonWriter writer, ContentCompatibility compatibility)
        {
            writer.WriteStartObject();
            writer.WritePropertyName("minimumClient");
            WriteVersion(writer, compatibility.MinimumClientVersion);
            writer.WritePropertyName("ruleSetMinimum");
            WriteVersion(writer, compatibility.SupportedRuleSetVersions.MinimumInclusive);
            writer.WritePropertyName("ruleSetMaximumExclusive");
            WriteVersion(writer, compatibility.SupportedRuleSetVersions.MaximumExclusive);
            WriteProperty(writer, "requiredSchema", compatibility.RequiredSchemaVersion.Value);
            writer.WriteEndObject();
        }

        private static void WriteVersion(JsonWriter writer, CompatibilityVersion version)
        {
            writer.WriteStartObject();
            WriteProperty(writer, "major", version.Major);
            WriteProperty(writer, "minor", version.Minor);
            WriteProperty(writer, "patch", version.Patch);
            writer.WriteEndObject();
        }

        private static void WriteEntry(JsonWriter writer, ContentManifestEntry entry)
        {
            writer.WriteStartObject();
            WriteProperty(writer, "id", entry.Id.Value);
            WriteProperty(writer, "kind", entry.Kind.ToString());
            WriteProperty(writer, "location", entry.Location);
            WriteProperty(writer, "hash", entry.Hash);
            WriteProperty(writer, "byteLength", entry.ByteLength);
            writer.WritePropertyName("dependencies");
            writer.WriteStartArray();
            foreach (var dependency in entry.Dependencies)
            {
                writer.WriteValue(dependency.Value);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        private static ContentCompatibility ReadCompatibility(JObject value)
        {
            return new ContentCompatibility(
                ReadVersion(RequireObject(value, "minimumClient")),
                new CompatibilityRange(
                    ReadVersion(RequireObject(value, "ruleSetMinimum")),
                    ReadVersion(RequireObject(value, "ruleSetMaximumExclusive"))),
                new GameDataSchemaVersion(RequireString(value, "requiredSchema")));
        }

        private static CompatibilityVersion ReadVersion(JObject value)
        {
            return new CompatibilityVersion(
                RequireInteger(value, "major"),
                RequireInteger(value, "minor"),
                RequireInteger(value, "patch"));
        }

        private static ContentManifestEntry ReadEntry(JObject value)
        {
            var kindText = RequireString(value, "kind");
            if (!Enum.TryParse(kindText, false, out ContentArtifactKind kind))
            {
                throw new JsonException("Manifest artifact kind is unsupported.");
            }

            var dependencies = new List<ContentId>();
            foreach (var token in RequireArray(value, "dependencies"))
            {
                dependencies.Add(new ContentId(token.Value<string>()
                    ?? throw new JsonException("Manifest dependency is missing.")));
            }

            return new ContentManifestEntry(
                new ContentId(RequireString(value, "id")),
                kind,
                RequireString(value, "location"),
                RequireString(value, "hash"),
                RequireLong(value, "byteLength"),
                dependencies);
        }

        private static JObject RequireObject(JObject parent, string property)
        {
            return parent[property] as JObject
                ?? throw new JsonException($"Manifest property '{property}' must be an object.");
        }

        private static JArray RequireArray(JObject parent, string property)
        {
            return parent[property] as JArray
                ?? throw new JsonException($"Manifest property '{property}' must be an array.");
        }

        private static string RequireString(JObject parent, string property)
        {
            var value = parent[property]?.Value<string>();
            return string.IsNullOrWhiteSpace(value)
                ? throw new JsonException($"Manifest property '{property}' is required.")
                : value;
        }

        private static int RequireInteger(JObject parent, string property)
        {
            return parent[property]?.Value<int>()
                ?? throw new JsonException($"Manifest property '{property}' is required.");
        }

        private static long RequireLong(JObject parent, string property)
        {
            return parent[property]?.Value<long>()
                ?? throw new JsonException($"Manifest property '{property}' is required.");
        }

        private static void WriteProperty(JsonWriter writer, string name, string value)
        {
            writer.WritePropertyName(name);
            writer.WriteValue(value);
        }

        private static void WriteProperty(JsonWriter writer, string name, int value)
        {
            writer.WritePropertyName(name);
            writer.WriteValue(value);
        }

        private static void WriteProperty(JsonWriter writer, string name, long value)
        {
            writer.WritePropertyName(name);
            writer.WriteValue(value);
        }
    }

    public sealed class ContentManifestFormatException : Exception
    {
        public ContentManifestFormatException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
