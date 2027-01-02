namespace FwLiteProjectSync;

public class FwLiteProjectSyncConfig
{
    /// <summary>
    /// Whether words or meanings that somebody merged in FieldWorks are merged in FW Lite too. Off, the sync writes moves and a delete, which every app understands.
    /// What somebody typed in the merged one or added to it in FW Lite since the last sync goes along. But comments on it, new links to or from it, and what a device
    /// that was offline sends later are deleted with it, and FW Lite can't undo the merge.
    /// Turn it on when hardly any app is left from before FW Lite could merge. Those can't read a merge: they keep showing the merged word,
    /// and nobody else sees a note, citation form or literal meaning typed there.
    /// It can be turned on and off at any time. That only affects merges that are synced from then on.
    /// In FwHeadless: env FwLiteProjectSync__RepeatFieldWorksMergesInCrdt
    /// </summary>
    public bool RepeatFieldWorksMergesInCrdt { get; set; }
}
