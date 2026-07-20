#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Replay
{
    public sealed class ReplayCompatibilityException : Exception
    {
        public ReplayCompatibilityException(string message)
            : base(message)
        {
        }
    }

    public readonly struct ReplaySessionHeader
    {
        public ReplaySessionHeader(VersionMetadata version, ulong seed, long tickIntervalTicks)
        {
            if (tickIntervalTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tickIntervalTicks));
            }

            Version = version;
            Seed = seed;
            TickIntervalTicks = tickIntervalTicks;
        }

        public VersionMetadata Version { get; }

        public ulong Seed { get; }

        public long TickIntervalTicks { get; }
    }

    public readonly struct ReplayCommandEnvelope
    {
        private readonly byte[] _payload;

        public ReplayCommandEnvelope(
            long tick,
            string commandType,
            string commandVersion,
            CommandMetadata metadata,
            byte[] payload)
        {
            if (tick < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tick));
            }

            Tick = tick;
            CommandType = Require(commandType, nameof(commandType));
            CommandVersion = Require(commandVersion, nameof(commandVersion));
            Metadata = metadata;
            _payload = payload == null ? throw new ArgumentNullException(nameof(payload)) : (byte[])payload.Clone();
        }

        public long Tick { get; }

        public string CommandType { get; }

        public string CommandVersion { get; }

        public CommandMetadata Metadata { get; }

        public byte[] Payload => (byte[])_payload.Clone();

        private static string Require(string value, string parameterName) => string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("Replay field is required.", parameterName)
            : value;
    }

    public sealed class ReplayDocument
    {
        public ReplayDocument(ReplaySessionHeader header, IReadOnlyList<ReplayCommandEnvelope> commands, string finalStateHash)
        {
            Header = header;
            if (commands == null)
            {
                throw new ArgumentNullException(nameof(commands));
            }

            var commandCopy = new ReplayCommandEnvelope[commands.Count];
            for (var commandIndex = 0; commandIndex < commands.Count; commandIndex++)
            {
                var command = commands[commandIndex];
                commandCopy[commandIndex] = new ReplayCommandEnvelope(
                    command.Tick,
                    command.CommandType,
                    command.CommandVersion,
                    command.Metadata,
                    command.Payload);
            }

            Commands = Array.AsReadOnly(commandCopy);
            FinalStateHash = string.IsNullOrWhiteSpace(finalStateHash)
                ? throw new ArgumentException("Final state hash is required.", nameof(finalStateHash))
                : finalStateHash;
        }

        public ReplaySessionHeader Header { get; }

        public IReadOnlyList<ReplayCommandEnvelope> Commands { get; }

        public string FinalStateHash { get; }
    }

    public interface IReplayCommandCodec
    {
        string CommandType { get; }

        string CommandVersion { get; }

        Type RuntimeType { get; }

        byte[] Encode(ICommand command);

        ICommand Decode(CommandMetadata metadata, byte[] payload);
    }

    public abstract class ReplayCommandCodec<TCommand> : IReplayCommandCodec
        where TCommand : ICommand
    {
        protected ReplayCommandCodec(string commandType, string commandVersion)
        {
            CommandType = string.IsNullOrWhiteSpace(commandType)
                ? throw new ArgumentException("Command type is required.", nameof(commandType))
                : commandType;
            CommandVersion = string.IsNullOrWhiteSpace(commandVersion)
                ? throw new ArgumentException("Command version is required.", nameof(commandVersion))
                : commandVersion;
        }

        public string CommandType { get; }

        public string CommandVersion { get; }

        public Type RuntimeType => typeof(TCommand);

        public byte[] Encode(ICommand command)
        {
            if (!(command is TCommand typedCommand))
            {
                throw new ArgumentException("Command does not match the registered codec.", nameof(command));
            }

            return EncodePayload(typedCommand);
        }

        public ICommand Decode(CommandMetadata metadata, byte[] payload) => DecodePayload(metadata, payload);

        protected abstract byte[] EncodePayload(TCommand command);

        protected abstract TCommand DecodePayload(CommandMetadata metadata, byte[] payload);
    }

    public sealed class ReplayCommandRegistry
    {
        private readonly Dictionary<Type, IReplayCommandCodec> _byRuntimeType = new Dictionary<Type, IReplayCommandCodec>();
        private readonly Dictionary<string, IReplayCommandCodec> _byContract = new Dictionary<string, IReplayCommandCodec>(StringComparer.Ordinal);

        public void Register(IReplayCommandCodec codec)
        {
            if (codec == null)
            {
                throw new ArgumentNullException(nameof(codec));
            }

            var key = ContractKey(codec.CommandType, codec.CommandVersion);
            if (_byRuntimeType.ContainsKey(codec.RuntimeType) || _byContract.ContainsKey(key))
            {
                throw new InvalidOperationException("Replay command codec is already registered.");
            }

            _byRuntimeType.Add(codec.RuntimeType, codec);
            _byContract.Add(key, codec);
        }

        public ReplayCommandEnvelope Encode(long tick, ICommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (!_byRuntimeType.TryGetValue(command.GetType(), out var codec))
            {
                throw new ReplayCompatibilityException("No codec is registered for the command runtime type.");
            }

            return new ReplayCommandEnvelope(tick, codec.CommandType, codec.CommandVersion, command.Metadata, codec.Encode(command));
        }

        public ICommand Decode(ReplayCommandEnvelope envelope)
        {
            if (!_byContract.TryGetValue(ContractKey(envelope.CommandType, envelope.CommandVersion), out var codec))
            {
                throw new ReplayCompatibilityException("No codec is registered for the replay command contract.");
            }

            return codec.Decode(envelope.Metadata, envelope.Payload);
        }

        private static string ContractKey(string commandType, string commandVersion) => commandType + "\n" + commandVersion;
    }
}
