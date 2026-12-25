using System.Security.Cryptography;
using System.Text;

namespace SyncChecks.GeneratedProjects;

/// <summary>Ids that are the same every time a project is generated.</summary>
public static class StableGuids
{
    public static Guid For(string name) => new(MD5.HashData(Encoding.UTF8.GetBytes(name)));
}
