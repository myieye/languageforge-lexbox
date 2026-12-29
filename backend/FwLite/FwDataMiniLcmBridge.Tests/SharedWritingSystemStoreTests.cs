using FwDataMiniLcmBridge.LcmUtils;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Utils;
using SIL.Lexicon;
using SIL.WritingSystems;

namespace FwDataMiniLcmBridge.Tests;

public sealed class SharedWritingSystemStoreTests : IDisposable
{
    private readonly string _tag = $"qaa-x-{Guid.NewGuid().ToString("N")[..8]}";
    private readonly string _folder = Directory.CreateTempSubdirectory("shared-ws-").FullName;
    private readonly CoreGlobalWritingSystemRepository _shared;

    public SharedWritingSystemStoreTests()
    {
        ProjectLoader.Init();
        // the way liblcm gets it for each project
        _shared = SingletonsContainer.Get<CoreGlobalWritingSystemRepository>();
    }

    public void Dispose()
    {
        foreach (var id in _shared.AllWritingSystems.Select(ws => ws.Id).Where(id => id.StartsWith(_tag)).ToArray())
            _shared.Remove(id);
        Directory.Delete(_folder, true);
    }

    private ProjectWritingSystems NewProject(string name, params string[] tags)
    {
        var project = new ProjectWritingSystems(Directory.CreateDirectory(Path.Combine(_folder, name)).FullName, _shared);
        foreach (var tag in tags) project.Set(new CoreWritingSystemDefinition(tag));
        return project;
    }

    [Fact]
    public void AProjectSavesAllItsWritingSystemsWhenAnotherProjectJustAddedOneOfThem()
    {
        var other = NewProject("other", _tag);
        var project = NewProject("project", _tag, "en");
        var raced = false;
        project.BeforeAddingToShared = ws =>
        {
            if (ws.Id != _tag || raced) return;
            raced = true;
            other.Save();
        };

        project.Save();

        raced.Should().BeTrue();
        _shared.Contains(_tag).Should().BeTrue();
        File.Exists(project.GetFilePathFromLanguageTag(_tag)).Should().BeTrue();
        File.Exists(project.GetFilePathFromLanguageTag("en")).Should().BeTrue();
    }

    [Fact]
    public void TheNextSaveReplacesAnOlderWritingSystemThatAnotherProjectJustAdded()
    {
        var project = NewProject("project");
        project.Set(new CoreWritingSystemDefinition(_tag) { DefaultFont = new FontDefinition("Newer Font") });
        project.BeforeAddingToShared = ws =>
        {
            project.BeforeAddingToShared = null;
            var older = new CoreWritingSystemDefinition(_tag) { Id = _tag, DefaultFont = new FontDefinition("Older Font") };
            older.AcceptChanges();
            older.DateModified = ws.DateModified.AddMinutes(-1);
            _shared.Set(older);
        };

        project.Save();
        _shared.Get(_tag).DefaultFont.Name.Should().Be("Older Font");

        project.Save();
        _shared.Get(_tag).DefaultFont.Name.Should().Be("Newer Font");
        project.Get(_tag).DefaultFont.Name.Should().Be("Newer Font");
    }

    [Fact]
    public void ProjectsKeepSavingWhenAnotherAppSavesAWritingSystemThatWeOnlyAdded()
    {
        // each app has its own store on the same folder
        using var otherApp = new CoreGlobalWritingSystemRepository();
        var project = NewProject("project", _tag, $"{_tag}-ours", $"{_tag}-next");
        var raced = false;
        project.BeforeAddingToShared = ws =>
        {
            if (ws.Id != $"{_tag}-next") return;
            raced = true;
            otherApp.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
            otherApp.Save();
        };

        project.Save();

        raced.Should().BeTrue();
        _shared.Get(_tag).Id.Should().Be(_tag);
        otherApp.Contains($"{_tag}-ours").Should().BeTrue();
        otherApp.Contains($"{_tag}-next").Should().BeTrue();
        NewProject("later", _tag).Save();
    }

