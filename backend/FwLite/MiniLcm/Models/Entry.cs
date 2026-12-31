using System.Text.Json.Serialization;
using MiniLcm.Attributes;

namespace MiniLcm.Models;

public record Entry : IObjectWithId<Entry>, IHasCustomFields, IMergeable
{
    public Guid Id { get; set; }
    /// <summary>
    /// Another delete keeps the time of the first one: what was deleted together with something has the same time, and an undo of a merge brings that back.
    /// Whatever brings the object back also ends its merge, so that a later delete is an ordinary one again.
    /// </summary>
    public DateTimeOffset? DeletedAt
    {
        get;
        set
        {
            field = value is null ? null : field ?? value;
            if (value is null) Merged = null;
        }
    }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MergedInto? Merged { get; set; }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, Guid[]>? FromMerged { get; set; }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? MergedHere { get; set; }

    public virtual MultiString LexemeForm { get; set; } = new();

    public virtual MultiString CitationForm { get; set; } = new();

    public virtual RichMultiString LiteralMeaning { get; set; } = new();
    public virtual MorphTypeKind MorphType { get; set; } = MorphTypeKind.Stem;
    public virtual int HomographNumber { get; set; }
    public virtual List<Sense> Senses { get; set; } = [];

    public virtual RichMultiString Note { get; set; } = new();

    /// <summary>
    /// Components making up this complex entry
    /// </summary>
    public virtual List<ComplexFormComponent> Components { get; set; } = [];

    /// <summary>
    /// This entry is a part of these complex forms
    /// </summary>
    public virtual List<ComplexFormComponent> ComplexForms { get; set; } = [];

    public virtual List<ComplexFormType> ComplexFormTypes { get; set; } = [];

    /// <summary>
    /// This entry is a variant of these entries or senses
    /// </summary>
    public virtual List<Variant> VariantOf { get; set; } = [];

    /// <summary>
    /// These are variants of this entry or of one of its senses
    /// </summary>
    public virtual List<Variant> Variants { get; set; } = [];

    public virtual List<Publication> PublishIn { get; set; } = [];

    public virtual CustomFieldValues? CustomFields { get; set; }

    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public virtual Lcm.EntryDetails? Details { get; set; }

    public const string UnknownHeadword = "(Unknown)";

    public string Headword()
    {
        //order by code to ensure the headword is stable
        //todo choose ws by preference based on ws order/default
        //todo this does not apply morph tokens — see #1284
        //https://github.com/sillsdev/languageforge-lexbox/issues/1284
        var word = FirstWrittenForm(CitationForm);
        if (string.IsNullOrEmpty(word)) word = FirstWrittenForm(LexemeForm);
        return string.IsNullOrEmpty(word) ? UnknownHeadword : word;
    }

    //a recording holds the address of its file, which is not a name
    private static string? FirstWrittenForm(MultiString form)
    {
        return form.Values.Where(kvp => !kvp.Key.IsAudio && !string.IsNullOrWhiteSpace(kvp.Value)).OrderBy(kvp => kvp.Key.Code).FirstOrDefault().Value?.Trim();
    }

    /// <summary>
    /// Sorts alphabetically, like FieldWorks. One complex form can use this entry and several of its senses,
    /// so ties go to the whole entry first, then the senses in order. Call after <see cref="Senses"/> is sorted.
    /// </summary>
    public void SortComplexForms(IComparer<string> headwordComparer)
    {
        if (ComplexForms.Count < 2) return;
        ComplexForms.Sort((a, b) =>
        {
            var result = headwordComparer.Compare(a.ComplexFormHeadword ?? string.Empty, b.ComplexFormHeadword ?? string.Empty);
            if (result != 0) return result;
            result = a.ComplexFormEntryId.CompareTo(b.ComplexFormEntryId);
            if (result != 0) return result;
            result = SensePosition(a.ComponentSenseId).CompareTo(SensePosition(b.ComponentSenseId));
            if (result != 0) return result;
            return Nullable.Compare(a.ComponentSenseId, b.ComponentSenseId);
        });
    }

    private int SensePosition(Guid? senseId)
    {
        if (senseId is null) return -1;
        var index = Senses.FindIndex(s => s.Id == senseId);
        return index < 0 ? int.MaxValue : index;
    }

    public Entry Copy()
    {
        return new Entry
        {
            Id = Id,
            DeletedAt = DeletedAt,
            Merged = Merged,
            FromMerged = FromMerged?.ToDictionary(item => item.Key, Guid[] (item) => [.. item.Value]),
            MergedHere = MergedHere,
            LexemeForm = LexemeForm.Copy(),
            CitationForm = CitationForm.Copy(),
            LiteralMeaning = LiteralMeaning.Copy(),
            Note = Note.Copy(),
            MorphType = MorphType,
            HomographNumber = HomographNumber,
            Senses = [..Senses.Select(s => s.Copy())],
            Components =
            [
                ..Components.Select(c => c.Copy())
            ],
            ComplexForms =
            [
                ..ComplexForms.Select(c => c.Copy())
            ],
            ComplexFormTypes =
            [
                ..ComplexFormTypes.Select(cft => cft.Copy())
            ],
            VariantOf = [..VariantOf.Select(v => v.Copy())],
            Variants = [..Variants.Select(v => v.Copy())],
            PublishIn = [ ..PublishIn.Select(p => p.Copy())],
            CustomFields = CustomFields?.Copy(),
            Details = (Lcm.EntryDetails?)Details?.DeepCopy()
        };
    }

    public Guid[] GetReferences()
    {
        // PublishIn and ComplexFormTypes hold copies, so the entry references what they copy:
        // a delete removes the copy, and a rename finds the entries whose copy it must update
        return [..PublishIn.Select(p => p.Id), ..ComplexFormTypes.Select(t => t.Id), ..CustomFields?.GetReferences() ?? []];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        PublishIn.RemoveAll(p => p.Id == id);
        ComplexFormTypes.RemoveAll(t => t.Id == id);
        CustomFields?.RemoveReference(id);
    }
}
