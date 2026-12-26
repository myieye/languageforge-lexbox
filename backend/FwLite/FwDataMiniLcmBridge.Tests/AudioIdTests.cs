using System.Text.Json;
using FwDataMiniLcmBridge.LcmUtils;
using SIL.LCModel.Core.WritingSystems;

namespace FwDataMiniLcmBridge.Tests;

/// <summary>
/// We ask for an audio writing system by its code, and liblcm makes the code itself when it copies the text.
/// If they differ, every sync fails.
/// </summary>
public class AudioIdTests
{
    private record Cases(Dictionary<string, string> AudioIds);

    public static IEnumerable<object[]> AudioIds => JsonSerializer.Deserialize<Cases>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AudioWritingSystemCases.json")), JsonSerializerOptions.Web)!
        .AudioIds.Select(pair => new object[] { pair.Key, pair.Value });

    [Theory]
    [MemberData(nameof(AudioIds))]
    public void LiblcmGivesTheAudioOfATextTheSameCode(string text, string audioId)
    {
        ProjectLoader.Init();
        new CoreWritingSystemDefinition(new CoreWritingSystemDefinition(text)) { IsVoice = true }.LanguageTag.Should().Be(audioId);
    }
}
