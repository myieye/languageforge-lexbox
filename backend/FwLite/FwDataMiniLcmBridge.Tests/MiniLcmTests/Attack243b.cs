using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;
namespace FwDataMiniLcmBridge.Tests;
[Collection(ProjectLoaderFixture.Name)]
public class Attack243b(ProjectLoaderFixture fixture, ITestOutputHelper output)
{
    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public async Task Del(int what)
    {
        var api = fixture.NewProjectApi("x", "en", "en");
        var p = await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } });
        var a = await api.CreateEntry(new Entry { LexemeForm = { { "en", "a" } }, Senses = [new Sense { Id = Guid.NewGuid(), PartOfSpeechId = what == 3 ? null : p.Id }] });
        var b = await api.CreateEntry(new Entry { LexemeForm = { { "en", "b" } }, Senses = [new Sense { Id = Guid.NewGuid() }] });
        var ea = api.EntriesRepository.GetObject(a.Id); var eb = api.EntriesRepository.GetObject(b.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("x", "y", api.Cache.ActionHandlerAccessor, () =>
        {
            if (what == 3) { var m = api.Cache.ServiceLocator.GetInstance<IMoStemMsaFactory>().Create(); ea.MorphoSyntaxAnalysesOC.Add(m); eb.SensesOS[0].MorphoSyntaxAnalysisRA = m; }
            else eb.SensesOS[0].MorphoSyntaxAnalysisRA = ea.SensesOS[0].MorphoSyntaxAnalysisRA;
        });
        if (what == 0) await api.DeleteEntry(a.Id);
        if (what == 1) await api.DeleteSense(a.Id, a.Senses[0].Id);
        if (what == 2 || what == 3) await api.DeleteSense(b.Id, b.Senses[0].Id);
        output.WriteLine($"{what}: b sense msa {(what < 2 ? eb.SensesOS[0].MorphoSyntaxAnalysisRA?.ToString() ?? "LOST" : "")}, a msas valid {(what > 0 ? string.Join(",", ea.MorphoSyntaxAnalysesOC.Select(m => m.IsValidObject)) : "")}");
    }
}
