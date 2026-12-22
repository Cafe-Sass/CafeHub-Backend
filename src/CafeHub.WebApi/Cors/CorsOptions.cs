namespace CafeHub.WebApi.Cors
{
    /// <summary>
    /// Configuration for the configured CORS policy. Only the configured origins are allowed; the default
    /// allows no origin. A wildcard origin is rejected outright. Credentials require at least one allowed
    /// origin.
    /// </summary>
    public sealed class CorsOptions
    {
        public const int DefaultMaxAgeSeconds = 600;
        public const int MinMaxAgeSeconds = 0;
        public const int MaxMaxAgeSeconds = 86400;

        public CorsOptions()
        {
            AllowedOrigins = Array.Empty<string>();
            AllowedMethods = new[] { "GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS" };
            AllowedHeaders = new[] { "Authorization", "Content-Type", "Idempotency-Key", "X-Guest-Device", "X-Correlation-Id" };
            ExposedHeaders = new[] { "Location", "Retry-After", "X-Correlation-Id", "Content-Disposition" };
        }

        public IReadOnlyList<string> AllowedOrigins { get; set; }

        public IReadOnlyList<string> AllowedMethods { get; set; }

        public IReadOnlyList<string> AllowedHeaders { get; set; }

        public IReadOnlyList<string> ExposedHeaders { get; set; }

        public bool AllowCredentials { get; set; }

        public int MaxAgeSeconds { get; set; } = DefaultMaxAgeSeconds;

        public IReadOnlyList<string> Validate(bool isDevelopment = false)
        {
            var problems = new List<string>();

            foreach (var origin in AllowedOrigins)
            {
                if (origin is not null && origin.Contains('*'))
                {
                    problems.Add($"{CorsConfigurationKeys.AllowedOriginsPath}: A wildcard origin is not allowed.");
                    continue;
                }

                if (origin is null || !TryNormalizeOrigin(origin, isDevelopment, out _))
                {
                    problems.Add(
                        $"{CorsConfigurationKeys.AllowedOriginsPath} contains an entry that is not an allowed origin. Origins must be absolute HTTPS origins without path, query, fragment, or trailing slash; HTTP is allowed only in Development.");
                }
            }

            if (AllowCredentials && AllowedOrigins.Count == 0)
            {
                problems.Add($"{CorsConfigurationKeys.AllowCredentialsPath}: Credentials require at least one allowed origin.");
            }

            if (MaxAgeSeconds < MinMaxAgeSeconds || MaxAgeSeconds > MaxMaxAgeSeconds)
            {
                problems.Add(
                    $"{CorsConfigurationKeys.MaxAgeSecondsPath} must be between {MinMaxAgeSeconds} and {MaxMaxAgeSeconds}.");
            }

            return problems;
        }

        internal static bool TryNormalizeOrigin(string origin, bool isDevelopment, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(origin)
                || origin.Contains('*')
                || origin.Any(char.IsWhiteSpace)
                || !Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            {
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            {
                return false;
            }

            if (uri.Scheme == Uri.UriSchemeHttp && !isDevelopment)
            {
                return false;
            }

            if (uri.UserInfo.Length > 0
                || uri.Fragment.Length > 0
                || (uri.PathAndQuery != "/" && uri.PathAndQuery != string.Empty)
                || origin.EndsWith("/", StringComparison.Ordinal))
            {
                return false;
            }

            normalized = uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
            return true;
        }
    }
}
