using System.Text.Json.Serialization;

namespace MiniLcm.Models;

public interface IHasCustomFields
{
    /// <summary>
    /// Null means not sent or not known, and an update with null changes nothing. Empty means there are no values,
    /// and an update with it clears them.
    /// </summary>
    CustomFieldValues? CustomFields { get; set; }
}

public class CustomFieldValues
{
    private Dictionary<Guid, RichMultiString> _texts = [];

    /// <summary>By field id. A <see cref="CustomFieldType.SingleText"/> has one writing system: see <see cref="SingleTextWs"/></summary>
    public Dictionary<Guid, RichMultiString> Texts
    {
        get => _texts;
        // The API can send null for one field too
        set => _texts = value?.Where(t => t.Value is not null).ToDictionary() ?? [];
    }

    /// <summary>Null in what an older app stored: not known</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, decimal>? Numbers { get; set; }

    /// <summary>The ids of the items, by field</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, List<Guid>>? Items { get; set; }

    public CustomFieldValues Copy() => new()
    {
        Texts = Texts.ToDictionary(t => t.Key, t => t.Value.Copy()),
        Numbers = Numbers?.ToDictionary(),
        Items = Items?.ToDictionary(i => i.Key, i => new List<Guid>(i.Value)),
    };

    public Guid[] GetReferences() => [.. Texts.Keys.Concat(Numbers?.Keys ?? Enumerable.Empty<Guid>()).Concat(Items?.Keys ?? Enumerable.Empty<Guid>()).Distinct().Order()];

    public void RemoveReference(Guid id)
    {
        Texts.Remove(id);
        Numbers?.Remove(id);
        Items?.Remove(id);
    }

    /// <summary>Changes that are stored for good are applied with this, so what it does can never change</summary>
    public void SetText(CustomFieldDefinition field, WritingSystemId ws, RichString? text)
    {
        var value = Texts.GetValueOrDefault(field.Id) ?? new();
        if (text is null || text.IsEmpty)
        {
            value.Remove(ws);
        }
        else
        {
            if (field.Type == CustomFieldType.SingleText)
            {
                value.Clear();
                text = new RichString([.. text.Copy().Spans.Where(s => !string.IsNullOrEmpty(s.Text))]);
                text.EnsureWs(ws);
                ws = SingleTextWs(text);
            }
            value[ws] = field.Type == CustomFieldType.PlainMultiText ? new RichString(text.GetPlainText(), ws) : text.Copy();
        }
        if (value.Count == 0) Texts.Remove(field.Id);
        else Texts[field.Id] = value;
    }

    /// <summary>
    /// FieldWorks stores no language beside a <see cref="CustomFieldType.SingleText"/>, and drops empty parts.
    /// So it is in the language of its first part with text.
    /// </summary>
    public static WritingSystemId SingleTextWs(RichString text) => text.Spans.First(s => !string.IsNullOrEmpty(s.Text)).Ws;

    /// <summary>
    /// What to set to get from <paramref name="before"/> to <paramref name="after"/>. Nothing when either is null:
    /// comparing with an unknown value would look like adding or clearing every text.
    /// </summary>
    public static CustomFieldText[] Diff(CustomFieldValues? before, CustomFieldValues? after)
    {
        if (before is null || after is null) return [];
        List<CustomFieldText> changes = [];
        foreach (var fieldId in before.Texts.Keys.Union(after.Texts.Keys).Order())
        {
            var beforeText = before.Texts.GetValueOrDefault(fieldId) ?? new();
            var afterText = after.Texts.GetValueOrDefault(fieldId) ?? new();
            changes.AddRange(beforeText.Keys.Where(ws => !afterText.ContainsKey(ws)).Select(ws => new CustomFieldText(fieldId, ws, null)));
            changes.AddRange(afterText.Where(t => !beforeText.TryGetValue(t.Key, out var old) || !old.Equals(t.Value))
                .Select(t => new CustomFieldText(fieldId, t.Key, t.Value)));
        }
        return [.. changes];
    }

    /// <summary>What to set on a new object</summary>
    public static CustomFieldText[] All(CustomFieldValues? values) => Diff(new(), values);
}

/// <param name="Text">Null or empty clears it</param>
public record CustomFieldText(Guid FieldId, WritingSystemId Ws, RichString? Text)
{
    public RichString? Text { get; init; } = WithWs(Text, Ws);

    private static RichString? WithWs(RichString? text, WritingSystemId ws)
    {
        text?.EnsureWs(ws);
        return text;
    }
}
