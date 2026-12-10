using Microsoft.AspNetCore.SignalR;

namespace FraudShield.Api.Hubs;

public class FraudHub : Hub
{
    public async Task JoinSocRoom()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, "soc-analysts");
    }
}
