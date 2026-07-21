using System;
using System.Security.Cryptography;

namespace Weave.Platform.Persistence
{
    public sealed class Sha256ContentIntegrityValidator : IContentIntegrityValidator
    {
        public string Compute(ReadOnlySpan<byte> payload)
        {
            using (var algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(payload.ToArray())).Replace("-", string.Empty).ToLowerInvariant();
        }

        public bool IsValid(ReadOnlySpan<byte> payload, string integrity)
        {
            if (string.IsNullOrWhiteSpace(integrity)) return false;
            var expected = Compute(payload);
            return CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(expected),
                System.Text.Encoding.UTF8.GetBytes(integrity.Trim().ToLowerInvariant()));
        }
    }
}
