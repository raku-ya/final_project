namespace FinalProject.Services
{
    public interface IImageSanitizer
    {
        Task<ImageSanitizationResult> SanitizeAsync(
            Stream source,
            long declaredLength,
            CancellationToken cancellationToken = default);
    }
}
