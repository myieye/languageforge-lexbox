using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwDataMiniLcmBridge.Tests;

public class CustomFieldValueFacts(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly ServiceProvider _services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
    private FwDataProject _project = null!;
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private FwDataFactory Factory => _services.GetRequiredService<FwDataFactory>();
    private FwDataMiniLcmApi Api => Factory.GetFwDataMiniLcmApi(_project, false);
    private LcmCache Cache => Api.Cache;
    private ISilDataAccessManaged Data => (ISilDataAccessManaged)Cache.DomainDataByFlid;
    private ILexSense Sense => Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(_senseId);

    public async Task InitializeAsync()
    {
        var config = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value;
        Directory.CreateDirectory(config.ProjectsFolder);
        _project = new FwDataProject($"cf-facts_{Guid.NewGuid()}", config.ProjectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
        await Api.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Id = _senseId, Gloss = { ["en"] = "gloss" } }] });
    }

    public async Task DisposeAsync()
    {
        await Factory.CloseProjectAsync(_project);
        await _services.DisposeAsync();
        Directory.Delete(_project.ProjectFolder, true);
    }

    private void Do(Action action) => NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, action);

    private int AddField(string name, CellarPropertyType type, int destination = 0, Guid list = default)
    {
        var field = new FieldDescription(Cache) { Class = LexSenseTags.kClassId, Name = name, Userlabel = name, HelpString = "", Type = type, DstCls = destination, ListRootId = list };
        Do(field.UpdateCustomField);
        return field.Id;
    }

    private int Flid(string name) => Cache.MetaDataCacheAccessor.GetFieldId2(LexSenseTags.kClassId, name, false);

    private async Task<string> SaveAndClose(string what)
    {
        Api.Save();
        await Factory.CloseProjectAsync(_project);
        var sense = XDocument.Load(_project.FilePath).Descendants("rt").Single(e => e.Attribute("guid")!.Value == _senseId.ToString());
        var text = string.Join(" ", sense.Elements("Custom").Select(e => e.ToString(SaveOptions.DisableFormatting)));
        output.WriteLine($"FILE {what}: {text}");
        return text;
    }

    [Fact]
    public async Task Dates()
    {
        output.WriteLine($"unknown day {GenDate.UnknownDay} month {GenDate.UnknownMonth} year {GenDate.UnknownYear}, years {GenDate.MinYear} to {GenDate.MaxYear}, {string.Join(",", Enum.GetValues<GenDate.PrecisionType>().Select(v => $"{v}={(int)v}"))}");
        AddField("Date", CellarPropertyType.GenDate);
        await SaveAndClose("never set");
        output.WriteLine($"unset: empty={Data.get_GenDateProp(Sense.Hvo, Flid("Date")).IsEmpty}");
        (string, Func<GenDate>)[] dates =
        [
            ("exact", () => new(GenDate.PrecisionType.Exact, 2, 3, 1950, true)), ("approx", () => new(GenDate.PrecisionType.Approximate, 2, 3, 1950, true)),
            ("before", () => new(GenDate.PrecisionType.Before, 2, 3, 1950, true)), ("after", () => new(GenDate.PrecisionType.After, 2, 3, 1950, true)),
            ("year only", () => new(GenDate.PrecisionType.Approximate, GenDate.UnknownMonth, GenDate.UnknownDay, 1950, true)),
            ("month", () => new(GenDate.PrecisionType.Exact, 7, GenDate.UnknownDay, 1950, true)),
            ("bc", () => new(GenDate.PrecisionType.Before, 7, 4, 44, false)), ("bc year", () => new(GenDate.PrecisionType.Exact, 0, 0, 1000, false)),
            ("year 1", () => new(GenDate.PrecisionType.Exact, 0, 0, 1, true)), ("no year?", () => new(GenDate.PrecisionType.Exact, 7, 4, 0, true)),
            ("max", () => new(GenDate.PrecisionType.Exact, 12, 31, 9999, true)), ("empty", () => new GenDate()), ("exact year", () => new(GenDate.PrecisionType.Exact, GenDate.UnknownMonth, GenDate.UnknownDay, 1950, true)), ("day without month", () => new(GenDate.PrecisionType.Exact, GenDate.UnknownMonth, 5, 1950, true)), ("raw int", () => new GenDate(195002033))
        ];
        foreach (var (name, make) in dates)
        {
            GenDate date;
            try { date = make(); } catch (Exception e) { output.WriteLine($"{name}: {e.Message}"); continue; }
            Do(() => Data.SetGenDate(Sense.Hvo, Flid("Date"), date));
            await SaveAndClose(name);
            var read = Data.get_GenDateProp(Sense.Hvo, Flid("Date"));
            output.WriteLine($"   {name}: same={read.Equals(date)} empty={read.IsEmpty} '{read}' long='{Try(read.ToLongString)}' short='{Try(read.ToShortString)}' xml='{Try(read.ToXMLExportShortString)}' {read.Year}/{read.Month}/{read.Day} {read.Precision} AD={read.IsAD} int={read.ToInt()}");
        }
        // what another program or an old version may have written
        foreach (var raw in new[] { "0", "195000000", "195013401", "195002309", "20261230", "-4407041", "1", "abc", "", "99999999991" })
        {
            Do(() => Data.SetGenDate(Sense.Hvo, Flid("Date"), dates[0].Item2()));
            Api.Save();
            await Factory.CloseProjectAsync(_project);
            var file = XDocument.Load(_project.FilePath);
            file.Descendants("rt").Single(e => e.Attribute("guid")!.Value == _senseId.ToString()).Element("Custom")!.SetAttributeValue("val", raw);
            file.Save(_project.FilePath);
            try
            {
                var read = Data.get_GenDateProp(Sense.Hvo, Flid("Date"));
                output.WriteLine($"RAW {raw}: empty={read.IsEmpty} '{Try(read.ToLongString)}' {read.Year}/{read.Month}/{read.Day} {read.Precision} AD={read.IsAD}");
            }
            catch (Exception e)
            {
                await Factory.CloseProjectAsync(_project);
                output.WriteLine($"RAW {raw}: {e.GetType().Name} {e.Message.Split('\n')[0]}");
                file.Descendants("rt").Single(x => x.Attribute("guid")!.Value == _senseId.ToString()).Element("Custom")!.SetAttributeValue("val", "0");
                file.Save(_project.FilePath);
            }
        }
    }

    private static T? Try<T>(Func<T> f)
    {
        try { return f(); } catch (Exception e) { return typeof(T) == typeof(string) ? (T)(object)$"!{e.GetType().Name}" : default; }
    }

    /// <summary>Every number that liblcm takes for a date is one for us, with the same parts, and no other</summary>
    [Fact]
    public void OurReadingOfADate_IsThatOfLiblcm()
    {
        var random = new Random(1);
        var numbers = new List<int> { 0, 1, 2, 3, 9, -1, int.MaxValue, int.MinValue, 7041, 2291, 2301, 190002291, 200002291, 195000051, -4400001, -4400000, -4407041 };
        for (var i = 0; i < 200_000; i++) numbers.Add((random.Next(4) == 0 ? -1 : 1) * (random.Next(0, 2100) * 100000 + random.Next(0, 14) * 1000 + random.Next(0, 33) * 10 + random.Next(0, 5)));
        var differences = new List<string>();
        foreach (var number in numbers)
        {
            GenDateNumber? theirs = null;
            try
            {
                var parts = new GenDate(number);
                // The constructor from a number checks nothing, this one does, and so does reading a value of a field
                var date = new GenDate(parts.Precision, parts.Month, parts.Day, parts.Year, parts.IsAD);
                if (parts.Precision is >= GenDate.PrecisionType.Before and <= GenDate.PrecisionType.After && !date.IsEmpty) theirs = new(date.Year, date.Month, date.Day, (GenDatePrecision)(int)date.Precision, !date.IsAD);
            }
            catch (ArgumentOutOfRangeException) { }
            if (GenDateNumber.Read(number) != theirs) differences.Add($"{number}: ours {GenDateNumber.Read(number)}, theirs {theirs}");
        }
        output.WriteLine($"CFV {differences.Count} of {numbers.Count}: {string.Join("; ", differences.Take(12))}");
        differences.Should().BeEmpty();
    }

    [Fact]
    public async Task Numbers()
    {
        AddField("Number", CellarPropertyType.Integer);
        await SaveAndClose("never set");
        output.WriteLine($"unset reads {Data.get_IntProp(Sense.Hvo, Flid("Number"))}, known to the cache: {Known("Number")}");
        await SaveAndClose("after reading");
        foreach (var number in new[] { 7, 0, -1, int.MaxValue, int.MinValue })
        {
            Do(() => Data.SetInt(Sense.Hvo, Flid("Number"), number));
            await SaveAndClose(number.ToString());
            output.WriteLine($"   reads {Data.get_IntProp(Sense.Hvo, Flid("Number"))} known {Known("Number")}");
        }
    }

    private bool Known(string name)
    {
        var field = typeof(LcmCache).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Single(f => f.FieldType == typeof(Dictionary<Tuple<ICmObject, int>, object>));
        return ((Dictionary<Tuple<ICmObject, int>, object>)field.GetValue(Cache)!).ContainsKey(Tuple.Create((ICmObject)Sense, Flid(name)));
    }

    [Fact]
    public async Task Lists()
    {
        Guid list = Guid.NewGuid(), a = Guid.NewGuid(), nested = Guid.NewGuid(), b = Guid.NewGuid();
        Do(() =>
        {
            var l = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().CreateUnowned("Reliability", Cache.DefaultAnalWs);
            list = l.Guid;
            var factory = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>();
            var item = factory.Create(a, l); item.Name.set_String(Cache.DefaultAnalWs, "checked");
            var child = factory.Create(nested, item); child.Name.set_String(Cache.DefaultAnalWs, "by two people");
            factory.Create(b, l).Abbreviation.set_String(Cache.DefaultAnalWs, "b");
        });
        AddField("Item", CellarPropertyType.ReferenceAtomic, CmPossibilityTags.kClassId, list);
        AddField("Items", CellarPropertyType.ReferenceCollection, CmPossibilityTags.kClassId, list);
        int Hvo(Guid id) => Cache.ServiceLocator.GetObject(id).Hvo;
        void Set(Guid one, params Guid[] many) => Do(() =>
        {
            Data.SetObjProp(Sense.Hvo, Flid("Item"), Hvo(one));
            Data.Replace(Sense.Hvo, Flid("Items"), 0, Data.get_VecSize(Sense.Hvo, Flid("Items")), [.. many.Select(Hvo)], many.Length);
        });
        void Show(string what)
        {
            int one;
            try { one = Data.get_ObjectProp(Sense.Hvo, Flid("Item")); } catch (Exception e) { output.WriteLine($"   {what}: ONE THROWS {e.GetType().Name}"); one = 0; }
            var many = Enumerable.Range(0, Data.get_VecSize(Sense.Hvo, Flid("Items"))).Select(i => Data.get_VecItem(Sense.Hvo, Flid("Items"), i)).Select(Name);
            output.WriteLine($"   {what}: one={(one == 0 ? "none" : Name(one))} many=[{string.Join(", ", many)}]");
        }
        string Name(int hvo) => ((ICmPossibility)Cache.ServiceLocator.GetObject(hvo)) is var p ? $"{p.Name.BestAnalysisAlternative.Text}|{p.Abbreviation.BestAnalysisAlternative.Text}|{p.ShortName}" : "";
        await SaveAndClose("never set"); Show("never set");
        Set(nested, b, nested, a, b); Show("set b, nested, a, b"); await SaveAndClose("b nested a b"); Show("reloaded");
        output.WriteLine($"   list owner: {Cache.ServiceLocator.GetInstance<ICmPossibilityListRepository>().GetObject(list).Owner?.ClassName ?? "none"}");
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(a).Delete());
        Show("after deleting a, which owns nested"); await SaveAndClose("deleted a"); Show("reloaded");
        // a reference to an item that isn't there: after a merge of two people's work
        Api.Save(); await Factory.CloseProjectAsync(_project);
        var file = XDocument.Load(_project.FilePath);
        var sense = file.Descendants("rt").Single(e => e.Attribute("guid")!.Value == _senseId.ToString());
        sense.Elements("Custom").Remove();
        var gone = Guid.NewGuid();
        sense.Add(XElement.Parse($"<Custom name=\"Item\"><objsur guid=\"{gone}\" t=\"r\" /></Custom>"), XElement.Parse($"<Custom name=\"Items\"><objsur guid=\"{gone}\" t=\"r\" /><objsur guid=\"{b}\" t=\"r\" /></Custom>"));
        file.Save(_project.FilePath);
        try { Show("dangling"); } catch (Exception e) { output.WriteLine("dangling: " + e.GetType().Name + e.Message); }
        Do(() => Sense.Gloss.set_String(Cache.DefaultAnalWs, "x"));
        await SaveAndClose("dangling, after an edit");
        // deleting the list itself
        output.WriteLine("   setting a field with a dangling item: " + TryText(() => { Set(b, b); return "ok"; }));
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityListRepository>().GetObject(list).Delete());
        output.WriteLine(TryText(() => { Show("list deleted"); return "   list deleted: read"; })); await SaveAndClose("list deleted");
        await foreach (var d in Api.GetCustomFieldDefinitions()) output.WriteLine($"   {d.Name} {d.Type} {d.DestinationClass} {d.ListId}");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ADeletedItem(bool reload, bool nestedOnly)
    {
        Guid list = default, a = Guid.NewGuid(), nested = Guid.NewGuid();
        Do(() =>
        {
            var l = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().CreateUnowned("Reliability", Cache.DefaultAnalWs);
            list = l.Guid;
            var factory = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>();
            factory.Create(nested, factory.Create(a, l));
        });
        var used = nestedOnly ? nested : a;
        AddField("Item", CellarPropertyType.ReferenceAtomic, CmPossibilityTags.kClassId, list);
        Do(() => Data.SetObjProp(Sense.Hvo, Flid("Item"), Cache.ServiceLocator.GetObject(used).Hvo));
        if (reload) await SaveAndClose("before");
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(a).Delete());
        output.WriteLine(TryText(() => "reads " + Data.get_ObjectProp(Sense.Hvo, Flid("Item"))));
        await SaveAndClose($"reload={reload} nested={nestedOnly}");
        output.WriteLine("reloaded " + TryText(() => "reads " + Data.get_ObjectProp(Sense.Hvo, Flid("Item"))));
        var other = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = other, LexemeForm = { ["en"] = "word2" }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss2" } }] });
        await Attempt("read entry", () => Api.GetEntry(_entryId));
        await Attempt("clear", () => { Do(() => Data.SetObjProp(Sense.Hvo, Flid("Item"), 0)); return Task.CompletedTask; });
        await Attempt("delete sense", () => Api.DeleteSense(_entryId, _senseId));
        await Attempt("save", () => { Api.Save(); return Task.CompletedTask; });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergingWithADanglingItem(bool combineSenses)
    {
        Guid list = default, a = Guid.NewGuid();
        Do(() =>
        {
            var l = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().CreateUnowned("Reliability", Cache.DefaultAnalWs);
            list = l.Guid;
            Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(a, l);
        });
        AddField("Item", CellarPropertyType.ReferenceAtomic, CmPossibilityTags.kClassId, list);
        Do(() => Data.SetObjProp(Sense.Hvo, Flid("Item"), Cache.ServiceLocator.GetObject(a).Hvo));
        await SaveAndClose("before");
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(a).Delete());
        await SaveAndClose("deleted");
        var other = Guid.NewGuid();
        var sense2 = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = other, LexemeForm = { ["en"] = "word2" }, Senses = [new Sense { Id = sense2, Gloss = { ["en"] = "gloss2" } }] });
        await Attempt("merge", () =>
        {
            Do(() =>
            {
                var repo = Cache.ServiceLocator.GetInstance<ILexSenseRepository>();
                if (combineSenses) repo.GetObject(sense2).MergeObject(repo.GetObject(_senseId), true);
                else Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(other).MergeObject(Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(_entryId), true);
            });
            return Task.CompletedTask;
        });
        await Attempt("save", () => { Api.Save(); return Task.CompletedTask; });
    }

    private static string TryText(Func<string> f)
    {
        try { return f(); } catch (Exception e) { return "THROWS " + e.GetType().Name; }
    }

    private async Task Attempt(string what, Func<Task> f)
    {
        try { await f(); output.WriteLine($"   {what}: ok"); } catch (Exception e) { output.WriteLine($"   {what}: THROWS {e.GetType().Name} {e.InnerException?.GetType().Name} at {e.StackTrace?.Split('\n')[0].Trim()}"); }
    }

    [Fact]
    public async Task HowLiblcmHoldsThem()
    {
        Guid list = default, a = Guid.NewGuid(), b = Guid.NewGuid(), gone = Guid.NewGuid();
        Do(() =>
        {
            var l = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().CreateUnowned("Reliability", Cache.DefaultAnalWs);
            list = l.Guid;
            Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(a, l);
            Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(b, l);
        });
        AddField("Date", CellarPropertyType.GenDate);
        AddField("Number", CellarPropertyType.Integer);
        AddField("Item", CellarPropertyType.ReferenceAtomic, CmPossibilityTags.kClassId, list);
        AddField("Items", CellarPropertyType.ReferenceCollection, CmPossibilityTags.kClassId, list);
        Do(() =>
        {
            Data.SetGenDate(Sense.Hvo, Flid("Date"), new GenDate(195002031));
            Data.SetObjProp(Sense.Hvo, Flid("Item"), Cache.ServiceLocator.GetObject(a).Hvo);
            Data.Replace(Sense.Hvo, Flid("Items"), 0, 0, [Cache.ServiceLocator.GetObject(a).Hvo, Cache.ServiceLocator.GetObject(b).Hvo], 2);
        });
        void Show(string what)
        {
            var field = typeof(LcmCache).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Single(f => f.FieldType == typeof(Dictionary<Tuple<ICmObject, int>, object>));
            _ = Sense;
            foreach (var ((obj, flid), value) in (Dictionary<Tuple<ICmObject, int>, object>)field.GetValue(Cache)!)
                output.WriteLine($"{what}: {obj.ClassName} {Cache.MetaDataCacheAccessor.GetFieldName(flid)} {value?.GetType().FullName} {(value is System.Collections.IEnumerable e and not string ? TryText(() => string.Join(",", e.Cast<object>().Select(x => x?.GetType().Name + " " + x))) : value)} {string.Join(",", value?.GetType().GetInterfaces().Select(x => x.Name) ?? [])}");
        }
        Show("set");
        Api.Save(); await Factory.CloseProjectAsync(_project);
        Show("loaded");
        Do(() => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(a).Delete());
        Show("deleted");
        Api.Save(); await Factory.CloseProjectAsync(_project);
        var file = XDocument.Load(_project.FilePath);
        var custom = file.Descendants("rt").Single(e => e.Attribute("guid")!.Value == _senseId.ToString()).Elements("Custom").ToArray();
        custom.Single(c => c.Attribute("name")!.Value == "Date").SetAttributeValue("val", "195013401");
        custom.Single(c => c.Attribute("name")!.Value == "Items").Add(new XElement("objsur", new XAttribute("guid", gone), new XAttribute("t", "r")));
        file.Save(_project.FilePath);
        Show("damaged");
    }

    [Fact]
    public void BuiltInLists()
    {
        foreach (var list in Cache.ServiceLocator.GetInstance<ICmPossibilityListRepository>().AllInstances())
            output.WriteLine($"{list.Owner?.ClassName,-14} {Cache.MetaDataCacheAccessor.GetClassName(list.ItemClsid),-22} items={list.ReallyReallyAllPossibilities.Count,5} depth={list.Depth} sorted={list.IsSorted} display={list.DisplayOption} {list.Name.BestAnalysisAlternative.Text}");
    }
}
