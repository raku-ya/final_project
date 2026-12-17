using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Models.ViewModels;

namespace FinalProject.Services
{
    public class HomeService : IHomeService
    {
        private readonly ApplicationDbContext _context;
        private readonly IFileStorage _fileStorage;
        private readonly ILogger<HomeService> _logger;
        private readonly TimeProvider _timeProvider;

        public HomeService(
            ApplicationDbContext context,
            IFileStorage fileStorage,
            ILogger<HomeService> logger,
            TimeProvider timeProvider)
        {
            _context = context;
            _fileStorage = fileStorage;
            _logger = logger;
            _timeProvider = timeProvider;
        }

        public async Task<StoreApprovalStatus?> GetStoreApprovalStatusAsync(
            string accountId)
        {
            return await _context.Stores
                .Where(store => store.AccountId == accountId)
                .Select(store => (StoreApprovalStatus?)store.ApprovalStatus)
                .FirstOrDefaultAsync();
        }

        public async Task<HomeIndexViewModel> GetIndexViewModelAsync(
            string? searchTerm,
            IEnumerable<string?> categoryFilterValues,
            string? categoryMatchMode,
            string? sortBy = null)
        {
            searchTerm = searchTerm?.Trim() ?? string.Empty;

            var categorySelections = categoryFilterValues
                .Select(ParseCategoryFilter)
                .Where(selection => selection != null)
                .Select(selection => selection!)
                .GroupBy(selection => selection.CategoryId)
                .Select(group => group.First())
                .ToList();

            var matchMode = categoryMatchMode?.ToLowerInvariant();

            if (matchMode != "and" && matchMode != "or")
                matchMode = "or";

            var normalizedSort = sortBy?.ToLowerInvariant();
            if (normalizedSort != "rating" &&
                normalizedSort != "stall" &&
                normalizedSort != "open" &&
                normalizedSort != "name")
            {
                normalizedSort = "name";
            }

            var includedCategoryIds = categorySelections
                .Where(selection => selection.Selection == "include")
                .Select(selection => selection.CategoryId)
                .ToList();

            var excludedCategoryIds = categorySelections
                .Where(selection => selection.Selection == "exclude")
                .Select(selection => selection.CategoryId)
                .ToList();

            var query = _context.Stores
                .AsNoTracking()
                .Where(store => store.ApprovalStatus == StoreApprovalStatus.Approved);

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                query = query.Where(store =>
                    store.Name.Contains(searchTerm) ||
                    (store.Description != null && store.Description.Contains(searchTerm)) ||
                    store.Items.Any(item =>
                        item.IsAvailable && item.Name.Contains(searchTerm)));
            }

            if (includedCategoryIds.Count > 0)
            {
                if (matchMode == "and")
                {
                    query = query.Where(store =>
                        store.StoreCategories.Count(category =>
                            includedCategoryIds.Contains(category.CategoryId))
                        == includedCategoryIds.Count);
                }
                else
                {
                    query = query.Where(store =>
                        store.StoreCategories.Any(category =>
                            includedCategoryIds.Contains(category.CategoryId)));
                }
            }

            if (excludedCategoryIds.Count > 0)
            {
                query = query.Where(store =>
                    !store.StoreCategories.Any(category =>
                        excludedCategoryIds.Contains(category.CategoryId)));
            }

            var stores = await query
                .Include(store => store.StoreCategories)
                    .ThenInclude(category => category.Category)
                .Include(store => store.Ratings)
                .Include(store => store.CoverImageFile)
                .Include(store => store.StoreHours)
                .Include(store => store.Items)
                .OrderBy(store => store.Name)
                .ToListAsync();

            var categories = await _context.Categories
                .AsNoTracking()
                .OrderBy(category => category.Name)
                .ToListAsync();

            var phNow = _timeProvider.GetUtcNow().UtcDateTime.AddHours(8);
            var today = phNow.DayOfWeek;
            var currentTime = TimeOnly.FromDateTime(phNow);

            var storeViewModels = new List<PublicStoreViewModel>();

