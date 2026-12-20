using Hangfire;
using LAM.UserValidationService.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LAM.UserValidationService.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class UserValidationController : ControllerBase
{
    private readonly IUserValidationRepository _repository;

    public UserValidationController(IUserValidationRepository repository)
    {
        _repository = repository;
    }

    [HttpPost("Start")]
    [ProducesResponseType(typeof(StartUserValidationResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Start(
        [FromBody] StartUserValidationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.UvSub <= 0)
            return BadRequest(new { message = "uvSub must be greater than zero." });

        if (await _repository.HasActiveJobAsync(request.UvSub, cancellationToken))
            return Conflict(new { message = "An active validation job already exists for this UV_SUB." });

        var jobId = Guid.NewGuid().ToString("N");
        BackgroundJob.Enqueue<IUserValidationJob>(
            job => job.ExecuteAsync(jobId, request.UvSub, CancellationToken.None));

        return Accepted(new StartUserValidationResponse(
            jobId,
            "User validation job started successfully",
            "Processing"));
    }

    [HttpGet("Status/{jobId}")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Status(
        string jobId,
        CancellationToken cancellationToken)
    {
        var progress = await _repository.GetProgressAsync(jobId, cancellationToken);
        return progress is null
            ? NotFound(new { message = "Job progress was not found." })
            : Ok(progress);
    }
}

public sealed record StartUserValidationRequest(int UvSub);

public sealed record StartUserValidationResponse(
    string JobId,
    string Message,
    string Status);
