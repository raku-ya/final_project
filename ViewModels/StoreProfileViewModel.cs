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

        public int? StallNumber { get; set; }
    }
}