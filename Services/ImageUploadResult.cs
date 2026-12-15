namespace FinalProject.Services
{
    public enum ImageUploadStatus
    {
        Succeeded,
        InvalidImage,
        FileTooLarge,
        NotFound,
        StorageFailed
    }

    public sealed record ImageUploadResult(ImageUploadStatus Status);
}
