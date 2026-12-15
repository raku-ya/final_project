namespace FinalProject.Services
{
    public interface IFileStorage
    {
        Task ValidateContainerIsPrivateAsync(
            CancellationToken cancellationToken = default);

        Task UploadAsync(
            string blobName,
            ReadOnlyMemory<byte> content,
            string contentType,
            CancellationToken cancellationToken = default);

        Task<Uri> GetReadUriAsync(
            string blobName,
            CancellationToken cancellationToken = default);

        Task DeleteIfExistsAsync(
            string blobName,
            CancellationToken cancellationToken = default);
    }
}
