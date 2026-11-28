namespace CafeHub.Application.Promotions.DTOs
{
    /// <summary>
    /// The guest view of one promotional banner: its title, text, and the media key of its image. The
    /// status, window, ordering, audit, and concurrency values are never returned.
    /// </summary>
    public sealed record GuestBannerItem(string Title, string Text, string ImageMediaKey);
}