            foreach (var store in stores)
            {
                var todayHour = store.StoreHours.FirstOrDefault(h => h.DayOfWeek == today);
                bool isOpenNow = todayHour != null &&
                                 !todayHour.IsClosed &&
                                 todayHour.OpenTime.HasValue &&
                                 todayHour.CloseTime.HasValue &&
                                 (todayHour.OpenTime.Value <= todayHour.CloseTime.Value
                                     ? currentTime >= todayHour.OpenTime.Value && currentTime <= todayHour.CloseTime.Value
                                     : currentTime >= todayHour.OpenTime.Value || currentTime <= todayHour.CloseTime.Value);

                var availablePrices = store.Items
                    .Where(item => item.IsAvailable)
                    .Select(item => item.Price)
                    .ToList();

                storeViewModels.Add(new PublicStoreViewModel
                {
                    Id = store.AccountId,
                    Name = store.Name,
                    Description = store.Description,
                    CoverImageUrl = store.CoverImageFile is
                        { Status: StoredFileStatus.Active } coverImage
                        ? (await _fileStorage.GetReadUriAsync(coverImage.BlobName))
                            .ToString()
                        : null,
                    StallNumber = store.StallNumber,
                    AverageRating = store.Ratings.Any()
                        ? store.Ratings.Average(rating => (double)rating.Score)
                        : 0,
                    RatingCount = store.Ratings.Count,
                    Categories = store.StoreCategories
                        .Select(category => category.Category.Name)
                        .ToList(),
                    IsOpenNow = isOpenNow,
                    MinPrice = availablePrices.Count > 0 ? availablePrices.Min() : null,
                    MaxPrice = availablePrices.Count > 0 ? availablePrices.Max() : null
                });
            }

            storeViewModels = normalizedSort switch
            {
                "rating" => storeViewModels
                    .OrderByDescending(s => s.AverageRating)
                    .ThenByDescending(s => s.RatingCount)
                    .ThenBy(s => s.Name)
                    .ToList(),
                "stall" => storeViewModels
                    .OrderBy(s => s.StallNumber ?? int.MaxValue)
                    .ThenBy(s => s.Name)
                    .ToList(),
                "open" => storeViewModels
                    .OrderByDescending(s => s.IsOpenNow)
                    .ThenBy(s => s.Name)
                    .ToList(),
                _ => storeViewModels
                    .OrderBy(s => s.Name)
                    .ToList()
            };

            return new HomeIndexViewModel
            {
                SearchTerm = searchTerm,
                CategoryMatchMode = matchMode,
                SortBy = normalizedSort,
                Categories = categories.Select(category =>
                {
                    var selection = categorySelections
                        .FirstOrDefault(value => value.CategoryId == category.Id);

                    return new CategoryFilterOptionViewModel
                    {
                        Id = category.Id,
                        Name = category.Name,
                        Selection = selection?.Selection ?? ""
                    };
                }).ToList(),
                Stores = storeViewModels
            };
        }

        public async Task<PublicStoreDetailsViewModel?> GetStoreDetailsAsync(
            string id,
            string? customerAccountId)
        {
            var store = await _context.Stores
                .AsNoTracking()
                .Where(store =>
                    store.AccountId == id &&
                    store.ApprovalStatus == StoreApprovalStatus.Approved)
                .Include(store => store.StoreCategories)
                    .ThenInclude(category => category.Category)
                .Include(store => store.Items)
                    .ThenInclude(item => item.ImageFile)
                .Include(store => store.StoreHours)
                .Include(store => store.Ratings)
                    .ThenInclude(rating => rating.Customer)
                .Include(store => store.CoverImageFile)
                .FirstOrDefaultAsync();

            if (store == null)
                return null;

            var myRating = customerAccountId == null
                ? null
                : store.Ratings.FirstOrDefault(
                    rating => rating.CustomerId == customerAccountId);

            return new PublicStoreDetailsViewModel
            {
                Id = store.AccountId,
                Name = store.Name,
                Description = store.Description,
                CoverImageUrl = store.CoverImageFile is
                    { Status: StoredFileStatus.Active } coverImage
                    ? (await _fileStorage.GetReadUriAsync(coverImage.BlobName)).ToString()
                    : null,
                StallNumber = store.StallNumber,
                AverageRating = store.Ratings.Any()
                    ? store.Ratings.Average(rating => (double)rating.Score)
                    : 0,
                RatingCount = store.Ratings.Count,
                Categories = store.StoreCategories
                    .Select(category => category.Category.Name)
                    .ToList(),
                Items = await GetPublicItemsAsync(store.Items),
                Hours = store.StoreHours
                    .OrderBy(hour => hour.DayOfWeek)
                    .Select(hour => new PublicStoreHourViewModel
                    {
                        DayOfWeek = hour.DayOfWeek,
                        IsClosed = hour.IsClosed,
                        OpenTime = hour.OpenTime,
                        CloseTime = hour.CloseTime
                    })
                    .ToList(),
                Ratings = store.Ratings
                    .OrderByDescending(rating => rating.CreatedAt)
                    .Select(rating => new PublicRatingViewModel
                    {
                        CustomerName = rating.Customer.DisplayName,
                        Score = rating.Score,
                        Comment = rating.Comment,
                        CreatedAt = rating.CreatedAt,
                        UpdatedAt = rating.UpdatedAt
                    })
                    .ToList(),
                MyRating = myRating == null
                    ? null
                    : new StoreRatingViewModel
                    {
                        Score = myRating.Score,
                        Comment = myRating.Comment
                    }
            };
        }

