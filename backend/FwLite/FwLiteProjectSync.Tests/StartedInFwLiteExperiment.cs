using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// What a server would do with a dictionary that was started in FW Lite, once a FieldWorks project is sent to it.
/// The results are explained in lab/start-without-fieldworks/README.md.
/// </summary>
public class StartedInFwLiteExperiment(ITestOutputHelper output)
{
    [Theory]
    [InlineData("import-into-empty", "sw", "sw", "fwword,liteword(pos)", "sw")]
    // Not what we want: every word from FW Lite is deleted
    [InlineData("download-first", "sw", "sw", "fwword", "sw")]
    // Not what we want either: two unrelated dictionaries are mixed
    [InlineData("import-into-empty", "sw", "de", "fwword,liteword(pos)", "sw,de")]
    public async Task Run(string order, string liteWs, string fwWs, string expectedWords, string expectedVernacular)
    {
        var name = $"exp-{order}-{fwWs}";
        if (Directory.Exists(name)) Directory.Delete(name, true);
        await using var root = new ServiceCollection().AddSyncServices(name, mockFwProjectLoader: false).BuildServiceProvider();
        await using var phoneScope = root.CreateAsyncScope();
        await using var headScope = root.CreateAsyncScope();
        var head = headScope.ServiceProvider;
        Directory.CreateDirectory(head.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder);
        Directory.CreateDirectory(head.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ProjectPath);
        var projects = root.GetRequiredService<CrdtProjectsService>();
        // the phone
        var phoneProject = await projects.CreateProjectFromTemplate(new("Phone", "phone", Role: UserProjectRole.Manager), liteWs);
        var phone = (CrdtMiniLcmApi)await phoneScope.ServiceProvider.OpenCrdtProject(phoneProject);
        var noun = await phone.GetPartsOfSpeech().FirstAsync(p => p.Name["en"] == "Noun");
        var lite = await phone.CreateEntry(new Entry { LexemeForm = { { liteWs, "liteword" } }, Senses = [new Sense { Gloss = { { "en", "lite" } }, PartOfSpeechId = noun.Id }] });
        // FieldWorks
        var fwProject = new FwDataProject("fw", head.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder);
        root.GetRequiredService<IProjectLoader>().NewProject(fwProject, "en", fwWs).Dispose();
        var fw = root.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(fwProject, false);
        await fw.CreateEntry(new Entry { LexemeForm = { { fwWs, "fwword" } }, Senses = [new Sense { Gloss = { { "en", "fw" } } }] });
        // FwHeadless
        var headProject = await projects.CreateProject(new("crdt", "crdt", Id: phoneProject.Data!.Id, FwProjectId: fw.ProjectId));
        var headApi = (CrdtMiniLcmApi)await head.OpenCrdtProject(headProject);
        var headModel = head.GetRequiredService<DataModel>();
        var phoneModel = phoneScope.ServiceProvider.GetRequiredService<DataModel>();
        var sync = head.GetRequiredService<CrdtFwdataProjectSyncService>();
        var snapshots = head.GetRequiredService<ProjectSnapshotService>();
        async Task Show(string when)
        {
            foreach (var (who, api) in new (string, IMiniLcmApi)[] { ("phone", phone), ("head", headApi), ("fw", fw) })
            {
                var ws = await api.GetWritingSystems();
                var words = await api.GetAllEntries().Select(Describe).ToArrayAsync();
                output.WriteLine($"{when} {who}: [{string.Join(",", words.Order())}] pos={await api.GetPartsOfSpeech().CountAsync()} dom={await api.GetSemanticDomains().CountAsync()} cft={await api.GetComplexFormTypes().CountAsync()} morph={await api.GetMorphTypes().CountAsync()} pub={await api.GetPublications().CountAsync()} v={string.Join(",", ws.Vernacular.Select(w => w.WsId))} a={string.Join(",", ws.Analysis.Select(w => w.WsId))}");
            }
        }

        if (order == "download-first") await headModel.SyncWith(phoneModel);
        var r1 = await sync.Import(headApi, fw);
        await snapshots.RegenerateProjectSnapshot(headApi, fwProject, false);
        await headModel.SyncWith(phoneModel);
        await Show($"after 1st ({r1.CrdtChanges},{r1.FwdataChanges})");
        for (var i = 2; i < 4; i++)
        {
            await headModel.SyncWith(phoneModel);
            var r = await sync.Sync(headApi, fw, (await snapshots.GetProjectSnapshot(fwProject))!);
            await snapshots.RegenerateProjectSnapshot(headApi, fwProject, false);
            await headModel.SyncWith(phoneModel);
            await Show($"after sync {i} ({r.CrdtChanges},{r.FwdataChanges})");
        }

        foreach (var api in new IMiniLcmApi[] { phone, headApi, fw })
        {
            var words = await api.GetAllEntries().Select(Describe).ToArrayAsync();
            string.Join(",", words.Order()).Should().Be(expectedWords);
            string.Join(",", (await api.GetWritingSystems()).Vernacular.Select(ws => ws.WsId)).Should().Be(expectedVernacular);
            // nothing from the template is doubled
            (await api.GetPartsOfSpeech().CountAsync()).Should().Be(5);
            (await api.GetSemanticDomains().CountAsync()).Should().Be(1792);
            (await api.GetComplexFormTypes().CountAsync()).Should().Be(7);
            (await api.GetMorphTypes().CountAsync()).Should().Be(19);
            (await api.GetPublications().CountAsync()).Should().Be(1);
        }

        static string Describe(Entry e) => e.LexemeForm.Values.Values.First() + (e.Senses.Any(s => s.PartOfSpeechId is not null) ? "(pos)" : "");
    }
}
