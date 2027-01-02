using System.Reflection;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// liblcm has one list of fields for all projects, <see cref="FieldDescription.FieldDescriptors"/>, so tests that run side by side can get each other's.
/// Then a field seemed to be there already, and writing to it failed.
/// </summary>
public class CustomFieldsBesideAnotherProjectTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    [Fact]
    public async Task EveryFieldIsCreated_WhileTheListIsAnotherProjects()
    {
        await Import();
        CellarPropertyType[] types = [CellarPropertyType.String, CellarPropertyType.MultiUnicode];
        await using var other = SyncFixture.Create();
        await other.InitializeAsync();
        CreateCustomFields(other.FwDataApi, types);
        FieldDescription.ClearDataAbout();
        var othersFields = FieldDescription.FieldDescriptors(other.FwDataApi.Cache);
        var list = typeof(FieldDescription).GetField("s_fieldDescriptors", BindingFlags.Static | BindingFlags.NonPublic)!;
        // Happens about once in 1000 calls when four projects ask for their fields at once
        var stop = false;
        var otherTests = Enumerable.Range(0, 3).Select(_ => new Thread(() =>
        {
            while (!Volatile.Read(ref stop)) list.SetValue(null, othersFields);
        })).ToArray();
        foreach (var otherTest in otherTests) otherTest.Start();
        try
        {
            CreateCustomFields(types);
        }
        finally
        {
            Volatile.Write(ref stop, true);
            foreach (var otherTest in otherTests) otherTest.Join();
            FieldDescription.ClearDataAbout();
        }

        await CreateEntry(FwData, "A");
        foreach (var type in types)
            await FwData.SetCustomFieldTexts<Entry>(Id("A"), Id("A"), [new(Field(type, ofASense: false), "en", new RichString("text", "en"))]);
        (await FwData.GetCustomFieldDefinitions().CountAsync()).Should().Be(4);
    }
}
