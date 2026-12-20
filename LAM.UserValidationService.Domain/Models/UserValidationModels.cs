namespace LAM.UserValidationService.Domain.Models;

public sealed record EmployeeRecord(string EmployeeId, string Domain);

public sealed record AdDomainConfiguration(
    int Id,
    string UserId,
    string Password,
    int LdapPort,
    string Domain,
    string? EmployeeRange,
    string? DomainInRepository,
    bool IsCancelled);

public sealed record ReportingAuthorityDetails(
    string? EmployeeId,
    string? Name,
    string? Email,
    string? Grade,
    string? Group,
    string? Designation);

public sealed record ValidatedEmployeeDetails
{
    public required string EmployeeId { get; init; }
    public required string Domain { get; init; }
    public string? DisplayName { get; init; }
    public string? Department { get; init; }
    public string? Grade { get; init; }
    public string? Group { get; init; }
    public string? Designation { get; init; }
    public string? EmailAddress { get; init; }
    public string? LoginName { get; init; }
    public ReportingAuthorityDetails? ReportingAuthority { get; init; }
}

public sealed record EmployeeLookupFailure(string EmployeeId, string Domain, string Category, string Reason);

public sealed record EmployeeLookupResult(
    ValidatedEmployeeDetails? Employee,
    EmployeeLookupFailure? Failure);

public sealed record UserValidationProgress
{
    public required string JobId { get; init; }
    public int UV_SUB { get; init; }
    public int TotalRecords { get; init; }
    public int ProcessedRecords { get; init; }
    public int SuccessfulRecords { get; init; }
    public int FailedRecords { get; init; }
    public int PendingRecords { get; init; }
    public string? CurrentDomain { get; init; }
    public int ProcessingPercentage { get; init; }
    public string JobStatus { get; init; } = "Queued";
    public DateTimeOffset? StartedDate { get; init; }
    public DateTimeOffset? CompletedDate { get; init; }
    public DateTimeOffset? LastUpdatedDate { get; init; }
    public string? ErrorMessage { get; init; }
}
