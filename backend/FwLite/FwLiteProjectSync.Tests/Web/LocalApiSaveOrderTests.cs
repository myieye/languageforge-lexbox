using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests.Web;

/// <summary>
/// A FieldWorks project that a window and the local web API use at the same time.
/// </summary>
public class LocalApiSaveOrderTests(TwoKindsLocalApiFixture server) : IClassFixture<TwoKindsLocalApiFixture>
{
    private const string Api = $"/api/mini-lcm/FwData/{LocalApiFixture.ProjectCode}";
    private FwDataProject Project => server.Services.GetRequiredService<FieldWorksProjectList>().GetProject(LocalApiFixture.ProjectCode)!;
    private FwDataFactory Factory => server.Services.GetRequiredService<FwDataFactory>();

    private async Task<JsonObject> Create(string word)
    {
        using var created = await server.Client.PostAsJsonAsync($"{Api}/entry", new JsonObject { ["lexemeForm"] = new JsonObject { ["en"] = word } });
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private Task<HttpResponseMessage> Rename(JsonObject entry, string word)
    {
        var after = entry.DeepClone();
        after["lexemeForm"]!["en"] = word;
        return server.Client.PutAsJsonAsync($"{Api}/entry/{entry["id"]}", new JsonObject { ["before"] = entry.DeepClone(), ["after"] = after });
    }

    /// <summary>liblcm writes the file on another thread.</summary>
    private async Task<bool> IsInFile(string word, int seconds = 10)
    {
        for (var i = 0; i < seconds * 5; i++)
        {
            if ((await File.ReadAllTextAsync(Project.FilePath)).Contains($">{word}<")) return true;
            await Task.Delay(200);
        }
        return false;
    }

    [Fact]
    public async Task AnAnsweredEditIsKeptWhenTheProjectIsClosedRightAway()
    {
        var entry = await Create("answered 0");
        for (var i = 1; i <= 10; i++)
        {
            using var renamed = await Rename(entry, $"answered {i}");
            await Factory.CloseProjectAsync(Project);
            renamed.StatusCode.Should().Be(HttpStatusCode.OK);
            entry = (await renamed.Content.ReadFromJsonAsync<JsonObject>())!;
            (await IsInFile($"answered {i}", seconds: 1)).Should().BeTrue($"edit {i} was answered");
        }
    }

    [Fact]
    public async Task AnAnsweredDeletionIsInTheFile()
    {
        var entry = await Create("deleted");
        (await IsInFile("deleted")).Should().BeTrue();
        using var deleted = await server.Client.DeleteAsync($"{Api}/entry/{entry["id"]}");
        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        for (var i = 0; i < 50 && await IsInFile("deleted", seconds: 1); i++) await Task.Delay(200);
        (await IsInFile("deleted", seconds: 1)).Should().BeFalse();
    }

    [Fact]
    public async Task ARefusedEditIsNotStored()
    {
        var entry = await Create("not refused");
        var after = entry.DeepClone();
        after["lexemeForm"]!["en"] = "refused";
        after["lexemeForm"]!["xx-unknown"] = "refused";
        using var refused = await server.Client.PutAsJsonAsync($"{Api}/entry/{entry["id"]}", new JsonObject { ["before"] = entry.DeepClone(), ["after"] = after });
        refused.IsSuccessStatusCode.Should().BeFalse();

        using var renamed = await Rename(entry, "edited after that");
        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await IsInFile("edited after that")).Should().BeTrue();
        (await IsInFile("refused", seconds: 1)).Should().BeFalse();
    }

    [Fact]
    public async Task AFailedSaveIsNotAnsweredWithOk_AndTheNextSaveTakesTheEditAlong()
    {
        var entry = await Create("before the failure");
        using var window = Factory.GetFwDataMiniLcmApi(Project, saveOnDispose: false);
        var saves = window.Cache.ServiceLocator.GetInstance<IUndoStackManager>();
        void Fail(object? sender, SaveEventArgs args) => throw new IOException("The disk is full");
        saves.OnSave += Fail;
        try
        {
            using var renamed = await Rename(entry, "failed update");
            renamed.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
            using var created = await server.Client.PostAsJsonAsync($"{Api}/entry", new JsonObject { ["lexemeForm"] = new JsonObject { ["en"] = "failed create" } });
            created.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        }
        finally
        {
            saves.OnSave -= Fail;
        }
        (await IsInFile("failed update", seconds: 1)).Should().BeFalse();

        await Create("after the failure");
        (await IsInFile("after the failure")).Should().BeTrue();
        (await IsInFile("failed update", seconds: 1)).Should().BeTrue();
        (await IsInFile("failed create", seconds: 1)).Should().BeTrue();
    }

    [Fact]
    public async Task ReadingDoesNotSaveWhatAWindowIsChanging()
    {
        var entry = await Create("read");
        using var window = Factory.GetFwDataMiniLcmApi(Project, saveOnDispose: false);
        var before = (await window.GetEntry(entry["id"]!.GetValue<Guid>()))!;
        var after = before.Copy();
        after.LexemeForm["en"] = "unfinished";
        await window.UpdateEntry(before, after);

        (await server.Client.GetStringAsync($"{Api}/entries")).Should().Contain("unfinished");
        (await IsInFile("unfinished", seconds: 2)).Should().BeFalse();
        window.Save();
        (await IsInFile("unfinished")).Should().BeTrue();
    }

    [Fact]
    public async Task EditsFromAWindowAndTheApiAtTheSameTimeAreAllSaved()
    {
        var ofWindow = await Create("window");
        var ofApi = await Create("api");
        using var api = Factory.GetFwDataMiniLcmApi(Project, saveOnDispose: false);
        var window = Task.Run(async () =>
        {
            for (var i = 1; i <= 40; i++)
            {
                var text = $"window {i}";
                var before = (await api.GetEntry(ofWindow["id"]!.GetValue<Guid>()))!;
                var after = before.Copy();
                after.LexemeForm["en"] = text;
                await api.UpdateEntry(before, after);
                api.Save();
            }
        });
        for (var i = 1; i <= 40; i++)
        {
            using var renamed = await Rename(ofApi, $"api {i}");
            renamed.StatusCode.Should().Be(HttpStatusCode.OK);
            ofApi = (await renamed.Content.ReadFromJsonAsync<JsonObject>())!;
        }
        await window;

        var stored = await server.Client.GetStringAsync($"{Api}/entries");
        stored.Should().Contain("\"window 40\"").And.Contain("\"api 40\"");
        (await IsInFile("window 40")).Should().BeTrue();
        (await IsInFile("api 40")).Should().BeTrue();
    }
}
