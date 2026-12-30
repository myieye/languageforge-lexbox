using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class CreateCustomViewChange : CreateChange<CustomView>, ISelfNamedType<CreateCustomViewChange>
{
    public CreateCustomViewChange(Guid entityId, CustomView customView) : base(entityId)
    {
        Name = customView.Name;
        Base = customView.Base;
        EntryFields = ReadOnlyFields.Without(customView.EntryFields);
        ReadOnlyEntryFields = ReadOnlyFields.IdsOrNull(customView.EntryFields);
        SenseFields = ReadOnlyFields.Without(customView.SenseFields);
        ReadOnlySenseFields = ReadOnlyFields.IdsOrNull(customView.SenseFields);
        ExampleFields = ReadOnlyFields.Without(customView.ExampleFields);
        ReadOnlyExampleFields = ReadOnlyFields.IdsOrNull(customView.ExampleFields);
        Vernacular = customView.Vernacular;
        Analysis = customView.Analysis;
    }

    [JsonConstructor]
    public CreateCustomViewChange(Guid entityId) : base(entityId)
    {
    }

    public string Name { get; set; } = string.Empty;
    public ViewBase Base { get; set; }
    public ViewField[] EntryFields { get; set; } = [];
    public ViewField[] SenseFields { get; set; } = [];
    public ViewField[] ExampleFields { get; set; } = [];
    public ViewWritingSystem[]? Vernacular { get; set; }
    public ViewWritingSystem[]? Analysis { get; set; }

    /// <inheritdoc cref="EditCustomViewChange.ReadOnlyEntryFields"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? ReadOnlyEntryFields { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? ReadOnlySenseFields { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? ReadOnlyExampleFields { get; set; }

    public override ValueTask<CustomView> NewEntity(Commit commit, IChangeContext context)
    {
        return ValueTask.FromResult(new CustomView
        {
            Id = EntityId,
            Name = Name,
            Base = Base,
            EntryFields = ReadOnlyFields.With(EntryFields, ReadOnlyEntryFields),
            SenseFields = ReadOnlyFields.With(SenseFields, ReadOnlySenseFields),
            ExampleFields = ReadOnlyFields.With(ExampleFields, ReadOnlyExampleFields),
            Vernacular = Vernacular,
            Analysis = Analysis,
        });
    }
}
