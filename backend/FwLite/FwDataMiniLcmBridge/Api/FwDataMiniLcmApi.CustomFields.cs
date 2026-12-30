using System.Runtime.CompilerServices;
using FwDataMiniLcmBridge.Api.UpdateProxy;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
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
        return new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId }
            .SelectMany(CustomFields)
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
            definition.ValuesAreSynced = ReadCustomFieldValues && (definition.IsText || definition.IsNumber || definition.HasItems);
            yield return (definition, flid);
        }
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
            if (field.IsNumber) values.SetNumber(field.Id, ReadNumber(obj, flid));
            if (field.HasItems) values.SetItems(field.Id, ReadItems(obj, flid));
            if (!field.IsText) continue;
            var texts = field.Type switch
            {
                CustomFieldType.SingleText => ReadSingleText(obj, flid),
                CustomFieldType.PlainMultiText => ReadPlainTexts(obj, flid),
                _ => FindCustomMultiString(obj, flid) is { } value ? FromLcmMultiString((IMultiString)value) : []
            };
            if (texts.Count > 0) values.Texts[field.Id] = texts;
        }
        return values;
    }

    /// <summary>
    /// The values that only FieldWorks changes, by entry, sense or example sentence. Objects without any are left out
    /// </summary>
    public Dictionary<Guid, CustomFieldValues> GetCustomFieldNumbersAndItems()
    {
        var all = new Dictionary<Guid, CustomFieldValues>();
        Read(EntriesRepository.AllInstances(), LexEntryTags.kClassId);
        Read(SenseRepository.AllInstances(), LexSenseTags.kClassId);
        Read(ExampleSentenceRepository.AllInstances(), LexExampleSentenceTags.kClassId);
        return all;

        void Read(IEnumerable<ICmObject> objects, int classId)
        {
            var fields = CustomFields(classId).Where(f => f.Definition.IsNumber || f.Definition.HasItems).ToArray();
            if (fields.Length == 0) return;
            foreach (var obj in objects)
            {
                var values = new CustomFieldValues();
                foreach (var (field, flid) in fields)
                {
                    if (field.IsNumber) values.SetNumber(field.Id, ReadNumber(obj, flid));
                    else values.SetItems(field.Id, ReadItems(obj, flid));
                }
                if (values.Numbers is not null || values.Items is not null) all[obj.Guid] = values;
            }
        }
    }

    /// <summary>The items of every list that a custom field uses, parents first, without those that FW Lite has as objects of their own</summary>
    public async Task<ListItem[]> GetListItems()
    {
        var lists = new[] { LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId }
            .SelectMany(CustomFields).Where(f => f.Definition.HasItems).Select(f => f.Definition.ListId!.Value).Distinct();
        var repository = Cache.ServiceLocator.GetInstance<ICmPossibilityListRepository>();
        // A list that is gone took its items along
        var items = lists.SelectMany(id => repository.TryGetObject(id, out var list) ? list.PossibilitiesOS.SelectMany(i => WithChildren(i, list.Guid, null)) : []).ToArray();
        if (items.Length == 0) return [];
        var known = (await GetPartsOfSpeech().Select(o => o.Id)
            .Concat(GetSemanticDomains().Select(o => o.Id))
            .Concat(GetPublications().Select(o => o.Id))
            .Concat(GetComplexFormTypes().Select(o => o.Id))
            .Concat(GetVariantTypes().Select(o => o.Id))
            .Concat(GetMorphTypes().Select(o => o.Id))
            .ToHashSetAsync());
        return [.. items.Where(i => !known.Contains(i.Id))];
    }

    private IEnumerable<ListItem> WithChildren(ICmPossibility item, Guid listId, Guid? parentId)
    {
        yield return new ListItem
        {
            Id = item.Guid, ListId = listId, ParentId = parentId, Name = FromLcmMultiString(item.Name), Abbreviation = FromLcmMultiString(item.Abbreviation)
        };
        foreach (var descendant in item.SubPossibilitiesOS.SelectMany(i => WithChildren(i, listId, item.Guid))) yield return descendant;
    }

    /// <summary>
    /// As it is in the file. liblcm's own way to read a date throws when the number isn't a date
    /// </summary>
    private int ReadNumber(ICmObject obj, int flid)
    {
        lock (Cache)
        {
            return CustomProperties(Cache).GetValueOrDefault(Tuple.Create(obj, flid)) switch
            {
                int number => number,
                GenDate date => date.ToInt(),
                _ => 0
            };
        }
    }

    /// <summary>
    /// When an item is deleted, liblcm leaves its id in fields with room for one, for good, and its own way to read them throws from then on.
    /// A file joined from two people's work can have such ids in any field
    /// </summary>
    private Guid[] ReadItems(ICmObject obj, int flid)
    {
        lock (Cache)
        {
            var value = CustomProperties(Cache).GetValueOrDefault(Tuple.Create(obj, flid));
            Guid[] ids = value switch
            {
                null => [],
                ICmObject item => [item.Guid],
                ICmObjectId id => [id.Guid],
                ILcmVector items => items.ToGuidArray(),
                _ => throw new NotSupportedException($"Custom field {flid} of {obj.Guid} holds a {value.GetType()}")
            };
            return [.. ids.Where(id => Cache.ServiceLocator.ObjectRepository.TryGetObject(id, out _))];
        }
    }

    /// <summary>
    /// Only for writing: liblcm adds an empty value where there is none, and writes that to the file as an empty element.
    /// </summary>
    private ITsMultiString GetOrAddCustomMultiString(ICmObject obj, int flid)
    {
        lock (Cache) return Cache.DomainDataByFlid.get_MultiStringProp(obj.Hvo, flid);
    }

    /// <summary>
    /// Null where there is no value. liblcm has no public way to ask for one without adding it.
    /// It adds values on other threads too while it loads objects, and locks the cache for that.
    /// </summary>
    private ITsMultiString? FindCustomMultiString(ICmObject obj, int flid)
    {
        lock (Cache) return (ITsMultiString?)CustomProperties(Cache).GetValueOrDefault(Tuple.Create(obj, flid));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field)]
    private static extern ref readonly Dictionary<Tuple<ICmObject, int>, object> CustomProperties(LcmCache cache);

    private void SetCustomString(ICmObject obj, int flid, ITsString? value)
    {
        lock (Cache) Cache.DomainDataByFlid.SetString(obj.Hvo, flid, value);
    }

    /// <summary>The field only says which language FieldWorks offers for a new text, so the text itself says what it is in</summary>
    private RichMultiString ReadSingleText(ICmObject obj, int flid)
    {
        ITsString value;
        lock (Cache) value = Cache.DomainDataByFlid.get_StringProp(obj.Hvo, flid);
        var text = ToRichString(value);
        if (text is null || text.IsEmpty) return [];
        var ws = text.Spans[0].Ws;
        return new() { [ws] = WithMediaUri(text, ws) };
    }

    private RichMultiString ReadPlainTexts(ICmObject obj, int flid)
    {
        var texts = new RichMultiString();
        if (FindCustomMultiString(obj, flid) is not { } value) return texts;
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

    /// <summary>
    /// Only for a new object, such as a word that was deleted, synced and then restored in FW Lite. Nothing can be there yet that this overwrites.
    /// What FieldWorks can't hold any more is left out, and the sync then takes it out of FW Lite too
    /// </summary>
    private void WriteNumbersAndItemsOfNewObject(ICmObject obj, CustomFieldValues? values)
    {
        if (values?.Numbers is null && values?.Items is null) return;
        var data = (ISilDataAccessManaged)Cache.DomainDataByFlid;
        foreach (var (field, flid) in CustomFields(obj.ClassID))
        {
            if (values.Numbers?.GetValueOrDefault(field.Id) is { } number and not 0)
            {
                if (field.Type == CustomFieldType.Integer) data.SetInt(obj.Hvo, flid, number);
                else if (field.Type == CustomFieldType.GenDate && GenDateNumber.Read(number) is not null) data.SetGenDate(obj.Hvo, flid, new GenDate(number));
            }
            if (!field.HasItems || values.Items?.GetValueOrDefault(field.Id) is not { } ids) continue;
            int[] items = [.. ids.Select(id => Cache.ServiceLocator.ObjectRepository.TryGetObject(id, out var item) ? item.Hvo : 0).Where(hvo => hvo != 0)];
            if (items.Length == 0) continue;
            if (field.IsSingleItem) data.SetObjProp(obj.Hvo, flid, items[0]);
            else data.Replace(obj.Hvo, flid, 0, 0, items, items.Length);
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
            FindCustomMultiString(obj, flid)?.set_String(GetWritingSystemHandle(ws), null);
            return;
        }
        if (!UpdateRichMultiStringDictionaryProxy.ShouldSet(ws, text)) return;
        var value = GetOrAddCustomMultiString(obj, flid);
        if (field.Type == CustomFieldType.PlainMultiText) value.SetString(this, ws, text.GetPlainText());
        else value.SetString(this, ws, text);
    }
}
