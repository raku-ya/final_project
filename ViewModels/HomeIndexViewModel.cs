using System.Collections.Generic;

namespace FinalProject.Models.ViewModels
{
    public class HomeIndexViewModel
    {
        public string? SearchTerm { get; set; }

        // "and" or "or"
        public string CategoryMatchMode { get; set; } = "or";

        // "name", "open", "rating", or "stall"
        public string SortBy { get; set; } = "name";

        public List<PublicStoreViewModel> Stores { get; set; } = new();
        public List<CategoryFilterOptionViewModel> Categories { get; set; } = new();
    }

    public class CategoryFilterOptionViewModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        // "", "include", or "exclude"
        public string Selection { get; set; } = "";
    }
}