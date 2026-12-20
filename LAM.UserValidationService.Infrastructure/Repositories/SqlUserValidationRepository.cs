using System.Data;
using System.Xml.Linq;
using Dapper;
using LAM.UserValidationService.Application.Interfaces;
using LAM.UserValidationService.Domain.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace LAM.UserValidationService.Infrastructure.Repositories;

public sealed class SqlUserValidationRepository : IUserValidationRepository
{
    private readonly string _connectionString;

    public SqlUserValidationRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("UserValidation")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:UserValidation is not configured.");
    }

    public async Task<(int RunDate, IReadOnlyList<EmployeeRecord> Employees)> GetEmployeesAsync(
        int uvSub,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var multi = await connection.QueryMultipleAsync(
            "usp_LA_GetValidUserList_New",
            new { UV_SUB = uvSub },
            commandType: CommandType.StoredProcedure);

        var runDateRow = (await multi.ReadAsync<dynamic>()).FirstOrDefault();
        var runDate = runDateRow is null
            ? 0
            : Convert.ToInt32(runDateRow.RunDate);

        var employeeRows = await multi.ReadAsync<EmployeeRecordRow>();
        var employees = employeeRows
            .Where(x => !string.IsNullOrWhiteSpace(x.UV_EMPID))
            .Select(x => new EmployeeRecord(
                x.UV_EMPID.Trim(),
                x.DOMAIN?.Trim() ?? string.Empty))
            .ToArray();

        return (runDate, employees);
    }

    public async Task<AdDomainConfiguration?> GetAdConfigurationAsync(
        string domain,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var row = await connection.QueryFirstOrDefaultAsync<AdConfigurationRow>(
            "usp_LA_AuthGAL_DetailsFromDB",
            new { Domain = domain },
            commandType: CommandType.StoredProcedure);

        if (row is null)
            return null;

        return new AdDomainConfiguration(
            row.Id,
            row.userid ?? string.Empty,
            row.password ?? string.Empty,
            row.ldap_port,
            row.domain ?? domain,
            row.emprange,
            row.domaininrepo,
            row.iscancelled);
    }

    public async Task InsertValidatedEmployeesAsync(
        IReadOnlyList<ValidatedEmployeeDetails> employees,
        CancellationToken cancellationToken)
    {
        var xml = BuildEmployeeXml(employees);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(
            "usp_LA_Insert_UV_RM_Details",
            new { UV_EmployeeXML = xml },
            commandType: CommandType.StoredProcedure,
            commandTimeout: 120);
    }

    public async Task UpsertProgressAsync(
        UserValidationProgress progress,
        CancellationToken cancellationToken)
    {
        const string sql = """
            MERGE dbo.UserValidationJobs AS target
            USING (SELECT @JobId AS JobId) AS source
            ON target.JobId = source.JobId
            WHEN MATCHED THEN UPDATE SET
                UV_SUB = @UV_SUB,
                TotalRecords = @TotalRecords,
                ProcessedRecords = @ProcessedRecords,
                SuccessfulRecords = @SuccessfulRecords,
                FailedRecords = @FailedRecords,
                PendingRecords = @PendingRecords,
                CurrentDomain = @CurrentDomain,
                ProcessingPercentage = @ProcessingPercentage,
                JobStatus = @JobStatus,
                StartedDate = COALESCE(@StartedDate, target.StartedDate),
                CompletedDate = @CompletedDate,
                LastUpdatedDate = @LastUpdatedDate,
                ErrorMessage = @ErrorMessage
            WHEN NOT MATCHED THEN INSERT (
                JobId, UV_SUB, TotalRecords, ProcessedRecords, SuccessfulRecords,
                FailedRecords, PendingRecords, CurrentDomain, ProcessingPercentage,
                JobStatus, StartedDate, CompletedDate, LastUpdatedDate, ErrorMessage)
            VALUES (
                @JobId, @UV_SUB, @TotalRecords, @ProcessedRecords, @SuccessfulRecords,
                @FailedRecords, @PendingRecords, @CurrentDomain, @ProcessingPercentage,
                @JobStatus, @StartedDate, @CompletedDate, @LastUpdatedDate, @ErrorMessage);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(sql, new
        {
            progress.JobId,
            progress.UV_SUB,
            progress.TotalRecords,
            progress.ProcessedRecords,
            progress.SuccessfulRecords,
            progress.FailedRecords,
            progress.PendingRecords,
            progress.CurrentDomain,
            progress.ProcessingPercentage,
            progress.JobStatus,
            progress.StartedDate,
            progress.CompletedDate,
            progress.LastUpdatedDate,
            progress.ErrorMessage
        }, commandTimeout: 30);
    }

    public async Task<UserValidationProgress?> GetProgressAsync(
        string jobId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT JobId, UV_SUB, TotalRecords, ProcessedRecords,
                   SuccessfulRecords, FailedRecords, PendingRecords,
                   CurrentDomain, ProcessingPercentage, JobStatus,
                   StartedDate, CompletedDate, LastUpdatedDate, ErrorMessage
            FROM dbo.UserValidationJobs
            WHERE JobId = @JobId;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var row = await connection.QueryFirstOrDefaultAsync<UserValidationProgressRow>(
            sql,
            new { JobId = jobId });

        if (row is null)
            return null;

        return new UserValidationProgress
        {
            JobId = row.JobId,
            UV_SUB = row.UV_SUB,
            TotalRecords = row.TotalRecords,
            ProcessedRecords = row.ProcessedRecords,
            SuccessfulRecords = row.SuccessfulRecords,
            FailedRecords = row.FailedRecords,
            PendingRecords = row.PendingRecords,
            CurrentDomain = row.CurrentDomain,
            ProcessingPercentage = row.ProcessingPercentage,
            JobStatus = row.JobStatus,
            StartedDate = row.StartedDate,
            CompletedDate = row.CompletedDate,
            LastUpdatedDate = row.LastUpdatedDate,
            ErrorMessage = row.ErrorMessage
        };
    }

    public async Task<bool> HasActiveJobAsync(
        int uvSub,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.UserValidationJobs
                WHERE UV_SUB = @UV_SUB
                  AND JobStatus IN ('Queued', 'Processing')
            ) THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END;
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<bool>(
            sql,
            new { UV_SUB = uvSub });
    }

    public async Task InsertEmployeeFailuresAsync(
        string jobId,
        int uvSub,
        IReadOnlyList<EmployeeLookupFailure> failures,
        CancellationToken cancellationToken)
    {
        if (failures.Count == 0)
            return;

        const string sql = """
            INSERT INTO dbo.UserValidationEmployeeFailures (
                JobId, UV_SUB, EmployeeId, Domain, ErrorCategory, Reason)
            VALUES (
                @JobId, @UV_SUB, NULLIF(@EmployeeId, ''), NULLIF(@Domain, ''),
                @ErrorCategory, @Reason);
            """;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(
            sql,
            failures.Select(failure => new
            {
                JobId = jobId,
                UV_SUB = uvSub,
                EmployeeId = failure.EmployeeId,
                Domain = failure.Domain,
                ErrorCategory = failure.Category,
                Reason = failure.Reason
            }),
            commandTimeout: 30);
    }

    private static string BuildEmployeeXml(IReadOnlyList<ValidatedEmployeeDetails> employees)
    {
        var root = new XElement("UVEmployees");
        foreach (var employee in employees)
        {
            root.Add(new XElement("Employee",
                new XElement("EMPID", employee.EmployeeId),
                new XElement("EMPEMAIL", employee.EmailAddress),
                new XElement("EMPGRADE", employee.Grade),
                new XElement("EMPGROUP", employee.Group),
                new XElement("EMPDESIGNATION", employee.Designation),
                new XElement("EMPDEPARTMENT", employee.Department),
                new XElement("RAID", employee.ReportingAuthority?.EmployeeId),
                new XElement("RANAME", employee.ReportingAuthority?.Name),
                new XElement("RAEMAIL", employee.ReportingAuthority?.Email),
                new XElement("RAGRADE", employee.ReportingAuthority?.Grade),
                new XElement("RAGROUP", employee.ReportingAuthority?.Group),
                new XElement("RADESIGNATION", employee.ReportingAuthority?.Designation),
                new XElement("DOMAIN", employee.Domain)));
        }

        return root.ToString(SaveOptions.DisableFormatting);
    }

    private sealed class EmployeeRecordRow
    {
        public string UV_EMPID { get; init; } = string.Empty;
        public string? DOMAIN { get; init; }
    }

    private sealed class AdConfigurationRow
    {
        public int Id { get; init; }
        public string? userid { get; init; }
        public string? password { get; init; }
        public int ldap_port { get; init; }
        public string? domain { get; init; }
        public string? emprange { get; init; }
        public string? domaininrepo { get; init; }
        public bool iscancelled { get; init; }
    }

    private sealed class UserValidationProgressRow
    {
        public string JobId { get; init; } = string.Empty;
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
}
