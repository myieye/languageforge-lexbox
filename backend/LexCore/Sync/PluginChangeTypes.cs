using System.Collections.Frozen;

namespace LexCore.Sync;

/// <summary>
/// The <c>$type</c> of each FW Lite change that adds, edits or deletes a plugin. Only project managers may make them.
/// Listed here because Lexbox can't reference LcmCrdt's change classes.
/// </summary>
public static class PluginChangeTypes
{
    public const string Create = "CreatePluginChange";
    public const string Edit = "EditPluginChange";
    public const string Delete = "delete:Plugin";

    public static readonly FrozenSet<string> All = FrozenSet.Create(Create, Edit, Delete);
}
