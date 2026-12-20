namespace LAM.UserValidationService.Domain.Models;

public static class JobStatus
{
    public const string Queued = "Queued";
    public const string Processing = "Processing";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string PartiallyCompleted = "PartiallyCompleted";
}
