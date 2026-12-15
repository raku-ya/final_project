
using System.ComponentModel.DataAnnotations;

namespace FinalProject.Models.ViewModels
{
    public class StoreRatingViewModel
    {
        [Range(1, 5, ErrorMessage = "Please select a rating from 1 to 5.")]
        public int Score { get; set; }

        [StringLength(1000)]
        public string? Comment { get; set; }
    }

    public class PublicRatingViewModel
    {
        public string CustomerName { get; set; } = string.Empty;
        public int Score { get; set; }
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}
