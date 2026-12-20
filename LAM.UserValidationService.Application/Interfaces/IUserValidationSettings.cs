namespace LAM.UserValidationService.Application.Interfaces;

public sealed class UserValidationSettings
{
    public const string SectionName = "UserValidationSettings";

    public int BatchSize { get; init; } = 500;
    public int MaxDegreeOfParallelism { get; init; } = 10;
    public int LdapTimeoutSeconds { get; init; } = 30;
    public int MaxRetryAttempts { get; init; } = 3;
    public int ProgressUpdateInterval { get; init; } = 1;
    public bool UseDummyAd { get; init; }
}
