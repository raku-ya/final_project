namespace FinalProject.Models
{
    public class FileMetadata
    {
        public Guid Id { get; set; }

        public string OwnerStoreAccountId { get; set; } = string.Empty;

        public string BlobName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        public StoredFileStatus Status { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public enum StoredFileStatus
    {
        PendingUpload = 0,
        Active = 1,
        PendingDeletion = 2
    }
}
