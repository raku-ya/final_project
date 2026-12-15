using FinalProject.Models;

namespace FinalProject.ViewModels
{
    public class StoreIndexViewModel
    {
        public Store Store { get; set; } = null!;

        public string? CoverImageUrl { get; set; }

        public Dictionary<long, string> ItemImageUrls { get; set; } = new();

        public StoreItemViewModel NewItem { get; set; } = new();

        public List<Category> AvailableCategories { get; set; } = new();

        public List<int> SelectedCategoryIds { get; set; } = new();

        public List<StoreHourViewModel> Hours { get; set; } = new();
    }
}