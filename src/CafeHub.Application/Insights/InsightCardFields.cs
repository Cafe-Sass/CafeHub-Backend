namespace CafeHub.Application.Insights
{
    public static class InsightCardFields
    {
        public static string? NormalizeEvidenceStrength(string? value) =>
            Normalize(value, ["Low", "Medium", "High"]);

        public static string? NormalizeSeverity(string? value) =>
            Normalize(value, ["Low", "Medium", "High", "Critical"]);

        public static double ConfidenceOf(string? evidenceStrength)
        {
            var normalized = NormalizeEvidenceStrength(evidenceStrength);
            return normalized switch
            {
                "Low" => 0.4,
                "High" => 0.9,
                _ => 0.7,
            };
        }

        private static string? Normalize(string? value, IReadOnlyList<string> allowed)
        {
            if (value is null)
            {
                return null;
            }

            var trimmed = value.Trim();
            foreach (var candidate in allowed)
            {
                if (string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }

            return null;
        }
    }
}
