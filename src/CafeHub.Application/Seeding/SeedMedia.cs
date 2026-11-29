namespace CafeHub.Application.Seeding
{
    public static class SeedMedia
    {
        public static byte[] Png { get; } = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x00];

        public static MemoryStream CreatePngStream() => new(Png, writable: false);
    }
}
