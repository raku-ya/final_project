namespace FinalProject.Models
{
    public class Item
    {
        public long Id { get; set; }

        public string StoreId { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public decimal Price { get; set; }

        public Guid? ImageFileId { get; set; }

        public FileMetadata? ImageFile { get; set; }

        public bool IsAvailable { get; set; } = true;

        public Store Store { get; set; } = null!;
    }
}