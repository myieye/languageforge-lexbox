using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>Publications and morph types. The app can't edit these lists yet, but its API and sync can.</summary>
public class ListTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Class = RawObject.PublicationClass;

    /// <summary>FLEx stores where an entry is not published, so every entry has to be taken out of a new publication.</summary>
    [Fact]
    public Task Publication_CreatedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (list, id) = (PublicationList(files), Guid.NewGuid());
        return new()
        {
            ChosenIds = [id],
            InFwLite = api => api.CreatePublication(new() { Id = id, Name = { ["en"] = "new" } }),
            Edited = new($"{id}", "Publication.(created)", ""),
            Expected =
            [
                new(list.Id, "CmPossibilityList.Possibilities", $"{string.Join(' ', list.References("Possibilities"))} {id}"),
                new($"{id}", $"{Class}.(created)", list.Id),
                new($"{id}", $"{Class}.Name[en]", "new"),
                .. files.All("LexEntry").Select(e =>
                    new ObjectChange(e.Id, "LexEntry.DoNotPublishIn", string.Join(' ', e.References("DoNotPublishIn").Append($"{id}").Order(StringComparer.Ordinal)))),
            ],
            // liblcm also tidies up the entries it writes
            ControlInFlex = flex =>
            {
                var publication = flex.Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(id, flex.Get<ICmPossibilityList>(list.Id));
                foreach (var entry in flex.Cache.LangProject.LexDbOA.Entries) entry.DoNotPublishInRC.Add(publication);
            },
        };
    });

    /// <summary>For the same reason, every entry is in a publication that FLEx adds.</summary>
    [Fact]
    public Task Publication_CreatedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var list = PublicationList(files).Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Create<ICmPossibility>(flex.Get<ICmPossibilityList>(list), "Possibilities"), "Name", ("en", "new")),
            Edited = new("new CmPossibility(publication)", $"{Class}.Name[en]", "new"),
            Expected = null,
        };
    });

    [Fact]
    public Task PublicationName_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var publication = files.Objects[files.MainPublication];
        return new()
        {
            InFwLite = async api =>
            {
                var before = (await api.GetPublication(publication.Guid))!;
                var after = before.Copy();
                after.Name["en"] = "edited";
                await api.UpdatePublication(before, after);
            },
            Edited = new(publication.Id, "Publication.Name[en]", "edited"),
            Expected = [new(publication.Id, $"{Class}.Name[en]", "edited")],
        };
    });

    [Fact]
    public Task PublicationName_EditedInFlex() => Check(SyncedProject.Untidy, files => new()
    {
        InFlex = flex => flex.Set(flex.Get<ICmPossibility>(files.MainPublication), "Name", ("en", "edited")),
        Edited = new(files.MainPublication, $"{Class}.Name[en]", "edited"),
        Expected = [new(files.MainPublication, "Publication.Name[en]", "edited")],
        StoredChanges = new Dictionary<string, int> { ["jsonPatch:Publication"] = 1 },
    });

    [Fact]
    public Task Publication_DeletedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var publication = PublicationList(files).References("Possibilities")[^1];
        return new()
        {
            InFlex = flex => flex.Get<ICmPossibility>(publication).Delete(),
            Edited = new(publication, $"{Class}.(deleted)", PublicationList(files).Id),
            Expected = null,
        };
    });

    [Theory]
    [InlineData("Name")]
    [InlineData("Abbreviation")]
    public Task MorphType_EditedInFwLite(string property) => Check(SyncedProject.Untidy, _ =>
    {
        var id = MoMorphTypeTags.kguidMorphStem;
        return new()
        {
            InFwLite = async api =>
            {
                var before = (await api.GetMorphType(id))!;
                var after = before.Copy();
                (property == "Name" ? after.Name : after.Abbreviation)["en"] = "edited";
                await api.UpdateMorphType(before, after);
            },
            Edited = new($"{id}", $"MorphType.{property}[en]", "edited"),
            Expected = [new($"{id}", $"MoMorphType.{property}[en]", "edited")],
        };
    }, $"{nameof(MorphType_EditedInFwLite)}({property})");

    [Theory]
    [InlineData("Name")]
    [InlineData("Abbreviation")]
    public Task MorphType_EditedInFlex(string property) => Check(SyncedProject.Untidy, _ =>
    {
        var id = $"{MoMorphTypeTags.kguidMorphStem}";
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<IMoMorphType>(id), property, ("en", "edited")),
            Edited = new(id, $"MoMorphType.{property}[en]", "edited"),
            Expected = [new(id, $"MorphType.{property}[en]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:MorphType"] = 1 },
        };
    }, $"{nameof(MorphType_EditedInFlex)}({property})");

    private static RawObject PublicationList(RawProject files) => files.Objects[files.Objects[files.MainPublication].OwnerId!];
}
