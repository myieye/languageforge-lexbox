import re,sys
p='/home/user/wt/late/backend/FwLite/LcmCrdt/EntryRestoreService.cs'
s=open(p).read()
def r(a,b):
    global s
    assert s.count(a)==1,(s.count(a),a)
    s=s.replace(a,b)
r("    public async Task<DeletedEntry?> GetDeletedEntry","    internal static readonly string? Mut = Environment.GetEnvironmentVariable(\"MUT\");\n    public async Task<DeletedEntry?> GetDeletedEntry")
r("if (await db.Entries.AnyAsync(e => e.Id == entryId) && await RestoreLateParts(db, entryId))","if ((Mut == \"1\" || await db.Entries.AnyAsync(e => e.Id == entryId)) && await RestoreLateParts(db, entryId))")
r("if (DeletedBy(changes[id]) is null && await","if ((Mut == \"2\" || DeletedBy(changes[id]) is null) && await")
r("if (partIds.Length == 0 || !(history","if (partIds.Length == 0 || Mut != \"3\" && !(history")
r("if (!history.WasRestored(link.Id) &&","if ((Mut == \"4\" || !history.WasRestored(link.Id)) &&")
r("&& !await db.ComplexFormComponents.AnyAsync(l => l.ComplexFormEntryId == link","&& (Mut == \"5\" || !await db.ComplexFormComponents.AnyAsync(l => l.ComplexFormEntryId == link")
r("l.ComponentSenseId == link.ComponentSenseId)) links.Add(link);","l.ComponentSenseId == link.ComponentSenseId))) links.Add(link);")
r("..senses.Select(s => new MoveSenseToEntryChange(s.Id, s.EntryId, s.Order)),","..senses.Where(_ => Mut != \"6\").Select(s => new MoveSenseToEntryChange(s.Id, s.EntryId, s.Order)),")
r("if (syncedCommits is null)\n","if (syncedCommits is null && Mut == \"7\") syncedCommits = [];\n        if (syncedCommits is null)\n")
r("|| await db.Senses.AnyAsync(s => s.Id == example.SenseId)) examples","|| Mut != \"8\" && await db.Senses.AnyAsync(s => s.Id == example.SenseId)) examples")
r("case MoveSenseToEntryChange move: yield return move.EntryId; break;","case MoveSenseToEntryChange move: if (Mut != \"9\") yield return move.EntryId; break;")
r("if (deletion is null || restore is not null) (del","if (deletion is null || restore is not null && Mut != \"14\") (del")
r("if (await db.Entries.AnyAsync(e => e.Id == sense.EntryId)) senses.Add","if (Mut == \"15\" || await db.Entries.AnyAsync(e => e.Id == sense.EntryId)) senses.Add")
r("..examples.Select(e => new MoveExampleSentenceToSenseChange(e.Id, e.SenseId, e.Order)),","..examples.Where(_ => Mut != \"16\").Select(e => new MoveExampleSentenceToSenseChange(e.Id, e.SenseId, e.Order)),")
r("var restoredIds = await GetRestoredEntryIds(db);","var restoredIds = await GetRestoredEntryIds(db);\n        if (Mut == \"13\") return [];")
open(p,'w').write(s)
p='/home/user/wt/late/backend/FwLite/FwLiteShared/Sync/SyncResultsProcessor.cs'
s=open(p).read()
r("if (remote is null) return syncResults;","if (remote is null || Environment.GetEnvironmentVariable(\"MUT\") == \"10\") return syncResults;")
open(p,'w').write(s)
