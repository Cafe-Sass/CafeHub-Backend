using CafeHub.Domain.Tenants;

namespace CafeHub.Application.PushNotifications
{
    public static class PushEndpointValidator
    {
        private const string FcmOrigin = "fcm.googleapis.com";
        private const string MozillaOrigin = "updates.push.services.mozilla.com";
        private const string AppleOrigin = "web.push.apple.com";
        private const string WnsPrefix = "wns2-";
        private const string WnsSuffix = ".notify.windows.com";

        public static bool IsAllowed(string? endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint)
                || endpoint.Length > PushSubscription.MaximumEndpointLength
                || endpoint.Any(char.IsWhiteSpace))
            {
                return false;
            }

            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || uri.Port != 443
                || !string.IsNullOrEmpty(uri.UserInfo)
                || !string.IsNullOrEmpty(uri.Fragment))
            {
                return false;
            }

            var host = uri.IdnHost.ToLowerInvariant();
            return host is FcmOrigin or MozillaOrigin or AppleOrigin || IsAllowedWnsHost(host);
        }

        private static bool IsAllowedWnsHost(string host)
        {
            if (!host.EndsWith(WnsSuffix, StringComparison.Ordinal))
            {
                return false;
            }

            var label = host[..^WnsSuffix.Length];
            if (!label.StartsWith(WnsPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            var region = label[WnsPrefix.Length..];
            return region.Length > 0
                && region.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9');
        }
    }
}
