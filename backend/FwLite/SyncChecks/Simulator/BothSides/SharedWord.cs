using System.Globalization;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;

namespace SyncChecks.Simulator.BothSides;

/// <summary>The parts of the words that a case edits. New ones end in the letter of whoever adds them.</summary>
public enum Part
{
    /// <summary>The word that everybody edits, another one, a component of it, and the word that the component is a variant of</summary>
    M = 1, O, K, V,
    /// <summary>M's meanings. S1 has the subsenses S1a and S1b.</summary>
    S0, S1, S2, S1a, S1b, O0, K0,
    /// <summary>S0's examples, and the translation of the first</summary>
    X0, X1, T0, T1,
    NewSenseX, NewSenseY, NewSenseL, NewExampleX, NewExampleY, NewExampleL, NewSubsenseX, NewSubsenseY,
    /// <summary>S0's pictures. The second one's file is also that of PO, the picture of O0.</summary>
    P0, P1, PO,
    NewPictureX, NewPictureY, NewPictureL,
}

/// <summary>
/// The words of one case. Each case has its own, so that thousands of them fit into one Send/Receive without influencing each other.
/// </summary>
public record SharedWord(int Case)
{
    public Guid this[Part part] => new($"{0xb0000000 + (uint)part:x8}-0000-4000-8000-{Case:D12}");

