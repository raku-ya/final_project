using Microsoft.AspNetCore.Http;

namespace FinalProject.Services
{
    public interface IImageUploadService
    {
        Task<ImageUploadResult> UploadCoverAsync(
            string ownerStoreAccountId,
            IFormFile? file,
            CancellationToken cancellationToken = default);

        Task<ImageUploadResult> UploadItemImageAsync(
            string ownerStoreAccountId,
            long itemId,
            IFormFile? file,
            CancellationToken cancellationToken = default);

        Task<ImageUploadResult> RemoveCoverAsync(
            string ownerStoreAccountId,
            CancellationToken cancellationToken = default);

        Task<ImageUploadResult> RemoveItemImageAsync(
            string ownerStoreAccountId,
            long itemId,
            CancellationToken cancellationToken = default);
    }
}
