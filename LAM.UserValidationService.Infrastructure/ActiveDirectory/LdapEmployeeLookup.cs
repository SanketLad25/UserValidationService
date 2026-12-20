using System.Net;
using System.Text;
using LAM.UserValidationService.Application.Interfaces;
using LAM.UserValidationService.Domain.Models;
using System.DirectoryServices.Protocols;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LAM.UserValidationService.Infrastructure.ActiveDirectory;

public sealed class LdapEmployeeLookup : IAdEmployeeLookup
{
    private readonly ILogger<LdapEmployeeLookup> _logger;
    private readonly UserValidationSettings _settings;

    public LdapEmployeeLookup(
        ILogger<LdapEmployeeLookup> logger,
        IOptions<UserValidationSettings> options)
    {
        _logger = logger;
        _settings = options.Value;
    }

    public async Task<EmployeeLookupResult> LookupAsync(
        EmployeeRecord employee,
        AdDomainConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (_settings.UseDummyAd)
        {
            var dummyEmployee = new ValidatedEmployeeDetails
            {
                EmployeeId = employee.EmployeeId,
                Domain = employee.Domain,
                DisplayName = $"Dummy Employee {employee.EmployeeId}",
                Department = "Information Technology",
                Grade = "G5",
                Group = "IT",
                Designation = "Software Engineer",
                EmailAddress = $"{employee.EmployeeId}@example.com",
                LoginName = employee.EmployeeId,
                ReportingAuthority = new ReportingAuthorityDetails(
                    "RA100",
                    "Dummy Reporting Authority",
                    "ra100@example.com",
                    "G7",
                    "Management",
                    "Manager")
            };
            return new EmployeeLookupResult(dummyEmployee, null);
        }

        if (configuration.IsCancelled)
            return Failure(employee, "DomainConfiguration", "Domain configuration is cancelled");

        for (var attempt = 1; attempt <= _settings.MaxRetryAttempts; attempt++)
        {
            try
            {
                return await Task.Run(
                    () => LookupCoreAsync(employee, configuration),
                    cancellationToken).WaitAsync(
                        TimeSpan.FromSeconds(_settings.LdapTimeoutSeconds),
                        cancellationToken);
            }
            catch (LdapException exception) when (IsTransient(exception) &&
                                                   attempt < _settings.MaxRetryAttempts)
            {
                _logger.LogWarning(
                    exception,
                    "Temporary LDAP failure for employee {EmployeeId} in domain {Domain}; retry {Attempt}",
                    employee.EmployeeId,
                    employee.Domain,
                    attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }
            catch (LdapException exception)
            {
                return Failure(employee,
                    "LdapConnection",
                    $"LDAP search failed: {exception.ErrorCode}");
            }
            catch (TimeoutException)
            {
                return Failure(employee, "LdapTimeout", "LDAP operation timed out");
            }
        }

        return Failure(employee, "LdapFailure", "LDAP lookup failed after retries");
    }

    private EmployeeLookupResult LookupCoreAsync(
        EmployeeRecord employee,
        AdDomainConfiguration configuration)
    {
        var server = $"LDAP://{configuration.Domain}:{configuration.LdapPort}";
        using var connection = new LdapConnection(
            new LdapDirectoryIdentifier(configuration.Domain, configuration.LdapPort),
            new NetworkCredential(configuration.UserId, configuration.Password, configuration.Domain),
            AuthType.Negotiate);

        connection.SessionOptions.ProtocolVersion = 3;
        connection.Timeout = TimeSpan.FromSeconds(_settings.LdapTimeoutSeconds);
        connection.Bind();

        var searchBase = ResolveSearchBase(configuration);
        var escapedEmployeeId = EscapeFilterValue(employee.EmployeeId);
        var request = new SearchRequest(
            searchBase,
            $"(&(objectClass=user)(sAMAccountName={escapedEmployeeId}))",
            SearchScope.Subtree,
            "cn",
            "displayName",
            "department",
            "title",
            "department",
            "group",
            "grade",
            "mail",
            "sAMAccountName",
            "manager");

        var response = (SearchResponse)connection.SendRequest(request);
        if (response.Entries.Count == 0)
            return Failure(employee, "EmployeeNotFound", "Employee was not found in AD");

        var entry = response.Entries[0];
        var managerDn = GetString(entry, "manager");
        ReportingAuthorityDetails? authority = null;

        if (!string.IsNullOrWhiteSpace(managerDn))
        {
            var managerRequest = new SearchRequest(
                managerDn,
                "(objectClass=user)",
                SearchScope.Base,
                "employeeID",
                "displayName",
                "mail",
                "grade",
                "group",
                "title",
                "sAMAccountName");
            var managerResponse = (SearchResponse)connection.SendRequest(managerRequest);
            if (managerResponse.Entries.Count > 0)
            {
                var manager = managerResponse.Entries[0];
                authority = new ReportingAuthorityDetails(
                    GetString(manager, "employeeID"),
                    GetString(manager, "displayName"),
                    GetString(manager, "mail"),
                    GetString(manager, "grade"),
                    GetString(manager, "group"),
                    GetString(manager, "title"));
            }
        }

        var result = new ValidatedEmployeeDetails
        {
            EmployeeId = employee.EmployeeId,
            Domain = employee.Domain,
            DisplayName = GetString(entry, "displayName"),
            Department = GetString(entry, "department"),
            Grade = GetString(entry, "grade"),
            Group = GetString(entry, "group"),
            Designation = GetString(entry, "title"),
            EmailAddress = GetString(entry, "mail"),
            LoginName = GetString(entry, "sAMAccountName"),
            ReportingAuthority = authority
        };

        return new EmployeeLookupResult(result, null);
    }

    private static EmployeeLookupResult Failure(
        EmployeeRecord employee,
        string category,
        string reason)
        => new(null, new EmployeeLookupFailure(
            employee.EmployeeId,
            employee.Domain,
            category,
            reason));

    private static bool IsTransient(LdapException exception)
    {
        return exception.ErrorCode is 0x51 or 0x52 or 0x55 or 0x56;
    }

    private static string ResolveSearchBase(AdDomainConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration.DomainInRepository))
            return configuration.DomainInRepository;

        var parts = configuration.Domain
            .Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(",", parts.Select(part => $"DC={part}"));
    }

    private static string? GetString(SearchResultEntry entry, string attribute)
    {
        return entry.Attributes.Contains(attribute)
            ? entry.Attributes[attribute]?.GetValues(typeof(string)).Cast<string>().FirstOrDefault()
            : null;
    }

    private static string EscapeFilterValue(string value)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            switch (character)
            {
                case '\\': escaped.Append("\\5c"); break;
                case '*': escaped.Append("\\2a"); break;
                case '(' : escaped.Append("\\28"); break;
                case ')' : escaped.Append("\\29"); break;
                case '\0': escaped.Append("\\00"); break;
                default: escaped.Append(character); break;
            }
        }
        return escaped.ToString();
    }
}