    [Fact]
    public void AnotherAppGetsAWritingSystemThatAProjectSaved()
    {
        NewProject("project", _tag).Save();

        using var otherApp = new CoreGlobalWritingSystemRepository();
        otherApp.Contains(_tag).Should().BeTrue();
    }

    [Fact]
    public void AProjectCanReadAllWritingSystemsWhileAnotherAddsOne()
    {
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
        var added = $"{_tag}-new";

        foreach (var ws in _shared.AllWritingSystems)
        {
            if (!_shared.Contains(added)) _shared.Set(new CoreWritingSystemDefinition(added) { Id = added });
        }

        _shared.Contains(added).Should().BeTrue();
    }

    [Fact]
    public void AProjectReadsCopiesThatTheStoreNoLongerChanges()
    {
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });

        _shared.TryGet(_tag, out var ws).Should().BeTrue();
        ws.Abbreviation = "changed";
        _shared.Get(_tag).Abbreviation = "changed";
        _shared.AllWritingSystems.Single(s => s.Id == _tag).Abbreviation = "changed";

        ws.Id.Should().Be(_tag);
        _shared.Get(_tag).Abbreviation.Should().NotBe("changed");
    }

    [Fact]
    public async Task AProjectNeverLooksInTheStoreHalfwayThroughAReplace()
    {
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
        IWritingSystemRepository<CoreWritingSystemDefinition> asLibpalasoSeesIt = _shared;
        Task<bool>? canSet = null;
        var answeredHalfway = false;
        EventHandler<WritingSystemDeletedEventArgs> halfway = (_, _) =>
        {
            canSet = Task.Run(() => asLibpalasoSeesIt.CanSet(new CoreWritingSystemDefinition(_tag) { Id = _tag }));
            answeredHalfway = Task.WaitAny([canSet], TimeSpan.FromMilliseconds(500)) == 0;
        };
        _shared.WritingSystemDeleted += halfway;
        try
        {
            _shared.Replace(_tag, new CoreWritingSystemDefinition(_tag) { Id = _tag });
        }
        finally
        {
            _shared.WritingSystemDeleted -= halfway;
        }

        canSet.Should().NotBeNull();
        answeredHalfway.Should().BeFalse();
        (await canSet!).Should().BeFalse();
    }

    [Fact]
    public void AWritingSystemThatIsNotInTheStoreAfterwardsStillFails()
    {
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
        var renamed = new CoreWritingSystemDefinition(_tag) { Id = $"{_tag}-old" };

        var act = () => _shared.Set(renamed);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RegisteringKeepsAStoreThatIsAlreadyInUse()
    {
        SharedWritingSystemStore.Register();

        SingletonsContainer.Get<CoreGlobalWritingSystemRepository>().Should().BeSameAs(_shared);
    }

    /// <summary>
    /// libpalaso copies a writing system after it saw that the shared store doesn't have it, and before it adds the copy there
    /// </summary>
    private sealed class ProjectWritingSystems(string path, CoreGlobalWritingSystemRepository shared)
        : CoreLdmlInFolderWritingSystemRepository(path, new MemorySettingsStore(), new MemorySettingsStore(), shared)
    {
        public Action<CoreWritingSystemDefinition>? BeforeAddingToShared { get; set; }

        protected override IWritingSystemFactory<CoreWritingSystemDefinition> CreateWritingSystemFactory() => new Factory(this);

        private sealed class Factory(ProjectWritingSystems project) : LdmlInFolderWritingSystemFactory<CoreWritingSystemDefinition>(project)
        {
            protected override CoreWritingSystemDefinition ConstructDefinition() => new();
            protected override CoreWritingSystemDefinition ConstructDefinition(string ietfLanguageTag) => new(ietfLanguageTag);

            protected override CoreWritingSystemDefinition ConstructDefinition(CoreWritingSystemDefinition ws, bool cloneId = false)
            {
                project.BeforeAddingToShared?.Invoke(ws);
                return new CoreWritingSystemDefinition(ws, cloneId);
            }
        }
    }
}
