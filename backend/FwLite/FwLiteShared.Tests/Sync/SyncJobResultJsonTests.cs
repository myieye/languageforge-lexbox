using System.Text.Json;
using LexCore.Sync;

namespace FwLiteShared.Tests.Sync;

/// <summary>Apps and Lexbox are updated at different times, so each reads what the other one's older or newer version sends.</summary>
public class SyncJobResultJsonTests
{
    [Fact]
    public void AResultFromAnOlderServer_HasNoRefusedMerges() =>
        Parse<SyncJobResult>("""{"status":"Success","error":null,"syncResult":{"crdtChanges":1,"fwdataChanges":2}}""")
            .SyncResult.Should().Be(new SyncResult(1, 2, RefusedMerges: 0));

    [Fact]
    public void AResultIsReadByThisAppAndByAnOlderOne()
    {
        var sent = JsonSerializer.Serialize(new SyncJobResult(new SyncResult(1, 2, RefusedMerges: 3)), JsonSerializerOptions.Web);

        Parse<SyncJobResult>(sent).SyncResult.Should().Be(new SyncResult(1, 2, RefusedMerges: 3));
        Parse<OldSyncJobResult>(sent).Should().Be(new OldSyncJobResult(SyncJobStatusEnum.Success, null, new OldSyncResult(1, 2)));
    }

    /// <summary>With the options of ReadFromJsonAsync, which reads the result in every version</summary>
    private static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)!;

    // As released before refused merges were counted
    private record OldSyncJobResult(SyncJobStatusEnum Status, string? Error, OldSyncResult? SyncResult);
    private record OldSyncResult(int CrdtChanges, int FwdataChanges);
}
