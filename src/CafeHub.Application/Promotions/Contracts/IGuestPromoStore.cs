using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Promotions.Contracts
{
    /// <summary>
    /// Read-only persistence port for the guest promotional banner surface. A QR code resolves only
    /// when it belongs to an Active table on an Active branch; the application applies the status,
    /// window, and ordering rules. The media check admits only an Active banner inside its window, so
    /// no other tenant file is publicly readable through the guest media endpoint.
    /// </summary>
    public interface IGuestPromoStore
    {
        Task<IReadOnlyList<PromoBanner>?> ListByQrCodeAsync(string qrCode, CancellationToken cancellationToken);

        Task<bool> IsPublicImageKeyAsync(
            string mediaKey, DateTimeOffset now, CancellationToken cancellationToken);
    }
}
