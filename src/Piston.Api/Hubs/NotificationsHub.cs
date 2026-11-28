using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Piston.Infrastructure.Services;

namespace Piston.Api.Hubs;

/// <summary>
/// The live channel to every open screen (/hubs/notifications). Clients only listen: the server pushes job
/// progress, dashboard and booking changes. A JWT is required; browsers cannot send headers on a WebSocket,
/// so the token also arrives as ?access_token=… (see AuthenticationSetup). Messages go to Clients.User(id),
/// which reaches every connection of that one owner and nobody else.
/// </summary>
[Authorize]
public sealed class NotificationsHub : Hub;

/// <summary>SignalR's "user" is the JWT "sub" claim (our user id), so Clients.User(ownerId) works.</summary>
public sealed class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirst(CurrentUser.UserIdClaim)?.Value;
}
