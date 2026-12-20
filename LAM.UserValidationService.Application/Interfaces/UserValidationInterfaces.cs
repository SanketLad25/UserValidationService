using LAM.UserValidationService.Domain.Models;

namespace LAM.UserValidationService.Application.Interfaces;

public interface IUserValidationRepository
{
    Task<(int RunDate, IReadOnlyList<EmployeeRecord> Employees)> GetEmployeesAsync(
        int uvSub, CancellationToken cancellationToken);

    Task<AdDomainConfiguration?> GetAdConfigurationAsync(
        string domain, CancellationToken cancellationToken);

    Task InsertValidatedEmployeesAsync(
        IReadOnlyList<ValidatedEmployeeDetails> employees,
        CancellationToken cancellationToken);

    Task UpsertProgressAsync(
        UserValidationProgress progress,
        CancellationToken cancellationToken);

    Task<UserValidationProgress?> GetProgressAsync(
        string jobId, CancellationToken cancellationToken);

    Task<bool> HasActiveJobAsync(
        int uvSub, CancellationToken cancellationToken);

    Task InsertEmployeeFailuresAsync(
        string jobId,
        int uvSub,
        IReadOnlyList<EmployeeLookupFailure> failures,
        CancellationToken cancellationToken);
}

public interface IAdEmployeeLookup
{
    Task<EmployeeLookupResult> LookupAsync(
        EmployeeRecord employee,
        AdDomainConfiguration configuration,
        CancellationToken cancellationToken);
}

public interface IUserValidationProgressPublisher
{
    Task PublishAsync(UserValidationProgress progress, CancellationToken cancellationToken);
}

public interface IUserValidationJob
{
    Task ExecuteAsync(string jobId, int uvSub, CancellationToken cancellationToken);
}