        private async Task<List<PublicItemViewModel>> GetPublicItemsAsync(
            IEnumerable<Item> items)
        {
            var viewModels = new List<PublicItemViewModel>();

            foreach (var item in items
                .Where(item => item.IsAvailable)
                .OrderBy(item => item.Name))
            {
                var imageUrl = item.ImageFile is
                    { Status: StoredFileStatus.Active } image
                    ? (await _fileStorage.GetReadUriAsync(image.BlobName)).ToString()
                    : null;

                viewModels.Add(new PublicItemViewModel
                {
                    Id = item.Id,
                    Name = item.Name,
                    Description = item.Description,
                    Price = item.Price,
                    ImageUrl = imageUrl
                });
            }

            return viewModels;
        }

        public async Task<RatingSaveResult> SaveRatingAsync(
            string storeId,
            string customerAccountId,
            int score,
            string? comment)
        {
            var store = await _context.Stores
                .FirstOrDefaultAsync(store =>
                    store.AccountId == storeId &&
                    store.ApprovalStatus == StoreApprovalStatus.Approved);

            if (store == null)
                return RatingSaveResult.StoreNotFound;

            var customer = await _context.Customers
                .FirstOrDefaultAsync(customer =>
                    customer.AccountId == customerAccountId);

            if (customer == null)
                return RatingSaveResult.CustomerNotFound;

            var existingRating = await _context.StoreRatings
                .FirstOrDefaultAsync(rating =>
                    rating.StoreId == store.AccountId &&
                    rating.CustomerId == customer.AccountId);

            if (existingRating == null)
            {
                _context.StoreRatings.Add(new StoreRating
                {
                    StoreId = store.AccountId,
                    CustomerId = customer.AccountId,
                    Score = score,
                    Comment = NormalizeComment(comment),
                    CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
                });
            }
            else
            {
                existingRating.Score = score;
                existingRating.Comment = NormalizeComment(comment);
                existingRating.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
            }

            try
            {
                await _context.SaveChangesAsync();
                return RatingSaveResult.Saved;
            }
            catch (DbUpdateException exception)
            {
                _logger.LogError(
                    exception,
                    "Database failure while saving a customer rating for store {StoreId}.",
                    storeId);

                return RatingSaveResult.SaveFailed;
            }
        }

        private static CategoryFilterSelection? ParseCategoryFilter(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var parts = value.Split(':');

            if (parts.Length != 2 ||
                !int.TryParse(parts[1], out var id) ||
                id <= 0)
            {
                return null;
            }

            var selection = parts[0].ToLowerInvariant();

            if (selection != "include" && selection != "exclude")
                return null;

            return new CategoryFilterSelection(id, selection);
        }

        private static string? NormalizeComment(string? comment)
        {
            return string.IsNullOrWhiteSpace(comment)
                ? null
                : comment.Trim();
        }

        private sealed record CategoryFilterSelection(int CategoryId, string Selection);
    }
}