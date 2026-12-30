using System.Globalization;
using FwDataMiniLcmBridge.Api.UpdateProxy;
using MiniLcm.Exceptions;
using MiniLcm.Filtering;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Api;

public partial class FwDataMiniLcmApi
{
    /// <summary>
    /// The sync and the import switch it on for their own instance. See <see cref="FwDataBridgeReadCustomFieldValues"/>
    /// </summary>
    public bool ReadCustomFieldValues { get; set; } = config.Value.ReadCustomFieldValues;

    public IAsyncEnumerable<CustomFieldDefinition> GetCustomFieldDefinitions()
    {
        return AllCustomFields()
            .Select(f => f.Definition)
            .ToAsyncEnumerable();
    }

    public Task CreateCustomFieldDefinition(CustomFieldDefinition definition) => throw DefinitionsAreReadOnly();
    public Task UpdateCustomFieldDefinition(CustomFieldDefinition definition) => throw DefinitionsAreReadOnly();
    public Task DeleteCustomFieldDefinition(Guid id) => throw DefinitionsAreReadOnly();

    private static NotSupportedException DefinitionsAreReadOnly() => new("Custom fields can only be created, changed and deleted in FieldWorks");

    public Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        if (!Cache.ServiceLocator.ObjectRepository.TryGetObject(objectId, out var obj) || obj.ClassName != CustomFieldClass.Of<T>())
            throw NotFoundException.ForType<T>(objectId);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Set Custom Fields",
            "Revert Custom Fields",
            Cache.ServiceLocator.ActionHandler,
            () => WriteCustomFieldTexts(obj, texts));
        return Task.CompletedTask;
    }

    /// <summary>Not cached: the numeric ids can change when FieldWorks's fields do</summary>
    private IEnumerable<(CustomFieldDefinition Definition, int Flid)> CustomFields(int classId)
    {
        var metadata = (IFwMetaDataCacheManaged)Cache.MetaDataCacheAccessor;
        foreach (var flid in metadata.GetFields(classId, false, (int)CellarPropertyTypeFilter.All))
        {
            if (!metadata.IsCustom(flid)) continue;
            var @class = metadata.GetClassName(classId);
            var type = CustomFieldTypeName((CellarPropertyType)metadata.GetFieldType(flid));
            var name = metadata.GetFieldName(flid);
            var definition = new CustomFieldDefinition
            {
                Id = CustomFieldDefinition.MakeId(@class, type, name),
                Class = @class,
                Type = type,
                Name = name,
                Label = metadata.GetFieldLabel(flid) is { Length: > 0 } label ? label : name,
                Help = metadata.GetFieldHelp(flid) is { Length: > 0 } help ? help : null,
                WsSelector = metadata.GetFieldWs(flid),
                // 0 is the base of all classes, and the file has no destination class then
                DestinationClass = metadata.GetDstClsId(flid) == 0 ? null : metadata.GetDstClsName(flid),
                ListId = metadata.GetFieldListRoot(flid) is var list && list == Guid.Empty ? null : list,
            };
            definition.ValuesAreSynced = ReadCustomFieldValues && definition.IsText;
            yield return (definition, flid);
        }
    }

    private IEnumerable<(CustomFieldDefinition Definition, int Flid)> AllCustomFields() =>
        new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId }.SelectMany(CustomFields);

    /// <summary>The text fields to search. Looked up once for a whole search, because that is slow</summary>
    private sealed record SearchedCustomFields(int[] Entry, int[] Sense, int[] Example)
    {
        /// <param name="senses">all of the entry, or the one of a gloss row</param>
        public bool Match(ILexEntry entry, IList<ILexSense> senses, string query, bool matchDiacritics) =>
            CustomFieldTexts.AnyContains(entry, Entry, query, matchDiacritics)
            || senses.Any(s => CustomFieldTexts.AnyContains(s, Sense, query, matchDiacritics)
                || Example.Length > 0 && s.ExamplesOS.Any(e => CustomFieldTexts.AnyContains(e, Example, query, matchDiacritics)));
    }

    private string ResolveCustomFields(string filter)
    {
        if (!CustomFieldFilter.IsUsedIn(filter)) return filter;
        var fields = AllCustomFields().ToArray();
        return CustomFieldFilter.Resolve(filter, fields.Select(f => f.Definition),
            field => fields.First(f => f.Definition.Id == field.Id).Flid.ToString(CultureInfo.InvariantCulture));
    }

    private SearchedCustomFields? GetSearchedCustomFields()
    {
        var fields = AllCustomFields().Where(f => f.Definition.ValuesAreSynced).ToLookup(f => f.Definition.Class, f => f.Flid);
        if (fields.Count == 0) return null;
        return new([.. fields[CustomFieldClass.Entry]], [.. fields[CustomFieldClass.Sense]], [.. fields[CustomFieldClass.ExampleSentence]]);
    }

    /// <summary>As in the .fwdata file. Not ToString: some have a second name in the enum, and it is part of the id</summary>
    private static string CustomFieldTypeName(CellarPropertyType type) => type switch
    {
        CellarPropertyType.Boolean => "Boolean",
        CellarPropertyType.OwningAtomic => "OA",
        CellarPropertyType.OwningCollection => "OC",
        CellarPropertyType.OwningSequence => "OS",
        CellarPropertyType.ReferenceAtomic => "RA",
        CellarPropertyType.ReferenceCollection => "RC",
        CellarPropertyType.ReferenceSequence => "RS",
        _ => type.ToString()
    };

    /// <returns>Null when values aren't read, which must not be taken for "no values"</returns>
    private CustomFieldValues? ReadCustomFields(ICmObject obj)
    {
        if (!ReadCustomFieldValues) return null;
        var values = new CustomFieldValues();
        foreach (var (field, flid) in CustomFields(obj.ClassID))
        {
            if (!field.IsText) continue;
            var texts = field.Type switch
            {
                CustomFieldType.SingleText => ReadSingleText(obj, flid),
                CustomFieldType.PlainMultiText => ReadPlainTexts(obj, flid),
                _ => CustomFieldTexts.FindMultiString(obj, flid) is { } value ? FromLcmMultiString((IMultiString)value) : []
            };
            if (texts.Count > 0) values.Texts[field.Id] = texts;
        }
        return values;
    }

    /// <summary>
    /// Only for writing: liblcm adds an empty value where there is none, and writes that to the file as an empty element.
    /// </summary>
    private ITsMultiString GetOrAddCustomMultiString(ICmObject obj, int flid)
    {
        lock (Cache) return Cache.DomainDataByFlid.get_MultiStringProp(obj.Hvo, flid);
    }

    private void SetCustomString(ICmObject obj, int flid, ITsString? value)
    {
        lock (Cache) Cache.DomainDataByFlid.SetString(obj.Hvo, flid, value);
    }

    /// <summary>The field only says which language FieldWorks offers for a new text, so the text itself says what it is in</summary>
    private RichMultiString ReadSingleText(ICmObject obj, int flid)
    {
        var text = ToRichString(CustomFieldTexts.GetString(obj, flid));
        if (text is null || text.IsEmpty) return [];
        var ws = text.Spans[0].Ws;
        return new() { [ws] = WithMediaUri(text, ws) };
    }

    private RichMultiString ReadPlainTexts(ICmObject obj, int flid)
    {
        var texts = new RichMultiString();
        if (CustomFieldTexts.FindMultiString(obj, flid) is not { } value) return texts;
        foreach (var (ws, text) in FromLcmMultiString(value).Values)
        {
            texts[ws] = new RichString(text, ws);
        }
        return texts;
    }

    private void WriteCustomFieldTexts(ICmObject obj, IReadOnlyList<CustomFieldText> texts)
    {
        if (texts.Count == 0) return;
        var fields = CustomFields(obj.ClassID).ToDictionary(f => f.Definition.Id);
        // The field was deleted, and its values with it
        texts = [.. texts.Where(t => t.Text is { IsEmpty: false } || fields.ContainsKey(t.FieldId))];
        foreach (var fieldId in texts.Select(t => t.FieldId))
        {
            if (!fields.TryGetValue(fieldId, out var field))
                throw new InvalidOperationException($"FieldWorks has no custom field {fieldId} on {obj.ClassName}");
            if (!field.Definition.IsText)
                throw new NotSupportedException($"The custom field {fieldId} has the type {field.Definition.Type}, which can only be changed in FieldWorks");
        }

        foreach (var (fieldId, ws, text) in texts)
        {
            var (field, flid) = fields[fieldId];
            if (field.Type != CustomFieldType.SingleText) WriteMultiText(obj, flid, field, ws, text);
            // A new text replaces the old one, and if it can't be written yet, the old one must stay
            else if (text is { IsEmpty: false } || !texts.Any(t => t.FieldId == fieldId && t.Text is { IsEmpty: false })) WriteSingleText(obj, flid, ws, text);
        }
    }

    private void WriteSingleText(ICmObject obj, int flid, WritingSystemId ws, RichString? text)
    {
        if (text is null || text.IsEmpty)
        {
            // It clears the text in ws, and there is none if another language replaced it
            if (ReadSingleText(obj, flid).ContainsKey(ws)) SetCustomString(obj, flid, null);
            return;
        }
        // With more runs it isn't a recording, see WithMediaUri
        if (ws.IsAudio && text.Spans.Count == 1)
        {
            // Like other audio: one that can't be resolved yet is left for a later sync
            if (FromMediaUri(text.GetPlainText()) is not { } path) return;
            text = new RichString(path, ws);
        }
        SetCustomString(obj, flid, RichTextMapping.ToTsString(text, id => GetWritingSystemHandle(id)));
    }

    private void WriteMultiText(ICmObject obj, int flid, CustomFieldDefinition field, WritingSystemId ws, RichString? text)
    {
        if (text is null || text.IsEmpty)
        {
            CustomFieldTexts.FindMultiString(obj, flid)?.set_String(GetWritingSystemHandle(ws), null);
            return;
        }
        if (!UpdateRichMultiStringDictionaryProxy.ShouldSet(ws, text)) return;
        var value = GetOrAddCustomMultiString(obj, flid);
        if (field.Type == CustomFieldType.PlainMultiText) value.SetString(this, ws, text.GetPlainText());
        else value.SetString(this, ws, text);
    }
}
