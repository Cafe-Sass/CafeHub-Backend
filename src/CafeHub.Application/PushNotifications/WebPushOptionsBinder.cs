using Microsoft.Extensions.Configuration;

namespace CafeHub.Application.PushNotifications
{
    public static class WebPushOptionsBinder
    {
        public static WebPushOptions Bind(IConfiguration? configuration)
        {
            var section = configuration?
                .GetSection(WebPushConfigurationKeys.SectionName)
                .GetSection(WebPushConfigurationKeys.VapidSectionName);

            var subject = section?[WebPushConfigurationKeys.SubjectKey];
            var publicKey = section?[WebPushConfigurationKeys.PublicKeyKey];
            var privateKey = section?[WebPushConfigurationKeys.PrivateKeyKey];
            var hasSubject = !string.IsNullOrWhiteSpace(subject);
            var hasPublicKey = !string.IsNullOrWhiteSpace(publicKey);
            var hasPrivateKey = !string.IsNullOrWhiteSpace(privateKey);

            if (!hasSubject && !hasPublicKey && !hasPrivateKey)
            {
                return new WebPushOptions(false, null, null, null);
            }

            var problems = new List<string>();
            if (!hasSubject || !hasPublicKey || !hasPrivateKey)
            {
                problems.Add(
                    $"{WebPushConfigurationKeys.SubjectPath}, {WebPushConfigurationKeys.PublicKeyPath}, and {WebPushConfigurationKeys.PrivateKeyPath} must all be set together.");
            }

            if (hasSubject && !IsValidSubject(subject!))
            {
                problems.Add($"{WebPushConfigurationKeys.SubjectPath} must be a mailto address or an absolute HTTPS URL.");
            }

            if (hasPublicKey && !IsValidPublicKey(publicKey!))
            {
                problems.Add($"{WebPushConfigurationKeys.PublicKeyPath} must be a base64url-encoded 65-byte P-256 public key.");
            }

            if (hasPrivateKey && !IsValidPrivateKey(privateKey!))
            {
                problems.Add($"{WebPushConfigurationKeys.PrivateKeyPath} must be a base64url-encoded 32-byte P-256 private key.");
            }

            if (problems.Count > 0)
            {
                throw new InvalidWebPushConfigurationException(problems);
            }

            return new WebPushOptions(true, subject!.Trim(), publicKey!.Trim(), privateKey!.Trim());
        }

        private static bool IsValidSubject(string subject)
        {
            var value = subject.Trim();
            if (value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                var address = value[7..];
                return address.Length >= 3
                    && address.Contains('@')
                    && !address.Any(char.IsWhiteSpace);
            }

            return Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && !string.IsNullOrEmpty(uri.Host)
                && string.IsNullOrEmpty(uri.UserInfo);
        }

        private static bool IsValidPublicKey(string publicKey) =>
            WebPushBase64Url.TryDecode(publicKey, out var bytes)
            && bytes.Length == 65
            && bytes[0] == 0x04;

        private static bool IsValidPrivateKey(string privateKey) =>
            WebPushBase64Url.TryDecode(privateKey, out var bytes) && bytes.Length == 32;
    }
}
