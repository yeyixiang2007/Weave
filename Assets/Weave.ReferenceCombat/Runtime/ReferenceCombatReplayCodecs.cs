#nullable enable

using System;
using System.IO;
using System.Text;
using Weave.Contracts;
using Weave.Replay;

namespace Weave.ReferenceCombat
{
    public sealed class StrikeCommandCodec : ReplayCommandCodec<StrikeCommand>
    {
        public StrikeCommandCodec()
            : base("reference-combat.strike", "reference-combat.strike")
        {
        }

        protected override byte[] EncodePayload(StrikeCommand command)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(command.Attacker.Value);
            writer.Write(command.Target.Value);
            writer.Write(command.BaseDamage);
            writer.Flush();
            return stream.ToArray();
        }

        protected override StrikeCommand DecodePayload(CommandMetadata metadata, byte[] payload)
        {
            using var stream = new MemoryStream(payload ?? throw new ArgumentNullException(nameof(payload)), false);
            using var reader = new BinaryReader(stream, Encoding.UTF8, true);
            var command = new StrikeCommand(
                metadata,
                new EntityId(reader.ReadInt64()),
                new EntityId(reader.ReadInt64()),
                reader.ReadInt32());
            if (stream.Position != stream.Length)
            {
                throw new ReplayCompatibilityException("Strike payload contains trailing data.");
            }

            return command;
        }
    }

    public sealed class ApplyStatusCommandCodec : ReplayCommandCodec<ApplyStatusCommand>
    {
        public ApplyStatusCommandCodec()
            : base("reference-combat.apply-status", "reference-combat.apply-status")
        {
        }

        protected override byte[] EncodePayload(ApplyStatusCommand command)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(command.Source.Value);
            writer.Write(command.Target.Value);
            writer.Write(command.EffectId.Value);
            writer.Flush();
            return stream.ToArray();
        }

        protected override ApplyStatusCommand DecodePayload(CommandMetadata metadata, byte[] payload)
        {
            using var stream = new MemoryStream(payload ?? throw new ArgumentNullException(nameof(payload)), false);
            using var reader = new BinaryReader(stream, Encoding.UTF8, true);
            var command = new ApplyStatusCommand(
                metadata,
                new EntityId(reader.ReadInt64()),
                new EntityId(reader.ReadInt64()),
                new ContentId(reader.ReadString()));
            if (stream.Position != stream.Length)
            {
                throw new ReplayCompatibilityException("Status payload contains trailing data.");
            }

            return command;
        }
    }
}
