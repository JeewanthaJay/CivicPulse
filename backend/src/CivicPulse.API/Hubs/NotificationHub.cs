using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CivicPulse.API.Hubs;

/// <summary>
/// Authenticated realtime notification hub. Clients only ever receive messages addressed to their own user id
/// (see <c>SignalRRealtimeNotifier</c> and <c>SubClaimUserIdProvider</c>); no client-to-client messaging is exposed.
/// </summary>
[Authorize]
public sealed class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();
    }
}
