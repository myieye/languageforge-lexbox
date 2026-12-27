using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using Moq;

namespace MiniLcm.Tests;

public class WritingSystemSyncTests
{
    private static WritingSystem BaseWs() => new()
    {
        Id = Guid.NewGuid(),
        WsId = "en",
        Name = "English",
        Abbreviation = "En",
        Font = "Arial",
        Type = WritingSystemType.Vernacular,
    };

    [Fact]
    public void DiffToUpdate_IncludesIcuCollationRules()
    {
        var before = BaseWs();
        var after = before with { IcuCollationRules = "&a < b" };

        var update = WritingSystemSync.WritingSystemDiffToUpdate(before, after);

        update.Should().NotBeNull();
        var op = update!.Patch.Operations.Single(o => o.Path == $"/{nameof(WritingSystem.IcuCollationRules)}");
        op.Value?.ToString().Should().Be("&a < b");
    }

    [Fact]
    public void DiffToUpdate_IncludesSystemCollationLocale()
    {
        var before = BaseWs();
        var after = before with { SystemCollationLocale = "de" };

        var update = WritingSystemSync.WritingSystemDiffToUpdate(before, after);

        update.Should().NotBeNull();
        var op = update!.Patch.Operations.Single(o => o.Path == $"/{nameof(WritingSystem.SystemCollationLocale)}");
        op.Value?.ToString().Should().Be("de");
    }

    [Fact]
    public void DiffToUpdate_NoOpsWhenCollationUnchanged()
    {
        var before = BaseWs() with { IcuCollationRules = "&a < b" };
        var after = before with { };

        var update = WritingSystemSync.WritingSystemDiffToUpdate(before, after);

        update.Should().BeNull();
    }

    [Fact]
    public void DiffToUpdate_SwitchingRulesToLocale_ClearsRules()
    {
        var before = BaseWs() with { IcuCollationRules = "&a < b" };
        var after = before with { IcuCollationRules = null, SystemCollationLocale = "de" };

        var update = WritingSystemSync.WritingSystemDiffToUpdate(before, after);

        update.Should().NotBeNull();
        var patched = before with { };
        update!.Patch.ApplyTo(patched);
        patched.IcuCollationRules.Should().BeNull();
        patched.SystemCollationLocale.Should().Be("de");
    }

    /// <summary>The first writing system is the one words are listed by, so a writing system must end up in the same place on the other side</summary>
    [Fact]
    public async Task Sync_PutsAddedAndMovedWritingSystemsBetweenTheSameNeighbors()
    {
        var api = new Mock<IMiniLcmApi>();
        var (en, fr, es, de) = (Ws("en", 1), Ws("fr", 2), Ws("es", 3), Ws("de", 4));
        api.Setup(a => a.GetWritingSystems()).ReturnsAsync(new WritingSystems { Vernacular = [en, fr, es, de] });
        // de goes behind en, pt is new behind fr
        WritingSystem[] after = [en, de with { Order = 2 }, fr with { Order = 3 }, Ws("pt", 4), es with { Order = 5 }];

        var changes = await WritingSystemSync.Sync([en, fr, es, de], after, api.Object);

        changes.Should().Be(2);
        api.Verify(a => a.MoveWritingSystem("de", WritingSystemType.Vernacular, new BetweenPosition<WritingSystemId?>("en", "fr")));
        api.Verify(a => a.CreateWritingSystem(It.Is<WritingSystem>(ws => ws.WsId == "pt"), new BetweenPosition<WritingSystemId?>("fr", "es")));

        static WritingSystem Ws(string code, double order) => BaseWs() with { WsId = code, Order = order };
    }

    [Fact]
    public async Task Sync_HandlesVernacularAndAnalysisWritingSystems()
    {
        var api = new Mock<IMiniLcmApi>();
        var vernacular = BaseWs();
        var analysis = BaseWs() with { Type = WritingSystemType.Analysis };
        var before = new WritingSystems { Vernacular = [vernacular], Analysis = [analysis] };
        var after = new WritingSystems
        {
            Vernacular = [vernacular with { Font = "Charis" }],
            Analysis = [analysis with { Font = "Andika" }]
        };

        (await WritingSystemSync.Sync(before, after, api.Object)).Should().Be(2);

        api.Verify(a => a.UpdateWritingSystem("en", WritingSystemType.Vernacular, It.IsAny<UpdateObjectInput<WritingSystem>>()), Times.Once);
        api.Verify(a => a.UpdateWritingSystem("en", WritingSystemType.Analysis, It.IsAny<UpdateObjectInput<WritingSystem>>()), Times.Once);
    }
}
