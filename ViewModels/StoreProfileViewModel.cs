using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FinalProject.ViewModels
{
    public class StoreProfileViewModel
    {
        [Required]
        [StringLength(150)]
        public string Name { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [BindNever]
        public string? CoverImageUrl { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Stall number must be positive")]
        [Display(Name = "Stall number")]
        public int? StallNumber { get; set; }
    }
}