using LexBoxApi.Auth.Attributes;
using LexCore.Auth;
using LexCore.ServiceInterfaces;
using Microsoft.AspNetCore.SignalR;
using MiniLcm.Push;

namespace LexBoxApi.Hub;

public class CrdtProjectChangeHub(IPermissionService permissionService) : Hub<IProjectChangeHubClient>, IProjectChangeHubServer
{
    public static string ProjectGroup(Guid projectId) => $"project-{projectId}";

    // Since .NET 11 a hub method without an auth attribute gets the fallback policy, which refuses FW Lite's OAuth token
    [RequireScope(LexboxAuthScope.SendAndReceive)]
    public async Task ListenForProjectChanges(Guid projectId)
    {
        await permissionService.AssertCanDownloadProject(projectId);
        await Groups.AddToGroupAsync(Context.ConnectionId, ProjectGroup(projectId));
    }
}
