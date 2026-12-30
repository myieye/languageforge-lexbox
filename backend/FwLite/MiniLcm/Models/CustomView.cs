using System.Text.Json.Serialization;

namespace MiniLcm.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ViewBase { FwLite, FieldWorks }

public class ViewField
{
    public required string FieldId { get; set; }
    /// <summary>
    /// The view shows the field, but it can't be edited there. This guides people, it isn't a permission: they can choose another view.
    /// The change has it in a member of its own (see EditCustomViewChange), and so must anything else that is added here.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsReadOnly { get; set; }

    public ViewField Copy()
    {
        return new ViewField
        {
            FieldId = FieldId,
            IsReadOnly = IsReadOnly
        };
    }
}

public class ViewWritingSystem
{
    public required WritingSystemId WsId { get; set; }
    // Future possibilities: IsReadOnly etc.

    public ViewWritingSystem Copy()
    {
        return new ViewWritingSystem
        {
            WsId = WsId
        };
    }
}

public record CustomView : IObjectWithId<CustomView>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public required string Name { get; set; }
    public ViewBase Base { get; set; }

    // Visibility = presence in the array. The order of custom fields ("custom-" and the id of the definition) counts.
    // That of the built-in fields is ignored; builtin order is used, and the custom fields come after them.
    // If view-level ordering is desired, an explicit flag should be introduced on the view,
    // since project-level field ordering is more likely.
    public ViewField[] EntryFields { get; set; } = [];
    public ViewField[] SenseFields { get; set; } = [];
    public ViewField[] ExampleFields { get; set; } = [];

    // Visibility = presence in the array. WS order comes from the project.
    // If view-level WS ordering were introduced, it should probably propagate to views,
    // so an explicit flag would be appropriate.
    public ViewWritingSystem[]? Vernacular { get; set; } // null = inherit project defaults
    public ViewWritingSystem[]? Analysis { get; set; } // null = inherit project defaults

    public Guid[] GetReferences()
    {
        return [];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public CustomView Copy()
    {
        return new CustomView
        {
            Id = Id,
            DeletedAt = DeletedAt,
            Name = Name,
            Base = Base,
            EntryFields = [.. EntryFields.Select(f => f.Copy())],
            SenseFields = [.. SenseFields.Select(f => f.Copy())],
            ExampleFields = [.. ExampleFields.Select(f => f.Copy())],
            Vernacular = Vernacular is null ? null : [.. Vernacular.Select(ws => ws.Copy())],
            Analysis = Analysis is null ? null : [.. Analysis.Select(ws => ws.Copy())]
        };
    }
}
