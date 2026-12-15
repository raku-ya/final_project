using System.ComponentModel.DataAnnotations;

namespace FinalProject.ViewModels
{
    public class StoreItemViewModel
    {
        public long? Id { get; set; }

        [Required]
        [StringLength(150)]
        public string Name { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [Range(typeof(decimal), "0.00", "999999.99",
            ErrorMessage = "Price cannot be negative.")]
        public decimal Price { get; set; }

        public bool IsAvailable { get; set; } = true;
    }
}