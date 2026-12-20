using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LAM.UserValidationService.Infrastructure.SignalR;

[Authorize]
public sealed class UserValidationHub : Hub
{
    public async Task SubscribeToJob(string jobId)
    {
        if (string.IsNullOrWhiteSpace(jobId))
            throw new HubException("JobId is required.");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"job:{jobId}");
    }

    public async Task UnsubscribeFromJob(string jobId)
    {
        if (!string.IsNullOrWhiteSpace(jobId))
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"job:{jobId}");
    }
}
