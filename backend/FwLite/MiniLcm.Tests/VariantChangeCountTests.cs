using MiniLcm.SyncHelpers;
using Moq;

namespace MiniLcm.Tests;

/// <summary>FwHeadless sends nothing to FieldWorks when a sync counts 0 changes, so then an edit would never arrive</summary>
public class VariantChangeCountTests
{
    private readonly Mock<IMiniLcmApi> _api = new();

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 2)]
    public async Task AnEditedLink(bool editComment, bool addType, int expected)
    {
        var before = new Variant { Id = Guid.NewGuid(), VariantEntryId = Guid.NewGuid(), MainEntryId = Guid.NewGuid() };
        var after = before.Copy();
        if (editComment) after.Comment["en"] = new RichString("edited", "en");
        if (addType) after.Types.Add(new() { Id = Guid.NewGuid() });

        (await VariantSync.Sync(before, after, _api.Object)).Should().Be(expected);

        _api.Invocations.Should().HaveCount(expected);
    }

    [Fact]
    public async Task ARenamedType()
    {
        var before = new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "old" } } };
        var after = new VariantType { Id = before.Id, Name = new() { { "en", "new" } } };

        (await VariantTypeSync.Sync([before], [after], _api.Object)).Should().Be(1);

        _api.Invocations.Should().ContainSingle();
    }
}
