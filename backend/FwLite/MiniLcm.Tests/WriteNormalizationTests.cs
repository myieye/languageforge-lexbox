using System.Text.Json;
using MiniLcm.Normalization;
using MiniLcm.SyncHelpers;
using Moq;
using SystemTextJsonPatch.Operations;
using MiniLcm.Tests.Helpers;
using static MiniLcm.Tests.Helpers.NormalizationAssert;

namespace MiniLcm.Tests;

public class WriteNormalizationTests
{
    private readonly IMiniLcmApi _mockApi;
    private readonly IMiniLcmApi _normalizingApi;

    public WriteNormalizationTests()
    {
        _mockApi = Mock.Of<IMiniLcmApi>();
        var factory = new MiniLcmApiWriteNormalizationWrapperFactory();
        _normalizingApi = factory.Create(_mockApi);
    }

    #region WritingSystem Tests

    // WritingSystem.{Name, Abbreviation, Font, Exemplars} are plain strings; in liblcm they are
    // LDML-managed by WritingSystemManager rather than stored as TsString, so the wrapper passes
    // them through unchanged (no NFD normalization).

    [Fact]
    public async Task CreateWritingSystem_DoesNotNormalize()
    {
        var ws = NfcTestData.CreateNfcWritingSystem();

        WritingSystem? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateWritingSystem(It.IsAny<WritingSystem>(), It.IsAny<BetweenPosition<WritingSystemId?>?>()))
            .Callback<WritingSystem, BetweenPosition<WritingSystemId?>?>((w, _) => captured = w)
            .ReturnsAsync(ws);

        await _normalizingApi.CreateWritingSystem(ws);

