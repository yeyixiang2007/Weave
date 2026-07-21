#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Kernel
{
    public enum LogLevel
    {
        Trace,
        Debug,
        Information,
        Warning,
        Error,
        Critical
    }

    public readonly struct LogEventId : IEquatable<LogEventId>
    {
        public LogEventId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Log event identifier is required.", nameof(value))
                : value;
        }

        public string Value { get; }

        public bool Equals(LogEventId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is LogEventId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct LogProperty : IEquatable<LogProperty>
    {
        public LogProperty(string name, string value)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Log property name is required.", nameof(name))
                : name;
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Name { get; }

        public string Value { get; }

        public bool Equals(LogProperty other) =>
            string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is LogProperty other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((Name?.GetHashCode() ?? 0) * 397) ^ (Value?.GetHashCode() ?? 0);
            }
        }
    }

    public sealed class LogScope
    {
        private readonly LogProperty[] _properties;

        public LogScope(string name, IReadOnlyList<LogProperty> properties)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Log scope name is required.", nameof(name))
                : name;
            if (properties == null)
            {
                throw new ArgumentNullException(nameof(properties));
            }

            _properties = new LogProperty[properties.Count];
            for (var index = 0; index < properties.Count; index++)
            {
                _properties[index] = properties[index];
            }
        }

        public string Name { get; }

        public IReadOnlyList<LogProperty> Properties => _properties;
    }

    public sealed class LogEntry
    {
        private readonly LogProperty[] _properties;
        private readonly LogScope[] _scopes;

        public LogEntry(
            DateTimeOffset timestamp,
            LogLevel level,
            LogEventId eventId,
            string category,
            string messageTemplate,
            TraceContext trace,
            IReadOnlyList<LogProperty> properties)
            : this(timestamp, level, eventId, category, messageTemplate, trace, properties, Array.Empty<LogScope>())
        {
        }

        public LogEntry(
            DateTimeOffset timestamp,
            LogLevel level,
            LogEventId eventId,
            string category,
            string messageTemplate,
            TraceContext trace,
            IReadOnlyList<LogProperty> properties,
            IReadOnlyList<LogScope> scopes)
        {
            Timestamp = timestamp;
            Level = level;
            EventId = eventId;
            Category = string.IsNullOrWhiteSpace(category)
                ? throw new ArgumentException("Log category is required.", nameof(category))
                : category;
            MessageTemplate = messageTemplate ?? throw new ArgumentNullException(nameof(messageTemplate));
            Trace = trace;
            if (properties == null)
            {
                throw new ArgumentNullException(nameof(properties));
            }

            _properties = new LogProperty[properties.Count];
            for (var index = 0; index < properties.Count; index++)
            {
                _properties[index] = properties[index];
            }

            if (scopes == null)
            {
                throw new ArgumentNullException(nameof(scopes));
            }

            _scopes = new LogScope[scopes.Count];
            for (var index = 0; index < scopes.Count; index++)
            {
                _scopes[index] = scopes[index];
            }
        }

        public DateTimeOffset Timestamp { get; }

        public LogLevel Level { get; }

        public LogEventId EventId { get; }

        public string Category { get; }

        public string MessageTemplate { get; }

        public TraceContext Trace { get; }

        public IReadOnlyList<LogProperty> Properties => _properties;

        public IReadOnlyList<LogScope> Scopes => _scopes;
    }

    public interface ILogSink
    {
        void Write(LogEntry entry);
    }

    public interface ILogger<TCategory>
    {
        IDisposable BeginScope(LogScope scope);

        void Log(LogEntry entry);
    }

    public sealed class StructuredLogger<TCategory> : ILogger<TCategory>
    {
        private readonly ILogSink _sink;
        private readonly AsyncLocal<ScopeNode?> _currentScope = new AsyncLocal<ScopeNode?>();

        public StructuredLogger(ILogSink sink)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        }

        public IDisposable BeginScope(LogScope scope)
        {
            if (scope == null)
            {
                throw new ArgumentNullException(nameof(scope));
            }

            var node = new ScopeNode(this, scope, _currentScope.Value);
            _currentScope.Value = node;
            return node;
        }

        public void Log(LogEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            try
            {
                var scopes = GetScopes();
                var enrichedEntry = scopes.Count == 0
                    ? entry
                    : new LogEntry(
                        entry.Timestamp,
                        entry.Level,
                        entry.EventId,
                        entry.Category,
                        entry.MessageTemplate,
                        entry.Trace,
                        entry.Properties,
                        scopes);
                _sink.Write(enrichedEntry);
            }
            catch
            {
            }
        }

        private IReadOnlyList<LogScope> GetScopes()
        {
            var scopes = new List<LogScope>();
            for (var node = _currentScope.Value; node != null; node = node.Parent)
            {
                scopes.Add(node.Scope);
            }

            scopes.Reverse();
            return scopes;
        }

        private sealed class ScopeNode : IDisposable
        {
            private readonly StructuredLogger<TCategory> _owner;
            private ScopeNode? _parent;
            private bool _isDisposed;

            public ScopeNode(StructuredLogger<TCategory> owner, LogScope scope, ScopeNode? parent)
            {
                _owner = owner;
                Scope = scope;
                _parent = parent;
            }

            public LogScope Scope { get; }

            public ScopeNode? Parent
            {
                get => _parent;
                private set => _parent = value;
            }

            public void Dispose()
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                if (ReferenceEquals(_owner._currentScope.Value, this))
                {
                    _owner._currentScope.Value = _parent;
                    return;
                }

                var node = _owner._currentScope.Value;
                while (node != null && !ReferenceEquals(node.Parent, this))
                {
                    node = node.Parent;
                }

                if (node != null)
                {
                    node.Parent = _parent;
                }
            }
        }
    }

    public readonly struct BootstrapFlushResult
    {
        public BootstrapFlushResult(int flushedCount, int retainedCount, bool sinkRejectedEntry)
        {
            FlushedCount = flushedCount;
            RetainedCount = retainedCount;
            SinkRejectedEntry = sinkRejectedEntry;
        }

        public int FlushedCount { get; }

        public int RetainedCount { get; }

        public bool SinkRejectedEntry { get; }
    }

    public sealed class BootstrapLogBuffer : ILogSink
    {
        private readonly object _gate = new object();
        private readonly Queue<LogEntry> _entries;
        private readonly int _capacity;
        private long _droppedCount;

        public BootstrapLogBuffer(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
            }

            _capacity = capacity;
            _entries = new Queue<LogEntry>(capacity);
        }

        public int Capacity => _capacity;

        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _entries.Count;
                }
            }
        }

        public long DroppedCount
        {
            get
            {
                lock (_gate)
                {
                    return _droppedCount;
                }
            }
        }

        public void Write(LogEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            lock (_gate)
            {
                if (_entries.Count == _capacity)
                {
                    _entries.Dequeue();
                    _droppedCount++;
                }

                _entries.Enqueue(entry);
            }
        }

        public IReadOnlyList<LogEntry> Snapshot()
        {
            lock (_gate)
            {
                return _entries.ToArray();
            }
        }

        public BootstrapFlushResult FlushTo(ILogSink sink)
        {
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }

            LogEntry[] pending;
            lock (_gate)
            {
                pending = _entries.ToArray();
            }

            var flushedCount = 0;
            var sinkRejectedEntry = false;
            for (var index = 0; index < pending.Length; index++)
            {
                try
                {
                    sink.Write(pending[index]);
                }
                catch
                {
                    sinkRejectedEntry = true;
                    break;
                }

                flushedCount++;
            }

            lock (_gate)
            {
                while (_entries.Count > 0
                    && Array.IndexOf(pending, _entries.Peek(), 0, flushedCount) >= 0)
                {
                    _entries.Dequeue();
                }

                return new BootstrapFlushResult(flushedCount, _entries.Count, sinkRejectedEntry);
            }
        }
    }
}
