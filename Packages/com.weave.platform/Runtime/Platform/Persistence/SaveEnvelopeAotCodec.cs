#nullable enable

using System;
using System.Buffers;
using MessagePack;
using MessagePack.Formatters;

namespace Weave.Platform.Persistence
{
    public static class SaveEnvelopeAotCodec
    {
        private static readonly MessagePackSerializerOptions SerializerOptions =
            MessagePackSerializerOptions.Standard.WithResolver(SaveEnvelopeResolver.Instance);

        public static byte[] Encode(SaveEnvelope envelope)
        {
            if (envelope == null) throw new ArgumentNullException(nameof(envelope));
            return MessagePackSerializer.Serialize(envelope, SerializerOptions);
        }

        public static SaveEnvelope Decode(ReadOnlyMemory<byte> payload)
        {
            try
            {
                return MessagePackSerializer.Deserialize<SaveEnvelope>(payload, SerializerOptions)
                    ?? throw new SaveIntegrityException("AOT save envelope is empty.");
            }
            catch (SaveIntegrityException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new SaveIntegrityException("AOT save envelope is malformed: " + exception.Message);
            }
        }

        private sealed class SaveEnvelopeResolver : IFormatterResolver
        {
            internal static readonly SaveEnvelopeResolver Instance = new SaveEnvelopeResolver();
            private static readonly IMessagePackFormatter<SaveEnvelope> Formatter = new SaveEnvelopeFormatter();

            public IMessagePackFormatter<T>? GetFormatter<T>() =>
                typeof(T) == typeof(SaveEnvelope)
                    ? (IMessagePackFormatter<T>)(object)Formatter
                    : null;
        }

        private sealed class SaveEnvelopeFormatter : IMessagePackFormatter<SaveEnvelope>
        {
            public void Serialize(ref MessagePackWriter writer, SaveEnvelope value, MessagePackSerializerOptions options)
            {
                writer.WriteMapHeader(6);
                writer.Write(0); writer.Write("weave.save.envelope");
                writer.Write(1); writer.Write(value.Schema);
                writer.Write(2); writer.Write(value.ReleaseId);
                writer.Write(3); writer.Write(value.CreatedUtc.ToString("O"));
                writer.Write(4); writer.Write(value.Integrity);
                writer.Write(5); writer.Write(value.Payload);
            }

            public SaveEnvelope Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
            {
                var fields = reader.ReadMapHeader();
                string? format = null;
                string? schema = null;
                string? releaseId = null;
                string? created = null;
                string? integrity = null;
                byte[]? payload = null;
                for (var field = 0; field < fields; field++)
                {
                    switch (reader.ReadInt32())
                    {
                        case 0: format = reader.ReadString(); break;
                        case 1: schema = reader.ReadString(); break;
                        case 2: releaseId = reader.ReadString(); break;
                        case 3: created = reader.ReadString(); break;
                        case 4: integrity = reader.ReadString(); break;
                        case 5: payload = reader.ReadBytes()?.ToArray(); break;
                        default: reader.Skip(); break;
                    }
                }

                if (!string.Equals(format, "weave.save.envelope", StringComparison.Ordinal)
                    || schema == null || releaseId == null || created == null || integrity == null || payload == null)
                    throw new SaveIntegrityException("AOT save envelope is incomplete.");
                if (!DateTimeOffset.TryParse(created, null, System.Globalization.DateTimeStyles.RoundtripKind, out var createdUtc))
                    throw new SaveIntegrityException("AOT save envelope creation time is invalid.");
                return new SaveEnvelope(schema, releaseId, createdUtc, payload, integrity);
            }
        }
    }
}
