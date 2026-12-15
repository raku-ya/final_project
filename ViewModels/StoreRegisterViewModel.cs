using System.ComponentModel.DataAnnotations;

namespace FinalProject.ViewModels
{
    public class StoreRegisterViewModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(100, MinimumLength = 8)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [Compare(nameof(Password))]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        public string StoreName { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        public int? StallNumber { get; set; }
    }
}