        captured.Should().NotBeNull();
        captured.Name.Should().Be(NfcTestData.Nfc);
        captured.Abbreviation.Should().Be(NfcTestData.Nfc);
        captured.Font.Should().Be(NfcTestData.Nfc);
        captured.Exemplars.Should().Equal(NfcTestData.Nfc, NfcTestData.Nfc);
    }

    [Fact]
    public async Task UpdateWritingSystem_BeforeAfter_DoesNotNormalize()
    {
        var before = NfcTestData.CreateNfcWritingSystem();
        var after = NfcTestData.CreateNfcWritingSystem();

        WritingSystem? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateWritingSystem(It.IsAny<WritingSystem>(), It.IsAny<WritingSystem>(), It.IsAny<IMiniLcmApi>()))
            .Callback<WritingSystem, WritingSystem, IMiniLcmApi?>((_, a, _) => captured = a)
            .ReturnsAsync(after);

        await _normalizingApi.UpdateWritingSystem(before, after);

        captured.Should().NotBeNull();
        captured.Name.Should().Be(NfcTestData.Nfc);
        captured.Abbreviation.Should().Be(NfcTestData.Nfc);
        captured.Font.Should().Be(NfcTestData.Nfc);
        captured.Exemplars.Should().Equal(NfcTestData.Nfc, NfcTestData.Nfc);
    }

    #endregion

    #region PartOfSpeech Tests

    [Fact]
    public async Task CreatePartOfSpeech_NormalizesToNfd()
    {
        var pos = NfcTestData.CreateNfcPartOfSpeech();

        PartOfSpeech? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreatePartOfSpeech(It.IsAny<PartOfSpeech>()))
            .Callback<PartOfSpeech>(p => captured = p)
            .ReturnsAsync(pos);

        await _normalizingApi.CreatePartOfSpeech(pos);

        AssertNormalizedToNfd(captured, pos);
    }

    [Fact]
    public async Task UpdatePartOfSpeech_BeforeAfter_NormalizesBothToNfd()
    {
        var before = NfcTestData.CreateNfcPartOfSpeech();
        var after = NfcTestData.CreateNfcPartOfSpeech();

        PartOfSpeech? capturedBefore = null;
        PartOfSpeech? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdatePartOfSpeech(It.IsAny<PartOfSpeech>(), It.IsAny<PartOfSpeech>(), It.IsAny<IMiniLcmApi>()))
            .Callback<PartOfSpeech, PartOfSpeech, IMiniLcmApi?>((b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdatePartOfSpeech(before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    #endregion

    #region Publication Tests

    [Fact]
    public async Task CreatePublication_NormalizesToNfd()
    {
        var pub = NfcTestData.CreateNfcPublication();

        Publication? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreatePublication(It.IsAny<Publication>()))
            .Callback<Publication>(p => captured = p)
            .ReturnsAsync(pub);

        await _normalizingApi.CreatePublication(pub);

        AssertNormalizedToNfd(captured, pub);
    }

    [Fact]
    public async Task UpdatePublication_BeforeAfter_NormalizesBothToNfd()
    {
        var before = NfcTestData.CreateNfcPublication();
        var after = NfcTestData.CreateNfcPublication();

        Publication? capturedBefore = null;
        Publication? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdatePublication(It.IsAny<Publication>(), It.IsAny<Publication>(), It.IsAny<IMiniLcmApi>()))
            .Callback<Publication, Publication, IMiniLcmApi?>((b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdatePublication(before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    #endregion

    #region SemanticDomain Tests

    [Fact]
    public async Task CreateSemanticDomain_NormalizesToNfd()
    {
        var sd = NfcTestData.CreateNfcSemanticDomain();

        SemanticDomain? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateSemanticDomain(It.IsAny<SemanticDomain>()))
            .Callback<SemanticDomain>(s => captured = s)
            .ReturnsAsync(sd);

        await _normalizingApi.CreateSemanticDomain(sd);

        AssertNormalizedToNfd(captured, sd);
    }

    [Fact]
    public async Task UpdateSemanticDomain_BeforeAfter_NormalizesBothToNfd()
    {
        var before = NfcTestData.CreateNfcSemanticDomain();
        var after = NfcTestData.CreateNfcSemanticDomain();

        SemanticDomain? capturedBefore = null;
        SemanticDomain? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateSemanticDomain(It.IsAny<SemanticDomain>(), It.IsAny<SemanticDomain>(), It.IsAny<IMiniLcmApi>()))
            .Callback<SemanticDomain, SemanticDomain, IMiniLcmApi?>((b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdateSemanticDomain(before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    [Fact]
    public async Task AddSemanticDomainToSense_NormalizesToNfd()
    {
        var sd = NfcTestData.CreateNfcSemanticDomain();

        SemanticDomain? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.AddSemanticDomainToSense(It.IsAny<Guid>(), It.IsAny<SemanticDomain>()))
            .Callback<Guid, SemanticDomain>((_, s) => captured = s)
            .Returns(Task.CompletedTask);

        await _normalizingApi.AddSemanticDomainToSense(Guid.NewGuid(), sd);

        AssertNormalizedToNfd(captured, sd);
    }

    [Fact]
    public async Task BulkImportSemanticDomains_NormalizesToNfd()
    {
        var domains = new[] { NfcTestData.CreateNfcSemanticDomain(), NfcTestData.CreateNfcSemanticDomain() };

        var captured = new List<SemanticDomain>();
        Mock.Get(_mockApi)
            .Setup(api => api.BulkImportSemanticDomains(It.IsAny<IAsyncEnumerable<SemanticDomain>>()))
            .Returns(async (IAsyncEnumerable<SemanticDomain> stream) =>
            {
                await foreach (var sd in stream) captured.Add(sd);
            });

        await _normalizingApi.BulkImportSemanticDomains(domains.ToAsyncEnumerable());

        captured.Should().HaveCount(domains.Length);
        AssertAllDecomposed(captured);
        captured.Should().BeEquivalentTo(domains, opts => opts.NormalizedStrings().WithStrictOrdering());
    }

    #endregion

    #region ComplexFormType Tests

    [Fact]
    public async Task CreateComplexFormType_NormalizesToNfd()
    {
        var cft = NfcTestData.CreateNfcComplexFormType();

        ComplexFormType? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateComplexFormType(It.IsAny<ComplexFormType>()))
            .Callback<ComplexFormType>(c => captured = c)
            .ReturnsAsync(cft);

        await _normalizingApi.CreateComplexFormType(cft);

        AssertNormalizedToNfd(captured, cft);
    }

    [Fact]
    public async Task UpdateComplexFormType_BeforeAfter_NormalizesBothToNfd()
    {
        var before = NfcTestData.CreateNfcComplexFormType();
        var after = NfcTestData.CreateNfcComplexFormType();

        ComplexFormType? capturedBefore = null;
        ComplexFormType? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateComplexFormType(It.IsAny<ComplexFormType>(), It.IsAny<ComplexFormType>(), It.IsAny<IMiniLcmApi>()))
            .Callback<ComplexFormType, ComplexFormType, IMiniLcmApi?>((b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdateComplexFormType(before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    #endregion

    #region MorphType Tests

    [Fact]
    public async Task UpdateMorphType_BeforeAfter_NormalizesBothToNfd()
    {
        var before = NfcTestData.CreateNfcMorphType();
        var after = NfcTestData.CreateNfcMorphType();

        MorphType? capturedBefore = null;
        MorphType? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateMorphType(It.IsAny<MorphType>(), It.IsAny<MorphType>(), It.IsAny<IMiniLcmApi>()))
            .Callback<MorphType, MorphType, IMiniLcmApi?>((b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdateMorphType(before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    [Fact]
    public async Task UpdateMorphType_JsonPatch_NormalizesToNfd()
    {
        var update = new UpdateObjectInput<MorphType>()
            .Set(m => m.Name, NfcTestData.CreateNfcMultiString())
            .Set(m => m.Prefix, NfcTestData.Nfc)
            .Set(m => m.Postfix, NfcTestData.Nfc);

        UpdateObjectInput<MorphType>? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateMorphType(It.IsAny<Guid>(), It.IsAny<UpdateObjectInput<MorphType>>()))
            .Callback<Guid, UpdateObjectInput<MorphType>>((_, patch) => captured = patch)
            .ReturnsAsync(NfcTestData.CreateNfcMorphType());

        await _normalizingApi.UpdateMorphType(Guid.NewGuid(), update);

        captured.Should().NotBeNull();
        var byPath = captured.Patch.Operations.ToDictionary(o => o.Path!, o => o.Value);
        AssertAllDecomposed(byPath["/Name"].Should().BeOfType<MultiString>().Subject);
        byPath["/Prefix"].Should().Be(NfcTestData.Nfd);
        byPath["/Postfix"].Should().Be(NfcTestData.Nfd);
    }

    #endregion

    #region Entry Tests

    [Fact]
    public async Task CreateEntry_NormalizesToNfd()
    {
        var entry = NfcTestData.CreateNfcEntry();

        Entry? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateEntry(It.IsAny<Entry>(), It.IsAny<CreateEntryOptions?>()))
            .Callback<Entry, CreateEntryOptions?>((e, _) => captured = e)
            .ReturnsAsync(entry);

        await _normalizingApi.CreateEntry(entry);

        AssertNormalizedToNfd(captured, entry);
    }

    [Fact]
    public async Task UpdateEntry_BeforeAfter_NormalizesAllToNfd()
    {
        var before = NfcTestData.CreateNfcEntry();
        var after = NfcTestData.CreateNfcEntry();
        var seen = NfcTestData.CreateNfcEntry();

        Entry? capturedBefore = null;
        Entry? capturedAfter = null;
        Entry? capturedSeen = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateEntry(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IMiniLcmApi>(), It.IsNotNull<Entry>()))
            .Callback<Entry, Entry, IMiniLcmApi?, Entry?>((b, a, _, s) => { capturedBefore = b; capturedAfter = a; capturedSeen = s; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdateEntry(before, after, api: null, onlyIfStill: seen);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
        AssertNormalizedToNfd(capturedSeen, seen);
    }

    [Fact]
    public async Task DeleteEntry_NormalizesWhatWasSeen()
    {
        var seen = NfcTestData.CreateNfcEntry();

        await _normalizingApi.DeleteEntry(seen.Id, seen);

        var call = Mock.Get(_mockApi).Invocations.Should().ContainSingle(i => i.Method.Name == nameof(IMiniLcmApi.DeleteEntry)).Subject;
        AssertNormalizedToNfd((Entry)call.Arguments[1]!, seen);
    }

    [Fact]
    public async Task MergeEntries_NormalizesAllToNfd()
    {
        Entry[] entries = [NfcTestData.CreateNfcEntryWithSenses(), NfcTestData.CreateNfcEntryWithSenses(), NfcTestData.CreateNfcEntryWithSenses()];
        var combined = new Dictionary<Guid, Guid> { [Guid.NewGuid()] = Guid.NewGuid() };

        await _normalizingApi.MergeEntries(entries[0], entries[1], entries[2], combined);

        var call = Mock.Get(_mockApi).Invocations.Should().ContainSingle(i => i.Method.Name == nameof(IMiniLcmApi.MergeEntries)).Subject;
        for (var i = 0; i < entries.Length; i++) AssertNormalizedToNfd((Entry)call.Arguments[i]!, entries[i]);
        call.Arguments[3].Should().Be(combined);
    }

    [Fact]
    public async Task CreateEntry_WithNestedSenses_NormalizesToNfd()
    {
        var entry = NfcTestData.CreateNfcEntryWithSenses();

        Entry? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateEntry(It.IsAny<Entry>(), It.IsAny<CreateEntryOptions?>()))
            .Callback<Entry, CreateEntryOptions?>((e, _) => captured = e)
            .ReturnsAsync(entry);

        await _normalizingApi.CreateEntry(entry);

        AssertNormalizedToNfd(captured, entry);
    }

    [Fact]
    public async Task CreateEntry_WithComplexFormComponents_NormalizesToNfd()
    {
        var entry = NfcTestData.CreateNfcEntryWithComponents();

        Entry? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateEntry(It.IsAny<Entry>(), It.IsAny<CreateEntryOptions?>()))
            .Callback<Entry, CreateEntryOptions?>((e, _) => captured = e)
            .ReturnsAsync(entry);

        await _normalizingApi.CreateEntry(entry);

        AssertNormalizedToNfd(captured, entry);
    }

    [Fact]
    public async Task BulkCreateEntries_NormalizesToNfd()
    {
        var entries = new[] { NfcTestData.CreateNfcEntry(), NfcTestData.CreateNfcEntryWithSenses() };

        var captured = new List<Entry>();
        Mock.Get(_mockApi)
            .Setup(api => api.BulkCreateEntries(It.IsAny<IAsyncEnumerable<Entry>>()))
            .Returns(async (IAsyncEnumerable<Entry> stream) =>
            {
                await foreach (var e in stream) captured.Add(e);
            });

        await _normalizingApi.BulkCreateEntries(entries.ToAsyncEnumerable());

        captured.Should().HaveCount(entries.Length);
        AssertAllDecomposed(captured);
        captured.Should().BeEquivalentTo(entries, opts => opts.NormalizedStrings().WithStrictOrdering());
    }

    #endregion

    #region JsonPatch Tests

    private static readonly RichSpan _text = new() { Text = "ab", Ws = "en" };
    private static readonly RichSpan _noText = new() { Text = "", Ws = "en", Bold = RichTextToggle.On };

    /// <summary>FieldWorks doesn't keep them, so the next sync would see a difference</summary>
    [Fact]
    public void PiecesWithoutText_AreLeftOutOfAText()
    {
        StringNormalizer.Normalize(new RichString([_text, _noText])).Spans.Should().Equal(_text);
        StringNormalizer.Normalize(new RichString([_noText, _text])).Spans.Should().Equal(_text);
        StringNormalizer.Normalize(new RichString([_text, _noText, _text])).Spans.Should().Equal(_text with { Text = "abab" });
        // The validators refuse it, so it has to stay recognizable
        StringNormalizer.Normalize(new RichString([_noText])).IsEmpty.Should().BeTrue();
    }

    /// <summary>FieldWorks loses them when the project is opened again. Nobody typed the one in the gloss now, so it stays as it is</summary>
    [Fact]
    public async Task TextsOfOnlySpace_AreNone()
    {
        var sense = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = " " } };
        var before = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "a", ["fr"] = "b" }, Senses = [sense] };
        var after = before.Copy();
        (after.LexemeForm["en"], after.LexemeForm["fr"], after.CitationForm["en"]) = (" \n", " b ", "\u00a0");
        Entry[] written = [];
        Mock.Get(_mockApi).Setup(api => api.UpdateEntry(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IMiniLcmApi?>(), It.IsAny<Entry?>()))
            .Callback<Entry, Entry, IMiniLcmApi?, Entry?>((b, a, _, _) => written = [b, a]);

        await _normalizingApi.UpdateEntry(before, after, null, null);

        written[1].LexemeForm.Values.Should().Equal(new Dictionary<WritingSystemId, string> { ["fr"] = " b " });
        written[1].CitationForm["en"].Should().Be("\u00a0");
        written.SelectMany(e => e.Senses).Should().OnlyContain(s => s.Gloss.Values.Count == 0, "only what differs is written");
    }

    [Fact]
    public async Task CaptionsWithoutText_AreNone()
    {
        Picture? written = null;
        Mock.Get(_mockApi).Setup(api => api.CreatePicture(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Picture>(), It.IsAny<BetweenPosition?>()))
            .Callback<Guid, Guid, Picture, BetweenPosition?>((_, _, picture, _) => written = picture);

        await _normalizingApi.CreatePicture(Guid.NewGuid(), Guid.NewGuid(), new() { Id = Guid.NewGuid(), Caption = { ["en"] = new([_noText]), ["fr"] = new([_text]) } });

        written!.Caption.Keys.Should().Equal("fr");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReferenceWithoutText_IsNone(bool withSpan)
    {
        var noText = new RichString(withSpan ? [_noText] : []);
        List<RichString?> written = [];
        var mock = Mock.Get(_mockApi);
        mock.Setup(api => api.CreateExampleSentence(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ExampleSentence>(), It.IsAny<BetweenPosition?>()))
            .Callback<Guid, Guid, ExampleSentence, BetweenPosition?>((_, _, example, _) => written.Add(example.Reference));
        mock.Setup(api => api.UpdateExampleSentence(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateObjectInput<ExampleSentence>>()))
            .Callback<Guid, Guid, Guid, UpdateObjectInput<ExampleSentence>>((_, _, _, update) => written.Add((RichString?)update.Patch.Operations.Single().Value));

        await _normalizingApi.CreateExampleSentence(Guid.NewGuid(), Guid.NewGuid(), new() { Id = Guid.NewGuid(), Reference = noText });
        await _normalizingApi.UpdateExampleSentence(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, noText));

        written.Should().HaveCount(2).And.OnlyContain(reference => reference == null);
    }

    [Fact]
    public async Task UpdateEntry_JsonPatch_NormalizesValuesToNfd()
    {
        var update = new UpdateObjectInput<Entry>()
            .Set(e => e.LexemeForm["en"], NfcTestData.Nfc)
            .Set(e => e.CitationForm, NfcTestData.CreateNfcMultiString())
            .Set(e => e.Note["en"], NfcTestData.CreateNfcRichString())
            .Set(e => e.LiteralMeaning, NfcTestData.CreateNfcRichMultiString());

        UpdateObjectInput<Entry>? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateEntry(It.IsAny<Guid>(), It.IsAny<UpdateObjectInput<Entry>>()))
            .Callback<Guid, UpdateObjectInput<Entry>>((_, patch) => captured = patch)
            .ReturnsAsync(NfcTestData.CreateNfcEntry());

        await _normalizingApi.UpdateEntry(Guid.NewGuid(), update);

        captured.Should().NotBeNull();
        captured.Should().NotBeSameAs(update); // rebuilt because Entry path normalizes
        AssertAllPatchValuesDecomposed(captured);
    }

    [Fact]
    public async Task UpdateEntry_JsonPatch_NormalizesJsonElementString()
    {
        using var document = JsonDocument.Parse($"\"{NfcTestData.Nfc}\"");
        var update = new UpdateObjectInput<Entry>();
        update.Patch.Operations.Add(new Operation<Entry>("replace", "/LexemeForm/en", null, document.RootElement));

        UpdateObjectInput<Entry>? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateEntry(It.IsAny<Guid>(), It.IsAny<UpdateObjectInput<Entry>>()))
            .Callback<Guid, UpdateObjectInput<Entry>>((_, patch) => captured = patch)
            .ReturnsAsync(NfcTestData.CreateNfcEntry());

        await _normalizingApi.UpdateEntry(Guid.NewGuid(), update);

        captured.Should().NotBeNull();
        captured.Patch.Operations.Single().Value
            .Should().BeOfType<string>()
            .Which.Should().Be(NfcTestData.Nfd);
    }

    [Fact]
    public async Task UpdateWritingSystem_JsonPatch_DoesNotNormalize()
    {
        var update = new UpdateObjectInput<WritingSystem>()
            .Set(ws => ws.Name, NfcTestData.Nfc)
            .Set(ws => ws.Exemplars, [NfcTestData.Nfc, NfcTestData.Nfc]);

        UpdateObjectInput<WritingSystem>? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateWritingSystem(It.IsAny<WritingSystemId>(), It.IsAny<WritingSystemType>(),
                It.IsAny<UpdateObjectInput<WritingSystem>>()))
            .Callback<WritingSystemId, WritingSystemType, UpdateObjectInput<WritingSystem>>((_, _, patch) =>
                captured = patch)
            .ReturnsAsync(NfcTestData.CreateNfcWritingSystem());

        await _normalizingApi.UpdateWritingSystem("en", WritingSystemType.Analysis, update);

        captured.Should().BeSameAs(update); // pass-through, not rebuilt
        var byPath = captured.Patch.Operations.ToDictionary(o => o.Path!, o => o.Value);
        byPath.Should().HaveCount(2);
        byPath["/Name"].Should().Be(NfcTestData.Nfc);
        byPath["/Exemplars"].Should().BeOfType<string[]>()
            .Which.Should().Equal(NfcTestData.Nfc, NfcTestData.Nfc);
    }

    /// <summary>
    /// Asserts every non-null operation value in the patch is decomposed. Delegates to
    /// <see cref="AssertAllDecomposed"/>, which already understands string,
    /// string[], MultiString, RichString, and RichMultiString — so failures report a property path.
    /// </summary>
    private static void AssertAllPatchValuesDecomposed<T>(UpdateObjectInput<T> update) where T : class
    {
        update.Patch.Operations.Should().NotBeEmpty();
        foreach (var op in update.Patch.Operations)
        {
            if (op.Value is not null) AssertAllDecomposed(op.Value);
        }
    }

    #endregion

    #region ComplexFormComponent Tests

    [Fact]
    public async Task CreateComplexFormComponent_NormalizesToNfd()
    {
        var cfc = NfcTestData.CreateNfcComplexFormComponent();

        ComplexFormComponent? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateComplexFormComponent(
                It.IsAny<ComplexFormComponent>(), It.IsAny<BetweenPosition<ComplexFormComponent>?>()))
            .Callback<ComplexFormComponent, BetweenPosition<ComplexFormComponent>?>((c, _) => captured = c)
            .ReturnsAsync(cfc);

        await _normalizingApi.CreateComplexFormComponent(cfc);

        AssertNormalizedToNfd(captured, cfc);
    }

    #endregion

    #region Variant Tests

    [Theory]
    [InlineData(nameof(IMiniLcmWriteApi.CreateVariant))]
    [InlineData(nameof(IMiniLcmWriteApi.SubmitCreateVariant))]
    public async Task CreateVariant_NormalizesToNfd(string method)
    {
        var variant = NfcTestData.CreateNfcVariant();

        await (Task)typeof(IMiniLcmWriteApi).GetMethod(method)!.Invoke(_normalizingApi, [variant])!;

        var call = Mock.Get(_mockApi).Invocations.Should().ContainSingle().Subject;
        call.Method.Name.Should().Be(method);
        AssertNormalizedToNfd((Variant)call.Arguments[0]!, variant);
    }

    [Fact]
    public async Task UpdateVariant_BeforeAfter_NormalizesBothToNfd()
    {
        var before = NfcTestData.CreateNfcVariant();
        var after = NfcTestData.CreateNfcVariant();

        await _normalizingApi.UpdateVariant(before, after);

        var call = Mock.Get(_mockApi).Invocations.Should().ContainSingle().Subject;
        AssertNormalizedToNfd((Variant)call.Arguments[0]!, before);
        AssertNormalizedToNfd((Variant)call.Arguments[1]!, after);
    }

    [Fact]
    public async Task SubmitUpdateVariant_NormalizesTheCommentToNfd()
    {
        var update = new UpdateObjectInput<Variant>();
        update.Patch.Add(v => v.Comment["en"], new RichString(NfcTestData.Nfc));

        await _normalizingApi.SubmitUpdateVariant(NfcTestData.CreateNfcVariant(), update);

        var call = Mock.Get(_mockApi).Invocations.Should().ContainSingle().Subject;
        var patch = (UpdateObjectInput<Variant>)call.Arguments[1]!;
        AssertAllDecomposed(patch.Patch.Operations.Single().Value.Should().BeOfType<RichString>().Subject);
    }

    [Fact]
    public async Task CreateVariantType_NormalizesToNfd()
    {
        var variantType = NfcTestData.CreateNfcVariantType();

        await _normalizingApi.CreateVariantType(variantType);

        var call = Mock.Get(_mockApi).Invocations.Should().ContainSingle().Subject;
        AssertNormalizedToNfd((VariantType)call.Arguments[0]!, variantType);
    }

    #endregion

    #region Sense Tests

    [Fact]
    public async Task CreateSense_NormalizesToNfd()
    {
        var sense = NfcTestData.CreateNfcSense();

        Sense? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateSense(It.IsAny<Guid>(), It.IsAny<Sense>(), It.IsAny<BetweenPosition?>()))
            .Callback<Guid, Sense, BetweenPosition?>((_, s, _) => captured = s)
            .ReturnsAsync(sense);

        await _normalizingApi.CreateSense(Guid.NewGuid(), sense);

        AssertNormalizedToNfd(captured, sense);
    }

    [Fact]
    public async Task UpdateSense_BeforeAfter_NormalizesBothToNfd()
    {
        var entryId = Guid.NewGuid();
        var before = NfcTestData.CreateNfcSense();
        var after = NfcTestData.CreateNfcSense();

        Sense? capturedBefore = null;
        Sense? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateSense(It.IsAny<Guid>(), It.IsAny<Sense>(), It.IsAny<Sense>(), It.IsAny<IMiniLcmApi>()))
            .Callback<Guid, Sense, Sense, IMiniLcmApi?>((_, b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdateSense(entryId, before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    [Fact]
    public async Task CreateSense_WithNestedExampleSentences_NormalizesToNfd()
    {
        var sense = NfcTestData.CreateNfcSenseWithExamples();

        Sense? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateSense(It.IsAny<Guid>(), It.IsAny<Sense>(), It.IsAny<BetweenPosition?>()))
            .Callback<Guid, Sense, BetweenPosition?>((_, s, _) => captured = s)
            .ReturnsAsync(sense);

        await _normalizingApi.CreateSense(Guid.NewGuid(), sense);

        AssertNormalizedToNfd(captured, sense);
    }

    #endregion

    #region ExampleSentence Tests

    [Fact]
    public async Task CreateExampleSentence_NormalizesToNfd()
    {
        var example = NfcTestData.CreateNfcExampleSentence();

        ExampleSentence? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateExampleSentence(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ExampleSentence>(), It.IsAny<BetweenPosition?>()))
            .Callback<Guid, Guid, ExampleSentence, BetweenPosition?>((_, _, e, _) => captured = e)
            .ReturnsAsync(example);

        await _normalizingApi.CreateExampleSentence(Guid.NewGuid(), Guid.NewGuid(), example);

        AssertNormalizedToNfd(captured, example);
    }

    [Fact]
    public async Task UpdateExampleSentence_BeforeAfter_NormalizesBothToNfd()
    {
        var entryId = Guid.NewGuid();
        var senseId = Guid.NewGuid();
        var before = NfcTestData.CreateNfcExampleSentence();
        var after = NfcTestData.CreateNfcExampleSentence();

        ExampleSentence? capturedBefore = null;
        ExampleSentence? capturedAfter = null;
        Mock.Get(_mockApi)
            .Setup(api => api.UpdateExampleSentence(
                It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<ExampleSentence>(), It.IsAny<ExampleSentence>(),
                It.IsAny<IMiniLcmApi>()))
            .Callback<Guid, Guid, ExampleSentence, ExampleSentence, IMiniLcmApi?>((_, _, b, a, _) => { capturedBefore = b; capturedAfter = a; })
            .ReturnsAsync(after);

        await _normalizingApi.UpdateExampleSentence(entryId, senseId, before, after);

        AssertNormalizedToNfd(capturedBefore, before);
        AssertNormalizedToNfd(capturedAfter, after);
    }

    [Fact]
    public async Task CreateExampleSentence_WithTranslations_NormalizesToNfd()
    {
        var example = NfcTestData.CreateNfcExampleSentenceWithTranslations();

        ExampleSentence? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.CreateExampleSentence(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ExampleSentence>(), It.IsAny<BetweenPosition?>()))
            .Callback<Guid, Guid, ExampleSentence, BetweenPosition?>((_, _, e, _) => captured = e)
            .ReturnsAsync(example);

        await _normalizingApi.CreateExampleSentence(Guid.NewGuid(), Guid.NewGuid(), example);

        AssertNormalizedToNfd(captured, example);
    }

    #endregion

    #region Translation Tests

    [Fact]
    public async Task AddTranslation_NormalizesToNfd()
    {
        var translation = NfcTestData.CreateNfcTranslation();

        Translation? captured = null;
        Mock.Get(_mockApi)
            .Setup(api => api.AddTranslation(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Translation>()))
            .Callback<Guid, Guid, Guid, Translation>((_, _, _, t) => captured = t)
            .Returns(Task.CompletedTask);

        await _normalizingApi.AddTranslation(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), translation);

        AssertNormalizedToNfd(captured, translation);
    }

    #endregion
}


