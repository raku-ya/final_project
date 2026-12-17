using Microsoft.AspNetCore.Identity.UI.Services;
using FinalProject.Services;

namespace FinalProject.Tests.Support;

public sealed class FakeFileStorage : IFileStorage
{
    public Dictionary<string, byte[]> UploadedFiles { get; } = new();
    public List<string> DeletedBlobNames { get; } = new();

    public Task ValidateContainerIsPrivateAsync(
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task UploadAsync(
        string blobName,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        UploadedFiles[blobName] = content.ToArray();
        return Task.CompletedTask;
    }

    public Task<Uri> GetReadUriAsync(
        string blobName,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new Uri($"https://example.test/{Uri.EscapeDataString(blobName)}"));

    public Task DeleteIfExistsAsync(
        string blobName,
        CancellationToken cancellationToken = default)
    {
        DeletedBlobNames.Add(blobName);
        return Task.CompletedTask;
    }
}

public sealed class StubImageSanitizer : IImageSanitizer
{
    public ImageSanitizationResult Result { get; set; } =
        new(ImageSanitizationStatus.InvalidImage);

    public Task<ImageSanitizationResult> SanitizeAsync(
        Stream source,
        long declaredLength,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result);
}

public sealed class FakeEmailSender : IEmailSender
{
    public List<(string Email, string Subject, string HtmlMessage)> SentMessages { get; } = new();

    public Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        SentMessages.Add((email, subject, htmlMessage));
        return Task.CompletedTask;
    }
}
