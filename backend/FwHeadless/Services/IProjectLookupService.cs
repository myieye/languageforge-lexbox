namespace FwHeadless.Services;

public interface IProjectLookupService
{
    ValueTask<string?> GetProjectCode(Guid projectId);
    Task<Dictionary<Guid, string>> GetProjectCodes(IReadOnlyCollection<Guid> projectIds);
    Task<Guid?> GetProjectId(string projectCode);
    Task<bool> ProjectExists(Guid projectId);
    Task<bool> IsCrdtProject(Guid projectId);
    /// <summary>From before our copy of the repository is deleted until the repository on Lexbox was replaced</summary>
    Task<bool> IsBeingReset(Guid projectId);
}
