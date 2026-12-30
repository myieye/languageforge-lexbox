using System.Xml.Linq;
using LexCore.Sync;
using MiniLcm;

namespace Testing.FwHeadless.Services;

/// <summary>
/// FieldWorks swaps the lexeme form of a word with a new allomorph, and the sync that finds it goes wrong.
/// A correction of the old form, by someone who hasn't seen the swap, must still reach that form.
/// </summary>
public class InterruptedSwapTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    public static TheoryData<SendReceiveFault?, CrashPoint?, bool> Faults()
    {
        var data = new TheoryData<SendReceiveFault?, CrashPoint?, bool>
        {
            { null, null, false },
            { null, null, true },
            { SendReceiveFault.PushFails, null, true },
            { null, CrashPoint.BeforeSavingFwData, true },
            { null, CrashPoint.AfterSendReceive, true },
        };
        foreach (var fault in Enum.GetValues<SendReceiveFault>()) data.Add(fault, null, false);
        foreach (var crash in Enum.GetValues<CrashPoint>()) data.Add(null, crash, false);
        return data;
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task ACorrectionOfTheOldForm_ReachesIt(SendReceiveFault? fault, CrashPoint? crash, bool typedBeforeTheSync)
    {
        await using var simulation = await template.StartSimulation();
        var entryId = simulation.LiteWord.EntryId;
        var shown = (await simulation.InLite(api => api.GetEntry(entryId)))!;
        var corrected = shown.Copy();
        corrected.LexemeForm["en"] = "word-corrected";
        Task Correct() => simulation.InLite(api => api.UpdateEntry(shown, corrected));

        // so that there is something to send
        await simulation.EditInLite("one");
        if (typedBeforeTheSync) await Correct();
        SwapInNewForm(simulation, entryId, "swapped-in");
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        await simulation.SyncUnlessKilled();
        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        simulation.NextCrash.Should().BeNull("the crash should have happened");
        if (!typedBeforeTheSync) await Correct();

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        FormsInFieldWorks(simulation, entryId).Should().Be(("swapped-in", "word-corrected"));
        (await simulation.InLite(api => api.GetEntry(entryId)))!.LexemeForm["en"].Should().Be("swapped-in");
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
    }

    [Theory]
    [MemberData(nameof(Many))]
    public async Task ZzRepeat(int i)
    {
        var template = new SyncSimulationTemplate(); if (i % 3 == 0) { await template.InitializeAsync(); _last = template; } else template = _last;
        await using var simulation = await template.StartSimulation();
        var entryId = simulation.LiteWord.EntryId;
        var shown = (await simulation.InLite(api => api.GetEntry(entryId)))!;
        var corrected = shown.Copy();
        corrected.LexemeForm["en"] = "word-corrected";
        await simulation.EditInLite("one");
        await simulation.InLite(api => api.UpdateEntry(shown, corrected));
        SwapInNewForm(simulation, entryId, "swapped-in");
        List<string> log = [$"{i} lite {simulation.LiteWord.EntryId} fw {simulation.FieldWorksWord.EntryId}"];
        for (var n = 0; n < 4; n++)
        {
            var r = await simulation.Sync();
            var es = await simulation.InLite(async api => await api.GetAllEntries().ToArrayAsync());
            log.Add($"{r.SyncResult} " + string.Join(" ; ", es.Select(e => $"{e.Id.ToString()[..4]} {e.LexemeForm["en"]} #{e.HomographNumber}")) + " FW " + string.Join(" ; ", XDocument.Parse(simulation.Hub.ServerFwData).Root!.Elements("rt").Where(x => x.Attribute("class")!.Value == "LexEntry").Select(x => x.Attribute("guid")!.Value[..4] + "#" + x.Element("HomographNumber")?.Attribute("val")?.Value)));
        }
        if (!log[^1].Contains("CrdtChanges = 0, FwdataChanges = 0") || !log[^2].Contains("CrdtChanges = 0, FwdataChanges = 0")) throw new InvalidOperationException("ZZ " + string.Join("\nZZ ", log));
    }
    private static SyncSimulationTemplate _last = null!;
    public static TheoryData<int> Many() { var d = new TheoryData<int>(); for (var i = 0; i < 60; i++) d.Add(i); return d; }

    private static XElement Object(XDocument fwdata, string guid) => fwdata.Root!.Elements("rt").Single(rt => rt.Attribute("guid")!.Value == guid);

    private static void SwapInNewForm(SyncSimulation simulation, Guid entryId, string text) => simulation.Hub.EditInFieldWorks(fwdata =>
    {
        var document = XDocument.Parse(fwdata, LoadOptions.PreserveWhitespace);
        var entry = Object(document, entryId.ToString());
        var link = entry.Element("LexemeForm")!.Element("objsur")!;
        var newForm = new XElement(Object(document, link.Attribute("guid")!.Value));
        newForm.SetAttributeValue("guid", Guid.NewGuid());
        newForm.Element("Form")!.Element("AUni")!.Value = text;
        document.Root!.Add(newForm);
        entry.Element("AlternateForms").Should().BeNull();
        entry.Add(new XElement("AlternateForms", new XElement(link)));
        link.SetAttributeValue("guid", newForm.Attribute("guid")!.Value);
        return document.Declaration + Environment.NewLine + document;
    });

    private static (string LexemeForm, string Allomorph) FormsInFieldWorks(SyncSimulation simulation, Guid entryId)
    {
        var document = XDocument.Parse(simulation.Hub.ServerFwData);
        var entry = Object(document, entryId.ToString());
        return (Text("LexemeForm"), Text("AlternateForms"));

        string Text(string property) =>
            Object(document, entry.Element(property)!.Elements("objsur").Single().Attribute("guid")!.Value).Element("Form")!.Element("AUni")!.Value;
    }
}
