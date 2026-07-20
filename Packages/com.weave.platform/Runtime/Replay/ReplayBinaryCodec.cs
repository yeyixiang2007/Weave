#nullable enable

using System;
using MessagePack;
using Weave.Contracts;

namespace Weave.Replay
{
    public sealed class ReplayBinaryCodec
    {
        public byte[] Encode(ReplayDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            ValidateCommandOrder(document);
            return MessagePackSerializer.Serialize(document, ReplayMessagePackResolver.Options);
        }

        public ReplayDocument Decode(byte[] bytes)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            try
            {
                var document = MessagePackSerializer.Deserialize<ReplayDocument>(bytes, ReplayMessagePackResolver.Options);
                ValidateCommandOrder(document);
                return document;
            }
            catch (ReplayCompatibilityException)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is MessagePackSerializationException
                || exception is ArgumentException
                || exception is InvalidOperationException
                || exception is OverflowException)
            {
                throw new ReplayCompatibilityException("Replay data is incomplete or invalid.");
            }
        }

        public ReplayDocument Decode(byte[] bytes, VersionMetadata expectedVersion)
        {
            var document = Decode(bytes);
            if (!document.Header.Version.Equals(expectedVersion))
            {
                throw new ReplayCompatibilityException("Replay version metadata is not compatible with this runtime.");
            }

            return document;
        }

        private static void ValidateCommandOrder(ReplayDocument document)
        {
            long previousTick = 0;
            foreach (var command in document.Commands)
            {
                if (command.Tick < previousTick)
                {
                    throw new ReplayCompatibilityException("Replay command order is invalid.");
                }

                previousTick = command.Tick;
            }
        }
    }
}
