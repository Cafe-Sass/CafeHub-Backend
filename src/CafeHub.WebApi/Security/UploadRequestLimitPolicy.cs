using System.Text.RegularExpressions;

namespace CafeHub.WebApi.Security
{
    public static class UploadRequestLimitPolicy
    {
        private static readonly (string Method, Regex Path)[] Rules =
        [
            ("PUT", new Regex(@"^/t/[^/]+/api/v1/cafe-profile/logo/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
            ("POST", new Regex(@"^/t/[^/]+/api/v1/promotions/banners/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
            ("POST", new Regex(@"^/t/[^/]+/api/v1/guest/bills/[^/]+/payment-proofs/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
            ("POST", new Regex(@"^/t/[^/]+/api/v1/guest/bills/[^/]+/refund-requests/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
            ("POST", new Regex(@"^/t/[^/]+/api/v1/menu/imports/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
            ("PUT", new Regex(@"^/t/[^/]+/api/v1/media/uploads/[^/]+/content/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))),
        ];

        public static bool UsesUploadBodyLimit(string? method, string? path)
        {
            if (string.IsNullOrWhiteSpace(method) || string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            foreach (var rule in Rules)
            {
                if (string.Equals(rule.Method, method, StringComparison.OrdinalIgnoreCase)
                    && rule.Path.IsMatch(path))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
