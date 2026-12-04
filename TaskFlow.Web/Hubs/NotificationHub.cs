using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace TaskFlow.Web.Hubs;

// One hub for every signed-in user. ASP.NET Core's default user-id
// provider maps a connection to ClaimTypes.NameIdentifier (the Identity
// user id), so the server addresses one user with Clients.User(userId)
// and every open tab of that user receives the message.
[Authorize]
public class NotificationHub : Hub
{
}
