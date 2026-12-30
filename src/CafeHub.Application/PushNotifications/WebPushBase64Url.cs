namespace CafeHub.Application.PushNotifications
{
    internal static class WebPushBase64Url
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

        public static bool TryDecode(string? value, out byte[] bytes)
        {
            bytes = [];
            if (string.IsNullOrEmpty(value) || value.Any(character => Alphabet.IndexOf(character) < 0))
            {
                return false;
            }

            if (value.Length % 4 == 1)
            {
                return false;
            }

            var normalized = value.Replace('-', '+').Replace('_', '/');
            normalized += (value.Length % 4) switch
            {
                2 => "==",
                3 => "=",
                _ => string.Empty,
            };

            try
            {
                bytes = Convert.FromBase64String(normalized);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
