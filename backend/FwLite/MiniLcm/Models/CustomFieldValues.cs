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

    /// <summary>
    /// By field id, for the types that FieldWorks keeps as a whole number: Integer and GenDate, see <see cref="GenDateNumber"/>.
    /// 0 is left out: FieldWorks writes it for every object that has no value, so there it means both
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, int>? Numbers { get; set; }

    /// <summary>By field id, for fields that take their values from a list: the ids of the items, in the order of the ids, because FieldWorks keeps none</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, Guid[]>? Items { get; set; }

    public CustomFieldValues Copy() => new()
    {
        Texts = Texts.ToDictionary(t => t.Key, t => t.Value.Copy()),
        Numbers = Numbers?.ToDictionary(),
        Items = Items?.ToDictionary(i => i.Key, i => i.Value.ToArray())
    };

    /// <summary>The fields and the list items, so that deleting either takes it out here</summary>
    public Guid[] GetReferences() =>
        [.. Texts.Keys.Concat(Numbers?.Keys ?? Enumerable.Empty<Guid>()).Concat(Items?.SelectMany(i => i.Value.Append(i.Key)) ?? []).Distinct().Order()];

    public void RemoveReference(Guid id)
    {
        Texts.Remove(id);
        SetNumber(id, null);
        if (Items is null) return;
        Items.Remove(id);
        foreach (var (fieldId, items) in Items.Where(i => i.Value.Contains(id)).ToArray()) SetItems(fieldId, items.Where(i => i != id));
        if (Items?.Count == 0) Items = null;
    }

    /// <summary>Changes that are stored for good are applied with this, so what it does can never change</summary>
    public void SetNumber(Guid fieldId, int? number)
    {
        if (number is null or 0) Numbers?.Remove(fieldId);
        else (Numbers ??= [])[fieldId] = number.Value;
        if (Numbers?.Count == 0) Numbers = null;
    }

    /// <summary>Changes that are stored for good are applied with this, so what it does can never change</summary>
    public void SetItems(Guid fieldId, IEnumerable<Guid> items)
    {
        Guid[] sorted = [.. items.Distinct().Order()];
        if (sorted.Length == 0) Items?.Remove(fieldId);
        else (Items ??= [])[fieldId] = sorted;
        if (Items?.Count == 0) Items = null;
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
