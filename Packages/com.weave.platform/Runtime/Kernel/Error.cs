#nullable enable

using System;

namespace Weave.Kernel
{
    public enum ErrorCategory
    {
        Validation,
        NotFound,
        Conflict,
        Unauthorized,
        Unavailable,
        Timeout,
        Compatibility,
        Corruption,
        Internal
    }

    public readonly struct Error : IEquatable<Error>
    {
        public Error(string code, ErrorCategory category, string message, bool isRecoverable)
        {
            Code = string.IsNullOrWhiteSpace(code)
                ? throw new ArgumentException("Error code is required.", nameof(code))
                : code;
            Category = category;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            IsRecoverable = isRecoverable;
        }

        public string Code { get; }

        public ErrorCategory Category { get; }

        public string Message { get; }

        public bool IsRecoverable { get; }

        public bool Equals(Error other)
        {
            return Code == other.Code
                && Category == other.Category
                && Message == other.Message
                && IsRecoverable == other.IsRecoverable;
        }

        public override bool Equals(object? obj)
        {
            return obj is Error other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Code.GetHashCode();
                hash = (hash * 397) ^ (int)Category;
                hash = (hash * 397) ^ Message.GetHashCode();
                hash = (hash * 397) ^ IsRecoverable.GetHashCode();
                return hash;
            }
        }
    }
}