    public static (int Case, Part Part)? Parse(Guid id)
    {
        var text = id.ToString();
        if (!text.StartsWith("b00000") || !text[8..24].Equals("-0000-4000-8000-")) return null;
        return (int.Parse(text[24..], CultureInfo.InvariantCulture), (Part)int.Parse(text[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static RichString Text(string text, string ws) => new(text, ws);

    /// <summary>What the words have before anybody edits them, as far as FwLite can say it</summary>
    public Entry[] Entries(Guid partOfSpeech, SemanticDomain domain) =>
    [
        Word(Part.O, "other", Meaning(Part.O0)),
        Word(Part.V, "variant"),
        Word(Part.K, "component", Meaning(Part.K0)),
        Word(Part.M, "main", new Sense
            {
                Id = this[Part.S0], Gloss = { ["en"] = "g S0", ["pt"] = "p S0" }, Definition = { ["en"] = Text("d S0", "en") },
                PartOfSpeechId = partOfSpeech, SemanticDomains = [domain],
                ExampleSentences =
                [
                    new() { Id = this[Part.X0], Sentence = { ["seh"] = Text("X0", "seh") }, Translations = [new() { Id = this[Part.T0], Text = { ["en"] = Text("T0", "en") } }] },
                    new() { Id = this[Part.X1], Sentence = { ["seh"] = Text("X1", "seh") }, Translations = [new() { Id = this[Part.T1], Text = { ["en"] = Text("T1", "en") } }] },
                ],
            }, Meaning(Part.S1), Meaning(Part.S2)) with
            {
                CitationForm = new() { ["seh"] = $"{Case} citation" }, Note = new() { ["en"] = Text("note", "en") }, LiteralMeaning = new() { ["en"] = Text("literal", "en") },
                Components = [new() { Id = Guid.NewGuid(), ComplexFormEntryId = this[Part.M], ComponentEntryId = this[Part.K] }],
            },
    ];

    private Entry Word(Part part, string form, params Sense[] senses) => new() { Id = this[part], LexemeForm = { ["seh"] = $"{Case} {form}" }, Senses = [.. senses] };

    private Sense Meaning(Part part) => new() { Id = this[part], Gloss = { ["en"] = $"g {part}", ["pt"] = $"p {part}" } };

    /// <summary>What only FieldWorks can do: subsenses, a second form, a custom text, a variant and a reversal entry. The pictures and recordings are its own too.</summary>
    public void AddWhatOnlyFlexHas(LcmCache cache)
    {
        var senses = cache.ServiceLocator.GetInstance<ILexSenseFactory>();
        foreach (var part in new[] { Part.S1a, Part.S1b })
            senses.Create(this[part], cache.SenseOf(this, Part.S1)).Gloss.set_String(cache.Ws("en"), $"g {part}");
        var word = cache.WordOf(this, Part.M);
        var form = cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create();
        word.AlternateFormsOS.Add(form);
        form.Form.set_String(cache.Ws("seh"), $"{Case} allomorph");
        form.MorphTypeRA = word.LexemeFormOA.MorphTypeRA;
        cache.SetCustomText(word, "custom");
        cache.WordOf(this, Part.K).MakeVariantOf(cache.WordOf(this, Part.V), null);
        ReversalEntry = AddReversalEntry(cache, "reversal", Part.S0);
        cache.AddPicture(this, Part.P0, Part.S0, cache.AddFile(this, CmFolderTags.LocalPictures, "P0.png", "picture P0"), "caption P0");
        var shared = cache.AddFile(this, CmFolderTags.LocalPictures, "shared.png", "shared picture");
        cache.AddPicture(this, Part.P1, Part.S0, shared, "caption P1");
        cache.AddPicture(this, Part.PO, Part.O0, shared, "caption PO");
        var recording = Path.GetFileName(cache.AddFile(this, Recordings, "M.wav", "recording M"));
        word.LexemeFormOA.Form.set_String(cache.Ws(Audio), recording);
        cache.Get<ILexExampleSentence>(this, Part.X0).Example.set_String(cache.Ws(Audio), TsStringUtils.MakeString(Path.GetFileName(cache.AddFile(this, Recordings, "X0.wav", "recording X0")), cache.Ws(Audio)));
    }

    public const string Audio = "seh-Zxxx-x-audio";
    public const string Recordings = "AudioVisual";

    public string FileName(string name) => $"{Case} {name}";

    /// <summary>The one it starts with. liblcm chooses the id.</summary>
    public Guid ReversalEntry { get; private set; }

    // Its text says which case it is of
    public Guid AddReversalEntry(LcmCache cache, string form, Part sense)
    {
        var entry = cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
        cache.EnglishReversalIndex.EntriesOC.Add(entry);
        entry.ReversalForm.set_String(cache.Ws("en"), $"{Case} {form}");
        entry.SensesRS.Add(cache.SenseOf(this, sense));
        return entry.Guid;
    }
}

public static class SharedWordInFlex
{
    extension(LcmCache cache)
    {
        public T Get<T>(SharedWord word, Part part) where T : class, ICmObject => (T)cache.ServiceLocator.GetObject(word[part]);

        public ILexEntry WordOf(SharedWord word, Part part) => cache.Get<ILexEntry>(word, part);

        public ILexSense SenseOf(SharedWord word, Part part) => cache.Get<ILexSense>(word, part);

        public int Ws(string id) => cache.WritingSystemFactory.GetWsFromStr(id);

        public IReversalIndex EnglishReversalIndex => cache.LangProject.LexDbOA.ReversalIndexesOC.Single(index => index.WritingSystem == "en");

        public IReversalIndexEntry ReversalEntryOf(SharedWord word) => (IReversalIndexEntry)cache.ServiceLocator.GetObject(word.ReversalEntry);

        public void SetCustomText(ILexEntry word, string text) =>
            cache.DomainDataByFlid.SetString(word.Hvo, cache.MetaDataCacheAccessor.GetFieldId("LexEntry", "Singular", true), TsStringUtils.MakeString(text, cache.Ws("en")));

        /// <returns>The path of the new file. What it holds says whose it is.</returns>
        public string AddFile(SharedWord word, string folder, string name, string content)
        {
            var path = cache.PathOf(folder, word.FileName(name));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        public string PathOf(string folder, string name) => Path.Combine(cache.LangProject.LinkedFilesRootDir, folder == CmFolderTags.LocalPictures ? "Pictures" : folder, name);

        public ICmPicture AddPicture(SharedWord word, Part part, Part sense, string path, string caption)
        {
            var picture = cache.ServiceLocator.GetInstance<ICmPictureFactory>().Create(word[part]);
            cache.SenseOf(word, sense).PicturesOS.Add(picture);
            picture.UpdatePicture(path, null, CmFolderTags.LocalPictures, 0);
            picture.Caption.set_String(cache.Ws("en"), caption);
            return picture;
        }

        /// <summary>As FLEx's grammatical info does</summary>
        public void SetPartOfSpeech(ILexSense sense, Guid? partOfSpeech) => sense.SandboxMSA =
            SandboxGenericMSA.Create(MsaType.kStem, partOfSpeech is { } id ? cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>().GetObject(id) : null);

        /// <summary>As under "Grammatical Info. Details": the grammatical info stays the same object, which the sync needs so that analyses of texts keep it.</summary>
        public void ChangePartOfSpeechInPlace(ILexSense sense, Guid? partOfSpeech) => ((IMoStemMsa)sense.MorphoSyntaxAnalysisRA).PartOfSpeechRA =
            partOfSpeech is { } id ? cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>().GetObject(id) : null;

        /// <summary>FieldWorks deletes the subsenses too, but the sync puts them in the place of their parent.</summary>
        public void DeleteOnlyTheSense(ILexSense sense)
        {
            var place = sense.IndexInOwner + 1;
            foreach (var subsense in sense.SensesOS.Reverse().ToArray()) sense.Entry.SensesOS.Insert(place, subsense);
            sense.Delete();
        }
    }
}
