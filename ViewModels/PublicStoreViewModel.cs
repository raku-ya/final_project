using System;
using System.Collections.Generic;

namespace FinalProject.Models.ViewModels
{
    public class PublicStoreViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? CoverImageUrl { get; set; }
        public int? StallNumber { get; set; }
        public double AverageRating { get; set; }
        public int RatingCount { get; set; }
        public List<string> Categories { get; set; } = new();
        public bool IsOpenNow { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
    }

    public class PublicStoreDetailsViewModel : PublicStoreViewModel
    {
        public List<PublicItemViewModel> Items { get; set; } = new();
        public List<PublicStoreHourViewModel> Hours { get; set; } = new();

        public List<PublicRatingViewModel> Ratings { get; set; } = new();

        public StoreRatingViewModel? MyRating { get; set; }
    }

    public class PublicItemViewModel
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public string? ImageUrl { get; set; }
    }

    public class PublicStoreHourViewModel
    {
        public DayOfWeek DayOfWeek { get; set; }
        public bool IsClosed { get; set; }
        public TimeOnly? OpenTime { get; set; }
        public TimeOnly? CloseTime { get; set; }
    }
}