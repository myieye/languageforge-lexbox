using LcmCrdt.Merging;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// A and B are merged into C, one after the other, and then one of the merges is undone. C keeps what it has from the other one,
/// also when both have the same. The texts are those of A, B and C, and what C has to have afterwards.
/// </summary>
public class UndoOfOneOfTwoMergesTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private CrdtMiniLcmApi Api => fixture.Api;

    public static IEnumerable<object[]> Cases()
    {
        foreach (var own in new[] { "", "own" })
        foreach (var a in new[] { "", "same", "a" })
        foreach (var b in new[] { "", "same", "b" })
        foreach (var undone in new[] { "A", "B" })
        foreach (var isChain in undone == "A" ? new[] { false } : [false, true])
            yield return [own, a, b, undone, isChain];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task WhatTheOtherOneHas_Stays(string own, string a, string b, string undone, bool isChain)
    {
        var noun = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        var (first, second, into) = (await Create(a), await Create(b), await Create(own));
        // In a chain B was merged into D before, which has nothing itself
        var through = isChain ? await Create("") : second;
        if (isChain) await Merge(second, through);
        await Merge(first, into);
        await Merge(through, into);

        await Api.UndoMergeEntries(undone == "A" ? first.Id : through.Id);

        var left = undone == "A" ? b : a;
        // A known limit: a text that the second merge added to counts as edited since, so that of A stays in it
        var isJoinedLater = undone == "A" && a != b && a != "" && b != "";
        var expected = string.Join("; ", new[] { own, isJoinedLater ? a : "", left }.Where(text => text != ""));
        var now = (await Api.GetEntry(into.Id))!;
        Plain(now.Note).Should().Be(expected);
        now.CitationForm["en"].Should().Be(own != "" ? own : isJoinedLater ? "" : left, "this one isn't joined, and the second merge chose that of A");
        now.Senses[0].Gloss["en"].Should().Be(expected);
        Plain(now.Senses[0].Definition).Should().Be(expected);
        now.Senses[0].PartOfSpeechId.Should().Be(expected == "" ? null : noun.Id);

        Task<Entry> Create(string text) => Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" }, CitationForm = Texts(text), Note = Rich(text),
            Senses = [new Sense { Gloss = Texts(text), Definition = Rich(text), PartOfSpeechId = text == "" ? null : noun.Id, PartOfSpeech = text == "" ? null : noun }]
        });
    }

    private static MultiString Texts(string text) => text == "" ? new() : new() { ["en"] = text };
    private static RichMultiString Rich(string text) => text == "" ? new() : new() { ["en"] = new RichString(text, "en") };
    private static string Plain(RichMultiString texts) => texts.TryGetValue("en", out var text) ? text.GetPlainText() : "";

    /// <summary>As the merge page does it: it fills gaps and joins texts, and combines the two meanings</summary>
    private async Task Merge(Entry from, Entry to)
    {
        var (source, target) = ((await Api.GetEntry(from.Id))!, (await Api.GetEntry(to.Id))!);
        var result = target.Copy();
        result.Note = JoinedTexts.Join(target.Note, source.Note);
        if (result.CitationForm["en"] == "") result.CitationForm = source.CitationForm.Copy();
        var (sense, other) = (result.Senses[0], source.Senses[0]);
        sense.Gloss = Texts(Plain(JoinedTexts.Join(Rich(sense.Gloss["en"]), Rich(other.Gloss["en"]))));
        sense.Definition = JoinedTexts.Join(sense.Definition, other.Definition);
        if (sense.PartOfSpeechId is null) (sense.PartOfSpeechId, sense.PartOfSpeech) = (other.PartOfSpeechId, other.PartOfSpeech);
        await Api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [other.Id] = target.Senses[0].Id });
    }
}
