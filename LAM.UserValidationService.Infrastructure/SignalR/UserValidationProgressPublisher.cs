using LAM.UserValidationService.Application.Interfaces;
using LAM.UserValidationService.Domain.Models;
using Microsoft.AspNetCore.SignalR;

namespace LAM.UserValidationService.Infrastructure.SignalR;

public sealed class UserValidationProgressPublisher : IUserValidationProgressPublisher
{
    private readonly IHubContext<UserValidationHub> _hubContext;

    public UserValidationProgressPublisher(IHubContext<UserValidationHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task PublishAsync(
        UserValidationProgress progress,
        CancellationToken cancellationToken)
        => _hubContext.Clients
            .Group($"job:{progress.JobId}")
            .SendAsync("UserValidationProgress", progress, cancellationToken);
}
