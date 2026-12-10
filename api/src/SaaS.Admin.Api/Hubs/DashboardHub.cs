using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SaaS.Admin.Api.Hubs;

/// <summary>Real-time dashboard feed (SignalR). Clients join their tenant group from the tid claim.</summary>
[Authorize]
public class DashboardHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var tid = Context.User?.FindFirst("tid")?.Value;
        if (tid is not null) await Groups.AddToGroupAsync(Context.ConnectionId, $"tenant-{tid}");
        await base.OnConnectedAsync();
    }
}
