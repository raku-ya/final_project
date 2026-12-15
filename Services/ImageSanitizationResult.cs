namespace FinalProject.Services
{
    public enum ImageSanitizationStatus
    {
        Succeeded,
        Empty,
        TooLarge,
        UnsupportedFormat,
        InvalidImage,
        DimensionsTooLarge,
        SanitizedFileTooLarge
    }

    public sealed record SanitizedImage(byte[] Content, string ContentType);

    public sealed record ImageSanitizationResult(
        ImageSanitizationStatus Status,
        SanitizedImage? Image = null);
}
