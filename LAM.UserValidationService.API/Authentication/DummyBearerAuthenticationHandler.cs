using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace LAM.UserValidationService.API.Authentication;

public sealed class DummyBearerAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IConfiguration _configuration;

    public DummyBearerAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IConfiguration configuration)
        : base(options, logger, encoder)
    {
        _configuration = configuration;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authorization = Request.Headers.Authorization.ToString();
        var expectedToken = _configuration["Authentication:DummyToken"] ?? "dummy";

        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(AuthenticateResult.NoResult());

        var presentedToken = authorization["Bearer ".Length..].Trim();
        if (!string.Equals(presentedToken, expectedToken, StringComparison.Ordinal))
            return Task.FromResult(AuthenticateResult.Fail("Invalid dummy bearer token."));

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "dummy-user"),
            new Claim(ClaimTypes.NameIdentifier, "dummy-user"),
            new Claim(ClaimTypes.Role, "UserValidationTester")
        };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
