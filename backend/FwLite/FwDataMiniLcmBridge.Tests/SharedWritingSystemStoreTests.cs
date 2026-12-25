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
        if (_shared.Contains(_tag)) _shared.Remove(_tag);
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
