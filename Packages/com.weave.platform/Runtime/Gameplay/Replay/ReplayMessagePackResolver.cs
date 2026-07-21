#nullable enable

using System;
using System.Collections.Generic;
using MessagePack;
using MessagePack.Formatters;
using Weave.Contracts;

namespace Weave.Replay
{
    internal sealed class ReplayMessagePackResolver : IFormatterResolver
    {
        private const string Format = "weave.replay.messagepack";
        private static readonly ReplayMessagePackResolver Instance = new ReplayMessagePackResolver();
        private static readonly ReplayDocumentFormatter DocumentFormatter = new ReplayDocumentFormatter();

        private ReplayMessagePackResolver()
        {
        }

        internal static MessagePackSerializerOptions Options { get; } =
            MessagePackSerializerOptions.Standard.WithResolver(Instance);

        public IMessagePackFormatter<T>? GetFormatter<T>()
        {
            return typeof(T) == typeof(ReplayDocument)
                ? (IMessagePackFormatter<T>)(object)DocumentFormatter
                : null;
        }

        private sealed class ReplayDocumentFormatter : IMessagePackFormatter<ReplayDocument>
        {
            public void Serialize(ref MessagePackWriter writer, ReplayDocument value, MessagePackSerializerOptions options)
            {
                writer.WriteMapHeader(4);
                writer.Write(0);
                writer.Write(Format);
                writer.Write(1);
                WriteHeader(ref writer, value.Header);
                writer.Write(2);
                writer.WriteArrayHeader(value.Commands.Count);
                foreach (var command in value.Commands)
                {
                    WriteCommand(ref writer, command);
                }

                writer.Write(3);
                writer.Write(value.FinalStateHash);
            }

            public ReplayDocument Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
            {
                options.Security.DepthStep(ref reader);
                try
                {
                    var fields = reader.ReadMapHeader();
                    ReplaySessionHeader? header = null;
                    List<ReplayCommandEnvelope>? commands = null;
                    string? finalStateHash = null;
                    var formatFound = false;
                    for (var fieldIndex = 0; fieldIndex < fields; fieldIndex++)
                    {
                        switch (reader.ReadInt32())
                        {
                            case 0:
                                var format = ReadRequiredString(ref reader, "replay format");
                                if (!string.Equals(format, Format, StringComparison.Ordinal))
                                {
                                    throw new ReplayCompatibilityException("Replay format is not supported: " + format);
                                }

                                formatFound = true;
                                break;
                            case 1:
                                header = ReadHeader(ref reader);
                                break;
                            case 2:
                                commands = ReadCommands(ref reader);
                                break;
                            case 3:
                                finalStateHash = ReadRequiredString(ref reader, "final state hash");
                                break;
                            default:
                                reader.Skip();
                                break;
                        }
                    }

                    if (!formatFound || !header.HasValue || commands == null || finalStateHash == null)
                    {
                        throw new ReplayCompatibilityException("Replay is missing required fields.");
                    }

                    return new ReplayDocument(header.Value, commands, finalStateHash);
                }
                finally
                {
                    reader.Depth--;
                }
            }
        }

        private static void WriteHeader(ref MessagePackWriter writer, ReplaySessionHeader header)
        {
            writer.WriteMapHeader(3);
            writer.Write(0);
            WriteVersion(ref writer, header.Version);
            writer.Write(1);
            writer.Write(header.Seed);
            writer.Write(2);
            writer.Write(header.TickIntervalTicks);
        }

