using System.Text.Json;
using System.Text.Json.Serialization;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// RECONSTRUCTION. Lab tests for the choice of stored formats (lab-notes/stored-formats).
/// The other format's code could not be read for this study. Everything in this file is a small model built from two
/// summary documents, to see what follows IF the summary is right and the listed assumption holds. A test here says
/// nothing about the real code; each names the assumption it rests on (see 02-reconstruction-assumptions.md).
/// </summary>
public class ReconstructedTrialFormatTests
{
    /// <summary>A1: an edit is one general change that carries the properties that differ, by name, and the later change of a property wins</summary>
    private record GeneralChange(long Time, Dictionary<string, JsonElement> Properties);

    private static Dictionary<string, JsonElement> Replay(IEnumerable<GeneralChange> changes)
    {
        var state = new Dictionary<string, JsonElement>();
        foreach (var change in changes.OrderBy(c => c.Time))
        foreach (var (name, value) in change.Properties)
            state[name] = value;
        return state;
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reconstruction_A1_AChangeByPropertyName_KeepsOnlyTheLaterOfTwoLanguagesOfOneField(bool firstArrivesFirst)
    {
        // Both started from {"en":"old"}; one adds French, the other changes English. The property that differs is the field's whole value
        var one = new GeneralChange(1, new() { ["Speaker|6f0c|MultiUnicode"] = Json("""{"en":"old","fr":"nouveau"}""") });
        var two = new GeneralChange(2, new() { ["Speaker|6f0c|MultiUnicode"] = Json("""{"en":"new"}""") });

        var state = Replay(firstArrivesFirst ? [one, two] : [two, one]);

        state.Single().Value.GetRawText().Should().Be("""{"en":"new"}""", "the same on both devices, and the French text is gone");
    }

    /// <summary>A2: the values are a closed list of types told apart by a type name, with no fallback</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(TextValue), "text")]
    [JsonDerivedType(typeof(IntegerValue), "integer")]
    private abstract record Value;
    private record TextValue(string Text) : Value;
    private record IntegerValue(int Number) : Value;
    private record Sense(string Gloss, Dictionary<string, Value> CustomFields);

    [Fact]
    public void Reconstruction_A2_AClosedListOfValueTypes_FailsToReadTheWholeObjectWhenANewerAppAddedOne()
    {
        var fromNewerApp = """{"Gloss":"g","CustomFields":{"A|1|text":{"$type":"text","Text":"t"},"B|2|gendate":{"$type":"gendate","Date":201905160}}}""";

        var read = () => JsonSerializer.Deserialize<Sense>(fromNewerApp);

        read.Should().Throw<JsonException>("the gloss and the text field are unreadable too");
    }

    /// <summary>The same list with a fallback type: one attribute removes the failure, so A2 is a fault of code and not of the format</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type", IgnoreUnrecognizedTypeDiscriminators = true)]
    [JsonDerivedType(typeof(OpenText), "text")]
    private record OpenValue
    {
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }
    private record OpenText(string Text) : OpenValue;
    private record OpenSense(string Gloss, Dictionary<string, OpenValue> CustomFields);

    [Fact]
    public void Reconstruction_A2_WithAFallback_TheNewTypeIsCarriedAlong()
    {
        var fromNewerApp = """{"Gloss":"g","CustomFields":{"A|1|text":{"$type":"text","Text":"t"},"B|2|gendate":{"$type":"gendate","Date":201905160}}}""";

        var read = JsonSerializer.Deserialize<OpenSense>(fromNewerApp)!;

        read.Gloss.Should().Be("g");
        read.CustomFields["B|2|gendate"].Unknown!["Date"].GetInt32().Should().Be(201905160);
    }

    /// <summary>
    /// A3: a reference is one object with a list of components; adding one is a change of one list item; a circle is only looked for
    /// when the project is opened, and the repair is the same on every device (here: the later link goes).
    /// </summary>
    private record AddComponent(long Time, string Entry, string Component);

    private static (string[] Stored, string[] AfterRepair) OpenProject(IEnumerable<AddComponent> changes)
    {
        var stored = changes.OrderBy(c => c.Time).ToArray();
        var kept = new List<AddComponent>();
        foreach (var link in stored)
        {
            bool Reaches(string from, string to) => from == to || kept.Where(k => k.Entry == from).Any(k => Reaches(k.Component, to));
            if (!Reaches(link.Component, link.Entry)) kept.Add(link);
        }
        return ([.. stored.Select(c => $"{c.Entry}>{c.Component}")], [.. kept.Select(c => $"{c.Entry}>{c.Component}")]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reconstruction_A3_ACircleMadeByTwoDevices_IsStored_AndGoneOnlyAfterTheRepair(bool firstArrivesFirst)
    {
        var (one, two) = (new AddComponent(1, "a", "b"), new AddComponent(2, "b", "a"));

        var (stored, afterRepair) = OpenProject(firstArrivesFirst ? [one, two] : [two, one]);

        stored.Should().Equal("a>b", "b>a");
        afterRepair.Should().Equal(["a>b"], "the same on every device, as long as every reader runs the repair");
    }

    /// <summary>A4: the key of a value is name, id and type, where the fork's is the id alone</summary>
    [Fact]
    public void Reconstruction_A4_AReadableKey_CostsItsNameAndTypeForEachValue()
    {
        var id = Guid.NewGuid();
        var opaque = JsonSerializer.Serialize(new Dictionary<string, object> { [id.ToString()] = new { en = "text" } });
        var readable = JsonSerializer.Serialize(new Dictionary<string, object> { [$"Parsing Note|{id}|MultiUnicode"] = new { en = "text" } });

        (readable.Length - opaque.Length).Should().Be("Parsing Note||MultiUnicode".Length);
    }
}
