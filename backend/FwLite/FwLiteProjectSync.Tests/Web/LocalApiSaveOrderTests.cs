using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge;
using FwLiteShared.Services;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests.Web;

/// <summary>
/// liblcm takes one edit at a time. Two at once break the project until it is closed: every later edit is refused, or never answered.
/// </summary>
public class LocalApiSaveOrderTests(TwoKindsLocalApiFixture server) : IClassFixture<TwoKindsLocalApiFixture>
{
    private const string Api = $"/api/mini-lcm/FwData/{LocalApiFixture.ProjectCode}";
    private FwDataProject Project => server.Services.GetRequiredService<FieldWorksProjectList>().GetProject(LocalApiFixture.ProjectCode)!;
    private ProjectSaveQueue SaveQueue => server.Services.GetRequiredService<ProjectSaveQueue>();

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
    public async Task AnEditWaitsForTheOneThatAWindowIsSaving()
    {
        var entry = await Create("before");
        var windowIsSaving = new TaskCompletionSource<bool>();
        var window = SaveQueue.Run(Project, () => windowIsSaving.Task);

        var rename = Rename(entry, "after");
        await Task.WhenAny(rename, Task.Delay(TimeSpan.FromSeconds(2)));
        rename.IsCompleted.Should().BeFalse("an edit in a window is still being saved");

        windowIsSaving.SetResult(true);
        await window;
        using var renamed = await rename;
        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await IsInFile("after")).Should().BeTrue();
    }

    [Fact]
    public async Task ReadingDoesNotSaveWhatAWindowIsChanging()
    {
        var entry = await Create("read");
        using var window = server.Services.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Project, saveOnDispose: false);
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
        using var api = server.Services.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Project, saveOnDispose: false);
        var window = Task.Run(async () =>
        {
            for (var i = 1; i <= 40; i++)
            {
                var text = $"window {i}";
                await SaveQueue.Run(Project, async () =>
                {
                    var before = (await api.GetEntry(ofWindow["id"]!.GetValue<Guid>()))!;
                    var after = before.Copy();
                    after.LexemeForm["en"] = text;
                    await api.UpdateEntry(before, after);
                    api.Save();
                    return true;
                });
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