        private static ReplaySessionHeader ReadHeader(ref MessagePackReader reader)
        {
            var fields = reader.ReadMapHeader();
            VersionMetadata? version = null;
            ulong? seed = null;
            long? tickIntervalTicks = null;
            for (var fieldIndex = 0; fieldIndex < fields; fieldIndex++)
            {
                switch (reader.ReadInt32())
                {
                    case 0:
                        version = ReadVersion(ref reader);
                        break;
                    case 1:
                        seed = reader.ReadUInt64();
                        break;
                    case 2:
                        tickIntervalTicks = reader.ReadInt64();
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            if (!version.HasValue || !seed.HasValue || !tickIntervalTicks.HasValue)
            {
                throw new ReplayCompatibilityException("Replay is missing session metadata.");
            }

            return new ReplaySessionHeader(version.Value, seed.Value, tickIntervalTicks.Value);
        }

        private static void WriteVersion(ref MessagePackWriter writer, VersionMetadata version)
        {
            writer.WriteMapHeader(5);
            writer.Write(0);
            writer.Write(version.ReleaseVersion);
            writer.Write(1);
            writer.Write(version.RuleSetVersion);
            writer.Write(2);
            writer.Write(version.GameDataVersion);
            writer.Write(3);
            writer.Write(version.SaveVersion);
            writer.Write(4);
            writer.Write(version.ReplayVersion);
        }

        private static VersionMetadata ReadVersion(ref MessagePackReader reader)
        {
            var fields = reader.ReadMapHeader();
            string? release = null;
            string? ruleSet = null;
            string? gameData = null;
            string? save = null;
            string? replay = null;
            for (var fieldIndex = 0; fieldIndex < fields; fieldIndex++)
            {
                switch (reader.ReadInt32())
                {
                    case 0:
                        release = ReadRequiredString(ref reader, "release version");
                        break;
                    case 1:
                        ruleSet = ReadRequiredString(ref reader, "rule set version");
                        break;
                    case 2:
                        gameData = ReadRequiredString(ref reader, "game data version");
                        break;
                    case 3:
                        save = ReadRequiredString(ref reader, "save version");
                        break;
                    case 4:
                        replay = ReadRequiredString(ref reader, "replay version");
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            if (release == null || ruleSet == null || gameData == null || save == null || replay == null)
            {
                throw new ReplayCompatibilityException("Replay is missing version metadata.");
            }

            return new VersionMetadata(release, ruleSet, gameData, save, replay);
        }

        private static void WriteCommand(ref MessagePackWriter writer, ReplayCommandEnvelope command)
        {
            writer.WriteMapHeader(5);
            writer.Write(0);
            writer.Write(command.Tick);
            writer.Write(1);
            writer.Write(command.CommandType);
            writer.Write(2);
            writer.Write(command.CommandVersion);
            writer.Write(3);
            WriteMetadata(ref writer, command.Metadata);
            writer.Write(4);
            var payload = command.Payload;
            writer.WriteArrayHeader(payload.Length);
            foreach (var value in payload)
            {
                writer.Write(value);
            }
        }

        private static List<ReplayCommandEnvelope> ReadCommands(ref MessagePackReader reader)
        {
            var count = reader.ReadArrayHeader();
            var commands = new List<ReplayCommandEnvelope>(count);
            for (var commandIndex = 0; commandIndex < count; commandIndex++)
            {
                var fields = reader.ReadMapHeader();
                long? tick = null;
                string? commandType = null;
                string? commandVersion = null;
                CommandMetadata? metadata = null;
                byte[]? payload = null;
                for (var fieldIndex = 0; fieldIndex < fields; fieldIndex++)
                {
                    switch (reader.ReadInt32())
                    {
                        case 0:
                            tick = reader.ReadInt64();
                            break;
                        case 1:
                            commandType = ReadRequiredString(ref reader, "command type");
                            break;
                        case 2:
                            commandVersion = ReadRequiredString(ref reader, "command version");
                            break;
                        case 3:
                            metadata = ReadMetadata(ref reader);
                            break;
                        case 4:
                            payload = ReadPayload(ref reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                if (!tick.HasValue || commandType == null || commandVersion == null || !metadata.HasValue || payload == null)
                {
                    throw new ReplayCompatibilityException("Replay command is missing required fields.");
                }

                commands.Add(new ReplayCommandEnvelope(tick.Value, commandType, commandVersion, metadata.Value, payload));
            }

            return commands;
        }

        private static void WriteMetadata(ref MessagePackWriter writer, CommandMetadata metadata)
        {
            writer.WriteMapHeader(4);
            writer.Write(0);
            writer.Write(metadata.CommandId.Value.ToString("D"));
            writer.Write(1);
            writer.Write(metadata.CorrelationId.Value.ToString("D"));
            writer.Write(2);
            writer.Write(metadata.Source);
            writer.Write(3);
            writer.Write(metadata.IdempotencyKey);
        }

        private static CommandMetadata ReadMetadata(ref MessagePackReader reader)
        {
            var fields = reader.ReadMapHeader();
            Guid? commandId = null;
            Guid? correlationId = null;
            string? source = null;
            string? idempotencyKey = null;
            for (var fieldIndex = 0; fieldIndex < fields; fieldIndex++)
            {
                switch (reader.ReadInt32())
                {
                    case 0:
                        commandId = Guid.ParseExact(ReadRequiredString(ref reader, "command id"), "D");
                        break;
                    case 1:
                        correlationId = Guid.ParseExact(ReadRequiredString(ref reader, "correlation id"), "D");
                        break;
                    case 2:
                        source = ReadRequiredString(ref reader, "command source");
                        break;
                    case 3:
                        idempotencyKey = ReadRequiredString(ref reader, "idempotency key");
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            if (!commandId.HasValue || !correlationId.HasValue || source == null || idempotencyKey == null)
            {
                throw new ReplayCompatibilityException("Replay command metadata is incomplete.");
            }

            return new CommandMetadata(
                new CommandId(commandId.Value),
                new CorrelationId(correlationId.Value),
                source,
                idempotencyKey);
        }

        private static byte[] ReadPayload(ref MessagePackReader reader)
        {
            var count = reader.ReadArrayHeader();
            var payload = new byte[count];
            for (var index = 0; index < count; index++)
            {
                payload[index] = reader.ReadByte();
            }

            return payload;
        }

        private static string ReadRequiredString(ref MessagePackReader reader, string field)
        {
            var value = reader.ReadString();
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ReplayCompatibilityException("Replay is missing " + field + ".");
            }

            return value;
        }
    }

    public static class ReplaySerializationPolicy
    {
        public static bool AllowsDynamicTypes => false;

        public static bool HasExplicitFormatter(Type runtimeType)
        {
            if (runtimeType == null)
            {
                throw new ArgumentNullException(nameof(runtimeType));
            }

            return runtimeType == typeof(ReplayDocument);
        }
    }
}
