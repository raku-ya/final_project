namespace FinalProject.Services
{
    public enum StoreOperationStatus
    {
        Succeeded,
        NotFound,
        InvalidCategories,
        InvalidHours,
        InvalidHour
    }

    public sealed record StoreOperationResult(
        StoreOperationStatus Status,
        DayOfWeek? InvalidDayOfWeek = null);
}
