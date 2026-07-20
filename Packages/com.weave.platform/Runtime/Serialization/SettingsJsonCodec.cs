#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Weave.Contracts;

namespace Weave.Serialization
{
    public sealed class SettingsJsonCodec
    {
        public sealed class SettingsIntegrityException : InvalidOperationException
        {
            public SettingsIntegrityException(string message) : base(message) { }
        }

        public byte[] Encode(SettingsSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var builder = new StringBuilder();
            using (var writer = new JsonTextWriter(new System.IO.StringWriter(builder)))
            {
                writer.Formatting = Formatting.None;
                writer.WriteStartObject();
                writer.WritePropertyName("schema"); writer.WriteValue(snapshot.Schema);
                writer.WritePropertyName("values"); writer.WriteStartObject();
                foreach (var value in snapshot.Values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                { writer.WritePropertyName(value.Key); writer.WriteValue(value.Value); }
                writer.WriteEndObject(); writer.WriteEndObject();
            }
            return new UTF8Encoding(false, true).GetBytes(builder.ToString());
        }

        public SettingsSnapshot Decode(ReadOnlyMemory<byte> bytes)
        {
            var json = new UTF8Encoding(false, true).GetString(bytes.ToArray());
            var root = Newtonsoft.Json.Linq.JObject.Parse(json, new Newtonsoft.Json.Linq.JsonLoadSettings { DuplicatePropertyNameHandling = Newtonsoft.Json.Linq.DuplicatePropertyNameHandling.Error });
            foreach (var property in root.Properties())
                if (!string.Equals(property.Name, "schema", StringComparison.Ordinal) && !string.Equals(property.Name, "values", StringComparison.Ordinal))
                    throw new JsonException("Unknown settings property: " + property.Name);
            var schema = (string?)root["schema"] ?? throw new JsonException("Settings schema is required.");
            var values = root["values"] as Newtonsoft.Json.Linq.JObject ?? throw new JsonException("Settings values are required.");
            var map = values.Properties().ToDictionary(
                property => property.Name,
                property => property.Value.Type == Newtonsoft.Json.Linq.JTokenType.String
                    ? property.Value.ToObject<string>()!
                    : throw new JsonException("Setting values must be strings."),
                StringComparer.Ordinal);
            return new SettingsSnapshot(schema, map);
        }

        public SettingsSnapshot DecodeVerified(
            ReadOnlyMemory<byte> bytes,
            string expectedHash,
            ReadOnlyMemory<byte> signature,
            ReadOnlyMemory<byte> key)
        {
            if (!ContentIntegrityVerifier.VerifyHash(bytes.Span, expectedHash))
                throw new SettingsIntegrityException("Settings hash verification failed.");
            if (!ContentIntegrityVerifier.VerifySignature(bytes.Span, signature.Span, key.Span))
                throw new SettingsIntegrityException("Settings signature verification failed.");
            return Decode(bytes);
        }
    }

    public static class ContentIntegrityVerifier
    {
        public static string ComputeHash(ReadOnlySpan<byte> content)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(content.ToArray())).Replace("-", string.Empty).ToLowerInvariant();
        }

        public static bool VerifyHash(ReadOnlySpan<byte> content, string expectedHash) =>
            string.Equals(ComputeHash(content), expectedHash, StringComparison.OrdinalIgnoreCase);

        public static bool VerifySignature(ReadOnlySpan<byte> content, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> key)
        {
            if (key.Length == 0) return false;
            using (var hmac = new System.Security.Cryptography.HMACSHA256(key.ToArray()))
            {
                var actual = hmac.ComputeHash(content.ToArray());
                return CryptographicEquals(actual, signature.ToArray());
            }
        }

        private static bool CryptographicEquals(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            var result = 0;
            for (var index = 0; index < left.Length; index++) result |= left[index] ^ right[index];
            return result == 0;
        }
    }
}
