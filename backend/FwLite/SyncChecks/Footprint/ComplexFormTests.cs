using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class ComplexFormTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Vernacular = "qaa-x-alpha";

    [Fact]
    public Task FirstComponent_AddedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (complexForm, component) = (files.Entry("translations"), files.Entry("pictures with gaps"));
        return new()
        {
            InFwLite = api => api.CreateComplexFormComponent(Link(complexForm.Guid, component.Guid)),
            Edited = new(complexForm.Id, "Entry.Components", $"{complexForm.Id}={component.Id}"),
            // like FLEx's screen: the type "Unspecified Complex Form"
            Expected = [.. NewReference(complexForm.Id, component.Id), new("new LexEntryRef", "LexEntryRef.ComplexEntryTypes", $"{LexEntryTypeTags.kguidLexTypeUnspecifiedComplexForm}")],
        };
    });

    /// <summary>The link has to follow the sense, on both sides at once.</summary>
    [Fact]
    public Task ComponentSense_MovedToAnotherEntryInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (complexForm, component, target) = (files.Entry("reduplicated reduplicated"), files.Entry("both lists"), files.Entry("pictures with gaps"));
        var sense = files.Senses(component)[0];
        return new()
        {
            FirstInFwLite = api => api.CreateComplexFormComponent(Link(complexForm.Guid, component.Guid, sense.Guid)),
            InFwLite = api => api.MoveSense(target.Guid, sense.Guid, new(null, null), MoveKind.Reparent),
            Edited = new(complexForm.Id, "Entry.Components", $"{complexForm.Id}={files.Entry("reduplicated").Id} {complexForm.Id}={target.Id}/{sense.Id}"),
            Expected = null,
        };
    });

    [Fact]
    public Task ComplexForm_CreatedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var component = files.Entry("translations");
        return new()
        {
            InFlex = flex =>
            {
                var entry = flex.Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(
                    flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphStem}"), flex.Text("complex form", Vernacular), "gloss", SandboxGenericMSA.Create(MsaType.kStem, null));
                var reference = flex.Create<ILexEntryRef>(entry, "EntryRefs");
                reference.RefType = LexEntryRefTags.krtComplexForm;
                reference.ComponentLexemesRS.Add(flex.Get<ILexEntry>(component.Id));
            },
            Edited = new("new LexEntryRef", "LexEntryRef.ComponentLexemes", component.Id),
            Expected =
            [
                new("new Entry", "Entry.(created)", ""),
                new("new Entry", $"Entry.LexemeForm[{Vernacular}]", "complex form"),
                new("new Entry", "Entry.MorphType", nameof(MorphTypeKind.Stem)),
                new("new Entry", "Entry.PublishIn", files.MainPublication),
                new("new Entry", "Entry.Senses", "new Sense"),
                new("new Entry", "Entry.Components", $"new Entry={component.Id}"),
                new(component.Id, "Entry.ComplexForms", $"new Entry={component.Id}"),
                new("new Sense", "Sense.(created)", "new Entry"),
                new("new Sense", "Sense.Gloss[en]", "gloss"),
            ],
            // No change of order: the link is new and the only one (#2304)
            StoredChanges = new Dictionary<string, int> { ["CreateEntryChange"] = 1, ["CreateSenseChange"] = 1, ["AddPublicationChange"] = 1, ["AddEntryComponentChange"] = 1 },
        };
    });

    [Fact]
    public Task ComplexForm_DeletedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var complexForm = files.Entry("reduplicated reduplicated");
        return new()
        {
            InFwLite = api => api.DeleteEntry(complexForm.Guid),
            Edited = new(complexForm.Id, "Entry.(deleted)", ""),
            Expected = [.. files.WithOwned(complexForm).Select(o => new ObjectChange(o.Id, $"{o.Class}.(deleted)", o.OwnerId ?? ""))],
        };
    });

    [Fact]
    public Task Component_RemovedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var complexForm = files.Entry("two references");
        var reference = files.Owned(complexForm, "EntryRefs")[0];
        var (shared, removed, other) = (files.Entry("shared component"), files.Entry("first partner"), files.Entry("second partner"));
        return new()
        {
            InFlex = flex => flex.Get<ILexEntryRef>(reference.Id).ComponentLexemesRS.Remove(flex.Get<ILexEntry>(removed.Id)),
            Edited = new(reference.Id, "LexEntryRef.ComponentLexemes", shared.Id),
            Expected =
            [
                new(complexForm.Id, "Entry.Components", $"{complexForm.Id}={shared.Id} {complexForm.Id}={other.Id}"),
                new(removed.Id, "Entry.ComplexForms", ""),
            ],
            StoredChanges = new Dictionary<string, int> { ["delete:ComplexFormComponent"] = 1 },
        };
    });

    [Fact]
    public Task Component_AddedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var complexForm = files.Entry("reduplicated reduplicated");
        var reference = files.Owned(complexForm, "EntryRefs")[0];
        var added = files.Entry("translations");
        var components = files.Entry("reduplicated").Id;
        return new()
        {
            InFlex = flex => flex.Get<ILexEntryRef>(reference.Id).ComponentLexemesRS.Add(flex.Get<ILexEntry>(added.Id)),
            Edited = new(reference.Id, "LexEntryRef.ComponentLexemes", $"{components} {components} {added.Id}"),
            Expected =
            [
                new(complexForm.Id, "Entry.Components", $"{complexForm.Id}={components} {complexForm.Id}={added.Id}"),
                new(added.Id, "Entry.ComplexForms", $"{complexForm.Id}={added.Id}"),
            ],
            StoredChanges = new Dictionary<string, int> { ["AddEntryComponentChange"] = 1 },
        };
    });

    [Fact]
    public Task Components_ReorderedInFwLite() => Check(SyncedProject.FilledIn, files =>
    {
        var (complexForm, reference, first, second) = TwoComponents(files);
        return new()
        {
            InFwLite = api => api.EditEntry(complexForm, e => e.Components.Reverse()),
            Edited = new(complexForm.Id, "Entry.Components", $"{complexForm.Id}={second} {complexForm.Id}={first}"),
            Expected = [new(reference, "LexEntryRef.ComponentLexemes", $"{second} {first}")],
        };
    });

    /// <summary>The entry still is a complex form of that type, on both sides.</summary>
    [Fact]
    public Task AllComponentsOfAComplexFormWithAType_RemovedInFwLite() => Check(SyncedProject.FilledIn, files =>
    {
        var (complexForm, reference, _, _) = TwoComponents(files);
        return new()
        {
            InFwLite = api => api.EditEntry(complexForm, e => e.Components.Clear()),
            Edited = new(complexForm.Id, "Entry.Components", ""),
            Expected =
            [
                .. new[] { "ComponentLexemes", "PrimaryLexemes", "ShowComplexFormsIn" }
                    .Where(p => files.Objects[reference].References(p).Length > 0).Select(p => new ObjectChange(reference, $"LexEntryRef.{p}", "")),
            ],
        };
    });

    [Fact]
    public Task Components_ReorderedInFlex() => Check(SyncedProject.FilledIn, files =>
    {
        var (complexForm, reference, first, second) = TwoComponents(files);
        return new()
        {
            InFlex = flex =>
            {
                var components = flex.Get<ILexEntryRef>(reference).ComponentLexemesRS;
                components.RemoveAt(0);
                components.Add(flex.Get<ILexEntry>(first));
            },
            Edited = new(reference, "LexEntryRef.ComponentLexemes", $"{second} {first}"),
            Expected = [new(complexForm.Id, "Entry.Components", $"{complexForm.Id}={second} {complexForm.Id}={first}")],
            StoredChanges = new Dictionary<string, int> { ["SetOrderChange:ComplexFormComponent"] = 1 },
        };
    });

    private static (RawObject ComplexForm, string Reference, string First, string Second) TwoComponents(RawProject files)
    {
        var complexForm = files.Entry("complex form with a type (qaa-x-alpha)");
        var reference = files.Owned(complexForm, "EntryRefs")[0];
        return reference.References("ComponentLexemes") is [var first, var second] ? (complexForm, reference.Id, first, second) : throw new InvalidOperationException();
    }

    [Fact]
    public Task ComplexFormType_AddedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var complexForm = files.Entry("reduplicated reduplicated");
        var reference = files.Owned(complexForm, "EntryRefs")[0];
        var type = files.Objects[files.Objects[files.Objects.Values.Single(o => o.Class == "LexDb").References("ComplexEntryTypes")[0]].References("Possibilities")[0]];
        return new()
        {
            InFwLite = api => api.AddComplexFormType(complexForm.Guid, type.Guid),
            Edited = new(complexForm.Id, "Entry.ComplexFormTypes", type.Id),
            Expected = [new(reference.Id, "LexEntryRef.ComplexEntryTypes", type.Id)],
        };
    });

    private static ComplexFormComponent Link(Guid complexForm, Guid component, Guid? sense = null) =>
        new() { ComplexFormEntryId = complexForm, ComponentEntryId = component, ComponentSenseId = sense };

    // FLEx also makes the first component the primary one, and shows the complex form under it
    private static ObjectChange[] NewReference(string complexForm, string component) =>
    [
        new(complexForm, "LexEntry.EntryRefs", "new LexEntryRef"),
        new("new LexEntryRef", "LexEntryRef.(created)", complexForm),
        new("new LexEntryRef", "LexEntryRef.RefType", "1"),
        new("new LexEntryRef", "LexEntryRef.ComponentLexemes", component),
        new("new LexEntryRef", "LexEntryRef.PrimaryLexemes", component),
        new("new LexEntryRef", "LexEntryRef.ShowComplexFormsIn", component),
    ];
}
