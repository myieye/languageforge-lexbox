p='/home/user/wt/cftargets/backend/FwLite/FwLiteProjectSync.Tests/CustomFieldSyncTests.cs'
s=open(p,encoding='utf-8',newline='').read()
a='''        await SecondSyncShouldDoNothing();
        (await Crdt.GetCustomFieldDefinitions().CountAsync()).Should().Be(1);
    }
'''
assert s.count(a)==1
s=s.replace(a,a+'''
    [Fact]
    public async Task AFieldRemadeWithItsNameSpelledInOtherCharactersAndAnotherList_GetsItsNewList()
    {
        AddListField("Caf\\u00e9", PartOfSpeechTags.kClassId, FwData.Cache.LangProject.PartsOfSpeechOA.Guid);
        await Import();
        var field = await Crdt.GetCustomFieldDefinitions().SingleAsync();
        DeleteField("Caf\\u00e9");
        var otherList = FwData.Cache.LangProject.SemanticDomainListOA.Guid;
        AddListField("Cafe\\u0301", CmSemanticDomainTags.kClassId, otherList);

        (await Sync()).Should().Be((1, 0));
        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().Be(field with { DestinationClass = "CmSemanticDomain", ListId = otherList });
        await SecondSyncShouldDoNothing();
    }

    /// <summary>An edit carries all properties, so one from a server that doesn't know some of them clears those</summary>
    [Theory, InlineData(true, true), InlineData(true, false), InlineData(false, true)]
    public async Task WhatAnOlderServerCleared_ComesBackOnce(bool destination, bool list)
    {
        AddListField("Item", PartOfSpeechTags.kClassId, FwData.Cache.LangProject.PartsOfSpeechOA.Guid);
        await Import();
        var field = await Crdt.GetCustomFieldDefinitions().SingleAsync();
        await Crdt.UpdateCustomFieldDefinition(field with { DestinationClass = destination ? null : field.DestinationClass, ListId = list ? null : field.ListId });
        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().NotBe(field);

        (await Sync()).Should().Be((1, 0));
        (await Crdt.GetCustomFieldDefinitions().SingleAsync()).Should().Be(field);
        await SecondSyncShouldDoNothing();
    }

    // TEMPORARY
    [Fact]
    public async Task Temp_TwoFieldsWithOneId()
    {
        foreach (var name in new[] { "Caf\\u00e9", "Cafe\\u0301" })
            Do(new FieldDescription(FwData.Cache) { Class = LexSenseTags.kClassId, Name = name, Userlabel = name, HelpString = "", Type = CellarPropertyType.MultiUnicode, WsSelector = WritingSystemServices.kwsAnal }.UpdateCustomField);
        var mdc = (SIL.LCModel.Core.KernelInterfaces.IFwMetaDataCacheManaged)FwData.Cache.MetaDataCacheAccessor;
        var sense = FwData.Cache.ServiceLocator.GetObject(_entry.Senses[0].Id);
        var en = FwData.Cache.WritingSystemFactory.GetWsFromStr("en");
        var flids = mdc.GetFields(LexSenseTags.kClassId, false, (int)CellarPropertyTypeFilter.All).Where(mdc.IsCustom).ToArray();
        var log = new List<string>();
        string Now() => string.Join(" / ", flids.Select(f => FwData.Cache.DomainDataByFlid.get_MultiStringProp(sense.Hvo, f).get_String(en).Text ?? "-"));
        Do(() => { foreach (var (f, i) in flids.Select((f, i) => (f, i))) FwData.Cache.DomainDataByFlid.get_MultiStringProp(sense.Hvo, f).set_String(en, TsStringUtils.MakeString("text " + i, en)); });
        async Task Step(string what, Func<Task> run) { try { await run(); log.Add($"{what}: ok, FieldWorks {Now()}, Lite {string.Join(",", await Texts(Crdt))}"); } catch (Exception e) { log.Add($"{what}: {e.GetType().Name} {e.Message}, FieldWorks {Now()}"); } }
        await Step("import", Import);
        await Step("sync", async () => log.Add((await Sync()).ToString()));
        await Step("edit in Lite", () => Crdt.SetCustomFieldTexts<Sense>(_entry.Id, _entry.Senses[0].Id, [new(CustomFieldDefinition.MakeId("LexSense", "MultiUnicode", "Caf\\u00e9"), "en", new RichString("new", "en"))]));
        await Step("sync", async () => log.Add((await Sync()).ToString()));
        await Step("sync", async () => log.Add((await Sync()).ToString()));
        Assert.Fail(string.Join("\\n", log));
    }
''')
open(p,'w',encoding='utf-8',newline='').write(s)
p='/home/user/wt/cftargets/backend/FwLite/LcmCrdt.Tests/Changes/CustomFieldChangeTests.cs'
s=open(p,encoding='utf-8',newline='').read()
a='''UpdateCustomFieldDefinition(field with { Label = "label " + i }),'''
assert s.count(a)==1
s=s.replace(a,'''UpdateCustomFieldDefinition(field with { Label = "label " + i, DestinationClass = i % 3 == 0 ? null : "Class" + i, ListId = i % 3 == 0 ? null : Guid.NewGuid() }),''')
open(p,'w',encoding='utf-8',newline='').write(s)