public class NormalizationAssertTests
{
    [Fact]
    public void AllNfcFactories_ProduceDecomposableData()
    {
        // WritingSystem is intentionally omitted: its string fields are not normalized
        // (see NormalizationAssert.SkippedProperties), so AssertAllDecomposable would assert nothing.
        AssertAllDecomposable(NfcTestData.CreateNfcPartOfSpeech());
        AssertAllDecomposable(NfcTestData.CreateNfcPublication());
        AssertAllDecomposable(NfcTestData.CreateNfcSemanticDomain());
        AssertAllDecomposable(NfcTestData.CreateNfcComplexFormType());
        AssertAllDecomposable(NfcTestData.CreateNfcVariantType());
        AssertAllDecomposable(NfcTestData.CreateNfcVariant());
        AssertAllDecomposable(NfcTestData.CreateNfcMorphType());
        AssertAllDecomposable(NfcTestData.CreateNfcTranslation());
        AssertAllDecomposable(NfcTestData.CreateNfcExampleSentence());
        AssertAllDecomposable(NfcTestData.CreateNfcExampleSentenceWithTranslations());
        AssertAllDecomposable(NfcTestData.CreateNfcSense());
        AssertAllDecomposable(NfcTestData.CreateNfcSenseWithExamples());
        AssertAllDecomposable(NfcTestData.CreateNfcComplexFormComponent());
        AssertAllDecomposable(NfcTestData.CreateNfcEntry());
        AssertAllDecomposable(NfcTestData.CreateNfcEntryWithSenses());
        AssertAllDecomposable(NfcTestData.CreateNfcEntryWithComponents());
    }

