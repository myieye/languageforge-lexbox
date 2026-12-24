using System.Runtime.CompilerServices;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Extensions;

namespace MiniLcm.Tests;

public abstract class WritingSystemTestsBase : MiniLcmTestBase
{
    [Fact]
    public async Task GetWritingSystems_DoesNotReturnNullOrEmpty()
    {
        var writingSystems = await Api.GetWritingSystems();
        writingSystems.Vernacular.Should().NotBeNullOrEmpty();
        writingSystems.Analysis.Should().NotBeNullOrEmpty();
    }

    [Fact(Skip = "Exemplars are not used, expensive and inconsistently populated (all WSs vs single WS). So we disabled populating them.")]
    public async Task GetWritingSystems_ReturnsExemplars()
    {
        var writingSystems = await Api.GetWritingSystems();
        writingSystems.Vernacular.Should().Contain(ws => ws.Exemplars.Any());
    }

    [Fact]
    public async Task CreateWritingSystem_Works()
    {
        var input = new WritingSystem
        {
            Id = Guid.NewGuid(),
            Type = WritingSystemType.Vernacular,
            WsId = "es",
            Name = "Spanish",
            Abbreviation = "Es",
            Font = "Arial"
        };
        var ws = await Api.CreateWritingSystem(input);
        // Order and Exemplars aren't create inputs (Exemplars is populated from LCM's per-language defaults).
        // Font create behavior intentionally differs per implementation — see CreateWritingSystem_HonorsFont/_IgnoresFont.
        ws.Should().BeEquivalentTo(input, options => options.Excluding(w => w.Order).Excluding(w => w.Exemplars).Excluding(w => w.Font));
        var writingSystems = await Api.GetWritingSystems();
        writingSystems.Vernacular.Should().ContainEquivalentOf(ws);
    }

