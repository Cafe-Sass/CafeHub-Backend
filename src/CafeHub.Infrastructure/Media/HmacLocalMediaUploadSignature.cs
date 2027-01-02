using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CafeHub.Application.Media.Contracts;

namespace CafeHub.Infrastructure.Media
{
    public sealed class HmacLocalMediaUploadSignature : ILocalMediaUploadSignature
    {
        private readonly byte[] key;

        public HmacLocalMediaUploadSignature(MediaOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            key = Encoding.UTF8.GetBytes(options.Local.SigningKey);
        }

        public string Sign(
            Guid tenantId,
            Guid uploadId,
            string mediaKey,
            string method,
            string contentType,
            long maxBytes,
            DateTimeOffset expiresAt)
        {
            if (key.Length == 0)
            {
                throw new InvalidOperationException("A local media signing key is not configured.");
            }

            var payload = BuildPayload(tenantId, uploadId, mediaKey, method, contentType, maxBytes, expiresAt);
            var hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload));
            return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public bool Verify(
            Guid tenantId,
            Guid uploadId,
            string mediaKey,
            string method,
            string contentType,
            long maxBytes,
            DateTimeOffset expiresAt,
            string? signature)
        {
            if (key.Length == 0 || string.IsNullOrWhiteSpace(signature))
            {
                return false;
            }

            byte[] provided;
            try
            {
                var base64 = signature.Replace('-', '+').Replace('_', '/');
                base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
                provided = Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                return false;
            }

            var payload = BuildPayload(tenantId, uploadId, mediaKey, method, contentType, maxBytes, expiresAt);
            var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload));
            return CryptographicOperations.FixedTimeEquals(provided, expected);
        }

        private static string BuildPayload(
            Guid tenantId,
            Guid uploadId,
            string mediaKey,
            string method,
            string contentType,
            long maxBytes,
            DateTimeOffset expiresAt) =>
            string.Create(
                CultureInfo.InvariantCulture,
                $"v1\n{method}\n{tenantId:D}\n{uploadId:D}\n{mediaKey}\n{contentType}\n{maxBytes}\n{expiresAt.ToUnixTimeSeconds()}");
    }
}
