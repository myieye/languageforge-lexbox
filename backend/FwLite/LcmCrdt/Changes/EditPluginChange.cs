using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using MiniLcm.Media;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class EditPluginChange : EditChange<Plugin>, ISelfNamedType<EditPluginChange>
{
    [SetsRequiredMembers]
    public EditPluginChange(Guid entityId, Plugin plugin) : base(entityId)
    {
        Name = plugin.Name;
        Description = plugin.Description;
        MediaUri = plugin.MediaUri;
        FileSize = plugin.FileSize;
        Permissions = plugin.Permissions;
        Contexts = plugin.Contexts;
        Requires = plugin.Requires;
        ApiVersion = plugin.ApiVersion;
    }

    [JsonConstructor]
    private EditPluginChange(Guid entityId) : base(entityId)
    {
    }

    public required string Name { get; set; }
    public string? Description { get; set; }
    public required MediaUri MediaUri { get; set; }
    public long FileSize { get; set; }
    public string[] Permissions { get; set; } = [];
    public string[] Contexts { get; set; } = [];
    public string[] Requires { get; set; } = [];
    // Null in edits from apps that predate the field. Their plugin files are API 1; a rename keeps the stored version.
    public int? ApiVersion { get; set; }

    public override ValueTask ApplyChange(Plugin entity, IChangeContext context)
    {
        entity.ApiVersion = ApiVersion ?? (MediaUri == entity.MediaUri ? entity.ApiVersion : 1);
        entity.Name = Name;
        entity.Description = Description;
        entity.MediaUri = MediaUri;
        entity.FileSize = FileSize;
        entity.Permissions = Permissions;
        entity.Contexts = Contexts;
        entity.Requires = Requires;
        return ValueTask.CompletedTask;
    }
}
