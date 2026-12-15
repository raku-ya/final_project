namespace FinalProject.Services
{
    public enum AdminOperationResult
    {
        Succeeded,
        NotFound,
        StoreNotPending,
        StoreNotApproved,
        StoreNotSuspended,
        RejectionReasonRequired,
        ReasonTooLong,
        DuplicateCategoryName
    }
}
