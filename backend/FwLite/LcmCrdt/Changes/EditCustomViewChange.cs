using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class EditCustomViewChange : EditChange<CustomView>, ISelfNamedType<EditCustomViewChange>
{
    /// <param name="before">What the user edited: read-only marks that are the same are left out, so that somebody else's stay</param>
    [SetsRequiredMembers]
    public EditCustomViewChange(Guid entityId, CustomView customView, CustomView? before = null) : base(entityId)
    {
        Name = customView.Name;
        Base = customView.Base;
        EntryFields = ReadOnlyFields.Without(customView.EntryFields);
        ReadOnlyEntryFields = ReadOnlyFields.IdsIfChanged(customView.EntryFields, before?.EntryFields);
        SenseFields = ReadOnlyFields.Without(customView.SenseFields);
        ReadOnlySenseFields = ReadOnlyFields.IdsIfChanged(customView.SenseFields, before?.SenseFields);
        ExampleFields = ReadOnlyFields.Without(customView.ExampleFields);
        ReadOnlyExampleFields = ReadOnlyFields.IdsIfChanged(customView.ExampleFields, before?.ExampleFields);
        Vernacular = customView.Vernacular;
        Analysis = customView.Analysis;
    }

    [JsonConstructor]
    private EditCustomViewChange(Guid entityId) : base(entityId)
    {
    }

    public required string Name { get; set; }
    public required ViewBase Base { get; set; }
    public required ViewField[] EntryFields { get; set; }
    public required ViewField[] SenseFields { get; set; }
    public required ViewField[] ExampleFields { get; set; }
    public ViewWritingSystem[]? Vernacular { get; set; }
    public ViewWritingSystem[]? Analysis { get; set; }

    /// <summary>
    /// The ids of the fields that can't be edited in the view. Left out means unchanged: an app that doesn't know this member
    /// sends the whole view without it. It isn't inside <see cref="EntryFields"/>, because such an app keeps members it doesn't
    /// know only when they are on the change itself. Anything else that gets added to a field needs members like these
    /// and, as these have, a model version that lists both changes again.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? ReadOnlyEntryFields { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? ReadOnlySenseFields { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? ReadOnlyExampleFields { get; set; }

    public override ValueTask ApplyChange(CustomView entity, IChangeContext context)
    {
        entity.Name = Name;
        entity.Base = Base;
        entity.EntryFields = ReadOnlyFields.With(EntryFields, ReadOnlyEntryFields ?? ReadOnlyFields.Ids(entity.EntryFields));
        entity.SenseFields = ReadOnlyFields.With(SenseFields, ReadOnlySenseFields ?? ReadOnlyFields.Ids(entity.SenseFields));
        entity.ExampleFields = ReadOnlyFields.With(ExampleFields, ReadOnlyExampleFields ?? ReadOnlyFields.Ids(entity.ExampleFields));
        entity.Vernacular = Vernacular;
        entity.Analysis = Analysis;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Between <see cref="ViewField.IsReadOnly"/> on the view and the lists of ids in the changes</summary>
internal static class ReadOnlyFields
{
    public static string[] Ids(ViewField[] fields) => [.. fields.Where(f => f.IsReadOnly).Select(f => f.FieldId)];

    public static string[]? IdsOrNull(ViewField[] fields) => Ids(fields) is { Length: > 0 } ids ? ids : null;

    public static string[]? IdsIfChanged(ViewField[] fields, ViewField[]? before)
    {
        var ids = Ids(fields);
        if (before is null) return ids;
        // Hiding a marked field drops its mark by itself. Sending the list for that would undo marks made on another device
        var stillShown = Ids(before).Where(id => fields.Any(f => f.FieldId == id));
        return ids.ToHashSet().SetEquals(stillShown) ? null : ids;
    }

    public static ViewField[] Without(ViewField[] fields) => With(fields, null);

    public static ViewField[] With(ViewField[] fields, string[]? readOnlyIds) =>
        [.. fields.Select(f => new ViewField { FieldId = f.FieldId, IsReadOnly = readOnlyIds?.Contains(f.FieldId) ?? false })];
}