    [Fact]
    public void AssertAllDecomposed_WithDecomposedData_DoesNotThrow()
    {
        var entry = new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = new MultiString { Values = { { "en", NfcTestData.Nfd } } },
            CitationForm = new MultiString { Values = { { "en", NfcTestData.Nfd } } },
            LiteralMeaning = new RichMultiString { { "en", new RichString(NfcTestData.Nfd) } },
            Note = new RichMultiString { { "en", new RichString(NfcTestData.Nfd) } }
        };

        AssertAllDecomposed(entry);
    }

    [Fact]
    public void AssertAllDecomposed_WithComposedData_Throws()
    {
        var act = () => AssertAllDecomposed(NfcTestData.CreateNfcEntry());

        act.Should().Throw<Xunit.Sdk.XunitException>().WithMessage("*NFD*");
    }

    [Fact]
    public void AssertAllDecomposable_WithEmptyMultiString_Throws()
    {
        var entry = new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = [], // Empty MultiString — the only expected issue
            CitationForm = NfcTestData.CreateNfcMultiString(),
            LiteralMeaning = NfcTestData.CreateNfcRichMultiString(),
            Note = NfcTestData.CreateNfcRichMultiString()
        };

        var act = () => AssertAllDecomposable(entry);

        // Scope to LexemeForm so this exercises the empty-MultiString check specifically;
        // an empty RichMultiString would also report "no values".
        act.Should().Throw<Xunit.Sdk.XunitException>().WithMessage("*LexemeForm*no values*");
    }

    [Fact]
    public void AssertAllDecomposable_WithNestedNfdData_Throws()
    {
        var entry = new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = NfcTestData.CreateNfcMultiString(),
            CitationForm = NfcTestData.CreateNfcMultiString(),
            LiteralMeaning = NfcTestData.CreateNfcRichMultiString(),
            Note = NfcTestData.CreateNfcRichMultiString(),
            Senses =
            [
                new Sense
                {
                    Id = Guid.NewGuid(),
                    Gloss = new MultiString { Values = { { "en", NfcTestData.Nfd } } }, // NFD nested in sense
                    Definition = NfcTestData.CreateNfcRichMultiString()
                }
            ]
        };

        var act = () => AssertAllDecomposable(entry);

        act.Should().Throw<Xunit.Sdk.XunitException>().WithMessage("*Senses*Gloss*");
    }

    [Fact]
    public void AssertAllDecomposable_WithAsciiData_Throws()
    {
        var entry = new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = new MultiString { Values = { { "en", "naive" } } }, // ASCII -> trivially NFC
            CitationForm = NfcTestData.CreateNfcMultiString(),
            LiteralMeaning = NfcTestData.CreateNfcRichMultiString(),
            Note = NfcTestData.CreateNfcRichMultiString()
        };

        var act = () => AssertAllDecomposable(entry);

        act.Should().Throw<Xunit.Sdk.XunitException>().WithMessage("*trivially*");
    }

}
