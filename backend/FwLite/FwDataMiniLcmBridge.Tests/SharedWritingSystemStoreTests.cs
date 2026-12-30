using System.Reflection;
using FwDataMiniLcmBridge.LcmUtils;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Utils;
using SIL.Lexicon;
using SIL.WritingSystems;
using SIL.WritingSystems.Migration;

namespace FwDataMiniLcmBridge.Tests;

public sealed class SharedWritingSystemStoreTests : IDisposable
{
    private readonly string _tag = $"qaa-x-{Guid.NewGuid().ToString("N")[..8]}";
    private readonly string _folder = Directory.CreateTempSubdirectory("shared-ws-").FullName;
    private readonly string _sharedFolder;
    // Not the real one: tests that run at the same time save that, together with what we only added
    private readonly SharedWritingSystemStore _shared;

    public SharedWritingSystemStoreTests()
    {
        ProjectLoader.Init();
        _sharedFolder = Path.Combine(_folder, "shared");
        _shared = InSharedFolder(SharedWritingSystemStore.Create);
    }

    public void Dispose()
    {
        _shared.Dispose();
        Directory.Delete(_folder, true);
    }

    private CoreGlobalWritingSystemRepository OtherApp() => InSharedFolder(() => new CoreGlobalWritingSystemRepository());

    private T InSharedFolder<T>(Func<T> create)
    {
        // the way libpalaso's own tests change the folder
        var field = typeof(GlobalWritingSystemRepository<WritingSystemDefinition>)
            .GetField("_defaultBasePath", BindingFlags.Static | BindingFlags.NonPublic)!;
        var before = GlobalWritingSystemRepository.DefaultBasePath;
        field.SetValue(null, _sharedFolder);
        try
        {
            return create();
        }
        finally
        {
            field.SetValue(null, before);
        }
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
        using var otherApp = OtherApp();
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

        using var otherApp = OtherApp();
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
    public void AnotherAppsLaterChangeIsReadAndSurvivesOurSave()
    {
        using var otherApp = OtherApp();
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
        SaveFont(otherApp, "First Font");
        _shared.Get(_tag).DefaultFont.Name.Should().Be("First Font");

        SaveFont(otherApp, "A Later Font");

        _shared.Get(_tag).DefaultFont.Name.Should().Be("A Later Font");
        _shared.Save();
        otherApp.Get(_tag).DefaultFont.Name.Should().Be("A Later Font");
    }

    [Fact]
    public void AnUnsavedReplacementSurvivesWhenAnotherAppSavesAWritingSystemThatWeOnlyAdded()
    {
        using var otherApp = OtherApp();
        SaveFont(otherApp, "Old Font");
        _shared.Replace(_tag, WithFont(_tag, "New Font"));
        var added = $"{_tag}-added";
        _shared.Set(new CoreWritingSystemDefinition(added) { Id = added });
        otherApp.Set(new CoreWritingSystemDefinition(added) { Id = added });
        otherApp.Save();

        _shared.Contains(added).Should().BeTrue();
        _shared.Save();

        otherApp.Get(_tag).DefaultFont.Name.Should().Be("New Font");
    }

    [Fact]
    public void OurChangedWritingSystemIsKeptWhenAnotherAppSavesTheSameOnes()
    {
        using var otherApp = OtherApp();
        var added = $"{_tag}-added";
        var changed = WithFont(_tag, "Our Font");
        changed.ForceChanged();
        _shared.Set(changed);
        _shared.Set(new CoreWritingSystemDefinition(added) { Id = added });
        otherApp.Set(new CoreWritingSystemDefinition(added) { Id = added });
        SaveFont(otherApp, "Their Font");

        _shared.Get(_tag).DefaultFont.Name.Should().Be("Our Font");
        _shared.Save();

        otherApp.Get(_tag).DefaultFont.Name.Should().Be("Our Font");
    }

    [Fact]
    public void TheStoreRecoversWhenItDoesNotKnowWhichWritingSystemIsTheCause()
    {
        using var otherApp = OtherApp();
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
        var onlyAdded = typeof(SharedWritingSystemStore).GetField("_onlyAdded", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((HashSet<string>)onlyAdded.GetValue(_shared)!).Clear();
        SaveFont(otherApp, "Font");

        _shared.Get(_tag).DefaultFont.Name.Should().Be("Font");
    }

    [Fact]
    public void AWritingSystemThatCannotBeWrittenFailsTheSaveAndNothingElse()
    {
        var unwritable = new CoreWritingSystemDefinition(_tag) { Id = _tag };
        // libpalaso's LDML writer throws the same exception for this as when another app saved first
        unwritable.SpellCheckDictionaries.Add(new SpellCheckDictionaryDefinition((SpellCheckDictionaryFormat)99));
        _shared.Set(unwritable);
        var added = $"{_tag}-added";
        _shared.Set(new CoreWritingSystemDefinition(added) { Id = added });

        var act = () => _shared.Save();

        act.Should().Throw<KeyNotFoundException>();
        using var otherApp = OtherApp();
        otherApp.Set(new CoreWritingSystemDefinition(added) { Id = added });
        otherApp.Save();
        _shared.Contains(added).Should().BeTrue();
    }

    [Fact]
    public void AnotherAppCanWriteTheTagInAnotherCase()
    {
        _shared.Set(new CoreWritingSystemDefinition(_tag) { Id = _tag });
        var file = _shared.GetFilePathFromLanguageTag(_tag.ToUpperInvariant());
        using (var otherApp = OtherApp())
        {
            SaveFont(otherApp, "Font");
            File.Move(_shared.GetFilePathFromLanguageTag(_tag), file);
        }

        try
        {
            _shared.Contains(_tag).Should().BeTrue();
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void AStoreInANewFolderLeavesTheFolderToTheMigration()
    {
        _shared.PathToWritingSystems.Should().StartWith(_sharedFolder);
        new GlobalWritingSystemRepositoryMigrator(_sharedFolder).NeedsMigration().Should().BeTrue();

        _shared.Count.Should().Be(0);
        using var later = InSharedFolder(SharedWritingSystemStore.Create);
        Directory.Exists(later.PathToWritingSystems).Should().BeTrue("a folder that was already there stays, also when it is empty");
    }

    private void SaveFont(CoreGlobalWritingSystemRepository app, string font)
    {
        if (app.Contains(_tag)) app.Replace(_tag, WithFont(_tag, font));
        else app.Set(WithFont(_tag, font));
        app.Save();
    }

    private static CoreWritingSystemDefinition WithFont(string tag, string font)
    {
        var ws = new CoreWritingSystemDefinition(tag) { Id = tag, DefaultFont = new FontDefinition(font) };
        ws.DateModified = DateTime.UtcNow;
        ws.AcceptChanges();
        return ws;
    }

    [Fact]
    public void RegisteringKeepsAStoreThatIsAlreadyInUse()
    {
        // the way liblcm gets it for each project
        var used = SingletonsContainer.Get<CoreGlobalWritingSystemRepository>();
        used.Should().BeOfType<SharedWritingSystemStore>();

        SharedWritingSystemStore.Register();

        SingletonsContainer.Get<CoreGlobalWritingSystemRepository>().Should().BeSameAs(used);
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
