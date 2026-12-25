namespace LcmCrdt.Tests.MiniLcmTests;

public class AllomorphTests : MiniLcmTestBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    // An empty result would look like a project whose entries have no allomorphs.
    [Fact]
    public async Task ReadingAllomorphsIsNotSupported()
    {
        await ShouldNotBeSupported(async () => await Api.GetAllomorphs(Guid.NewGuid()).ToArrayAsync());
        await ShouldNotBeSupported(async () => await Api.GetAllomorph(Guid.NewGuid()));
        await ShouldNotBeSupported(async () => await Api.AddAllomorph(Guid.NewGuid(), Guid.NewGuid(), new MultiString { { "en", "form" } }, MorphTypeKind.Stem));

        static async Task ShouldNotBeSupported(Func<Task> read) =>
            await read.Should().ThrowAsync<NotSupportedException>().WithMessage("Allomorphs*");
    }
}