    [Fact]
    public async Task CreateWritingSystem_DoesNothingIfAlreadyExists()
    {
        WritingSystemId wsId = "es";
        await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = wsId,
            Type = WritingSystemType.Vernacular,
            Name = "Spanish",
            Abbreviation = "Es",
            Font = "Arial"
        });
        var action = async () => await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = wsId,
            Type = WritingSystemType.Vernacular,
            Name = "Spanish",
            Abbreviation = "Es",
            Font = "Arial"
        });
        await action.Should().ThrowAsync<DuplicateObjectException>();
    }

    [Fact]
    public async Task UpdateExistingWritingSystem_Works()
    {
        var writingSystems = await Api.GetWritingSystems();
        var writingSystem = writingSystems.Vernacular.First();
        var original = writingSystem.Copy();
        writingSystem.Abbreviation = "New Abbreviation";
        writingSystem.Font = "Times New Roman";
        var updatedWritingSystem = await Api.UpdateWritingSystem(original, writingSystem);
        updatedWritingSystem.Abbreviation.Should().Be("New Abbreviation");
        updatedWritingSystem.Font.Should().Be("Times New Roman");
    }

    [Fact]
    public async Task MoveWritingSystem_Works()
    {
        var en = await Api.GetWritingSystem("en", WritingSystemType.Vernacular);
        en.Should().NotBeNull();
        var ws1 = await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = "es",
            Type = WritingSystemType.Vernacular,
            Name = "Spanish",
            Abbreviation = "Es",
            Font = "Arial"
        });
        var ws2 = await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = "fr",
            Type = WritingSystemType.Vernacular,
            Name = "French",
            Abbreviation = "Fr",
            Font = "Arial"
        });
        var vernacularWSs = (await Api.GetWritingSystems())!.Vernacular;
        vernacularWSs.Should().BeEquivalentTo([en, ws1, ws2],
            options => options.WithStrictOrdering().Excluding(ws => ws.Order));

        //act
        await Api.MoveWritingSystem(ws2.WsId, WritingSystemType.Vernacular, new(en.WsId, ws1.WsId));

        //assert
        vernacularWSs = (await Api.GetWritingSystems())!.Vernacular;
        vernacularWSs.Should().BeEquivalentTo([en, ws2, ws1],
        options => options.WithStrictOrdering().Excluding(ws => ws.Order));
    }

    [Fact]
    public async Task MoveWritingSystem_ToALaterPosition()
    {
        await CreateVernacular("es", "Spanish");
        await CreateVernacular("fr", "French");
        await CreateVernacular("de", "German");

        await Api.MoveWritingSystem("en", WritingSystemType.Vernacular, new("es", "fr"));

        (await Api.GetWritingSystems()).Vernacular.Select(ws => ws.WsId.Code).Should().Equal("es", "en", "fr", "de");
    }

    [Fact]
    public async Task InsertWritingSystem_Works()
    {
        var writingSystems = await Api.GetWritingSystems();
        var en = writingSystems.Vernacular.Single(ws => ws.WsId.Code == "en");

        //act
        var ws1 = await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = "es",
            Type = WritingSystemType.Vernacular,
            Name = "Spanish",
            Abbreviation = "Es",
            Font = "Arial"
        }, new BetweenPosition<WritingSystemId?>(null, en.WsId));
        var ws2 = await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = "fr",
            Type = WritingSystemType.Vernacular,
            Name = "French",
            Abbreviation = "Fr",
            Font = "Arial"
        }, new BetweenPosition<WritingSystemId?>(ws1.WsId, en.WsId));

        // assert
        writingSystems = await Api.GetWritingSystems();
        writingSystems.Vernacular.Should().BeEquivalentTo([ws1, ws2, en],
        // we care about the order of return, not the internal Order property
        options => options.WithStrictOrdering().Excluding(ws => ws.Order));
    }

    [Fact]
    public async Task CanChangeDefaultWritingSystem()
    {
        // arrange
        var currentDefault = await Api.GetWritingSystem(default, WritingSystemType.Vernacular);
        var writingSystems = await Api.GetWritingSystems();
        var en = writingSystems.Vernacular.Single(ws => ws.WsId.Code == "en");
        currentDefault.Should().BeEquivalentTo(en);
        writingSystems.Vernacular.First().Should().BeEquivalentTo(en);

        // act
        var es = await Api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(),
            WsId = "es",
            Type = WritingSystemType.Vernacular,
            Name = "Spanish",
            Abbreviation = "Es",
            Font = "Arial"
        }, new BetweenPosition<WritingSystemId?>(null, en.WsId));

        //assert
        var newDefault = await Api.GetWritingSystem(default, WritingSystemType.Vernacular);
        newDefault.Should().BeEquivalentTo(es,
            options => options.Excluding(ws => ws.Order));
        writingSystems = await Api.GetWritingSystems();
        writingSystems.Vernacular.First().Should().BeEquivalentTo(es,
            options => options.Excluding(ws => ws.Order));
    }

    private Task<WritingSystem> CreateVernacular(string wsId, string name, string font = "Charis SIL") => Api.CreateWritingSystem(new()
    {
        Id = Guid.NewGuid(),
        Type = WritingSystemType.Vernacular,
        WsId = wsId,
        Name = name,
        Abbreviation = name[..3],
        Font = font,
    });

    [Fact]
    public async Task TurnOnAudio_AddsAnAudioWritingSystemAfterTheOthers()
    {
        await CreateVernacular("es", "Spanish");
        var before = (await Api.GetWritingSystems()).Vernacular;

        var audio = await Api.TurnOnAudio("en-Zxxx-x-audio");

        audio.IsAudio.Should().BeTrue();
        audio.Name.Should().Be(before[0].Name);
        audio.Abbreviation.Should().Be(before[0].Abbreviation);
        audio.Font.Should().Be(before[0].Font);
        var after = (await Api.GetWritingSystems()).Vernacular;
        after.Select(ws => ws.WsId.Code).Should().Equal([.. before.Select(ws => ws.WsId.Code), "en-Zxxx-x-audio"]);
        AudioWritingSystems.FindMissing(await Api.GetWritingSystems()).Select(ws => ws.WsId.Code).Should().Equal("es-Zxxx-x-audio");
    }

    [Fact]
    public async Task TurnOnAudio_KeepsTheNameOfAPrivateLanguage()
    {
        await CreateVernacular("qaa-x-abc", "Unlisted");

        var audio = await Api.TurnOnAudio("qaa-Zxxx-x-abc-audio");

        audio.Name.Should().Be("Unlisted");
        audio.Abbreviation.Should().Be("Unl");
    }

    [Fact]
    public async Task TurnOnAudio_ReturnsTheExistingOneOfTheLanguage()
    {
        await CreateVernacular("en-Zxxx-GB-x-audio", "English");
        var before = (await Api.GetWritingSystems()).Vernacular;

        var audio = await Api.TurnOnAudio("en-Zxxx-x-audio");

        audio.WsId.Code.Should().Be("en-Zxxx-GB-x-audio");
        (await Api.GetWritingSystems()).Vernacular.Should().HaveSameCount(before);
    }

    [Fact]
    public async Task TurnOnAudio_RefusesALanguageTheProjectDoesNotHave()
    {
        var act = () => Api.TurnOnAudio("fr-Zxxx-x-audio");
        await act.Should().ThrowAsync<ArgumentException>();
    }
}
