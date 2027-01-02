---
title: The FwHeadless merge
sidebar_position: 3
---

FwHeadless is the only place where Harmony data and FwData meet. It keeps a per-project Harmony database *and* a
Mercurial working copy of the FieldWorks project, and merges between them on request. A merge writes to a copy of that
database, the **fork**, so that nobody gets anything of a merge that didn't work out.

## The merge is user-triggered, always

There is no scheduler, no cron and no Mercurial hook. A merge happens because someone pressed a button:

- FieldWorks Lite → the Sync dialog's **Sync** button, or
- Lexbox → **Sync FieldWorks Lite** on the project page.

Both go `POST /api/fw-lite/sync/trigger/{projectId}` (Lexbox) → `POST /api/merge/execute` (FwHeadless), which
only *queues* the job. [One global worker](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwHeadless/Services/SyncHostedService.cs) processes projects one
at a time, so a queued project waits. Queuing is deduplicated: triggering a project that's already queued is a no-op,
because the queued job hasn't read the repo yet and will pick up the caller's changes. Triggering a project whose job is
already *running* is refused with `429`, since that job may have read the repo before the caller's changes arrived; the
caller sees "A sync is already running for this project" and tries again once it finishes.

The client then polls for the result, but the job doesn't depend on it: closing FieldWorks Lite or the web page
doesn't stop a queued job. FieldWorks Lite stops waiting after **15 minutes**; the Lexbox web button keeps waiting. The **first-ever**
sync for a project clones the hg repo and imports every entry into a new Harmony database, which takes minutes.

## The sync cycle

```mermaid
flowchart TD
    A[Queued job starts] --> B{Project code known?<br/>Lexbox auth OK?<br/>Not blocked?}
    B -- no --> X[Return failure status]
    B -- yes --> C{FwData copy exists?}
    C -- no --> D[hg clone<br/>first sync only]
    C -- yes --> E{Pending hg commits?}
    E -- "yes, or a pending merge" --> F[Send/Receive]
    E -- no --> G
    D --> Q[Drop a pending merge that didn't reach hg,<br/>finish one that did]
    F --> Q
    Q --> G[Open FwData + Harmony copies]
    G --> I{Snapshot file exists?}
    I -- no --> J[Import: whole FwData project into Harmony]
    I -- yes --> H[Harmony sync with Lexbox<br/>pull Lite changes down]
    H --> S[Copy the Harmony database: the fork]
    S --> K[Merge FwData and the fork:<br/>two directional diffs]
    K --> R[Record a pending merge<br/>with a snapshot of the fork]
    R --> P[Save FwData]
    P --> L{FwData file written?}
    L -- yes --> M[Send/Receive<br/>retry once on HTTP 500]
    L -- no --> O
    M --> O[Harmony sync: fork → Lexbox<br/>→ FwHeadless's own database]
    O --> N[Snapshot of the merge<br/>becomes the project's, fork is deleted]
    J --> T[Save the snapshot,<br/>then Harmony sync with Lexbox]

    style K fill:#f99,stroke:#333
    style N fill:#ff9,stroke:#333
```

**The snapshot** is a JSON file kept next to the project's data. It records the whole
dictionary state: entries, senses, parts of speech and the rest, as of the last successful merge. Two things
depend on it:

- It's the baseline the merge diffs against (see [Merge semantics](#merge-semantics) below). Without a "what it
  was last time", there's no way to tell what each side changed.
- Its presence decides between merging and importing. No snapshot (normally a project's first sync, but also a
  lost snapshot) means FwHeadless *imports* the whole FwData project into the Harmony database instead of
  merging, and skips pulling FieldWorks Lite changes from Lexbox first.

It's replaced only **after** the post-merge Send/Receive succeeded and FwHeadless's own database has the merge, and from the
Harmony data, not from FwData. That data comes from the fork, before the fork gets anything else from Lexbox. So an edit that
arrives during a merge isn't in the snapshot, and the next merge brings it to FieldWorks.
The new one is written beside the old one and then moved into place, so a crash can't leave half a file.
The [sync worker](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwHeadless/Services/SyncHostedService.cs) explains why both details matter.

One thing in the snapshot isn't from the Harmony data: a recording or picture whose file the server can't find.
FwData doesn't get it, so the snapshot keeps what FwData has there. It stays in FieldWorks Lite, and the first merge that can find the file sends it.

**What FieldWorks has** is recorded in a second file, `fw_sent_to_fieldworks.json`, right after the snapshot: Harmony's sync
state (per client the number of commits, the newest date and a hash) of the commits that the merge started from and of
those it wrote from FieldWorks' changes. FwHeadless also fetches commits between merges, so its Harmony database can't tell what
FieldWorks still lacks. The Sync dialog's **New data** for FieldWorks Classic counts from this record. For a project that was last
merged before the record existed, it counts the commits dated after the snapshot, until the next merge. Until a project's first
merge is finished, it counts everything on Lexbox. For FieldWorks' own new commits the dialog says **Unknown** when FwHeadless
can't reach the Mercurial repository or has no clone of it yet. Syncing is still possible then.

## Merge semantics

[The merge](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwLite/FwLiteProjectSync/CrdtFwdataProjectSyncService.cs) computes two directional diffs per entity type against the snapshot:

1. snapshot → current FwData, applied to Harmony
2. current FwData → current Harmony data, applied to FwData

Because step 1 runs first, its result is already in Harmony when step 2 reads it. So:

| Field changed since last merge | Result |
|---|---|
| In FieldWorks only | FieldWorks value wins (arrives in Harmony via step 1) |
| In FieldWorks Lite only | Lite value wins (arrives in FwData via step 2) |
| On both sides | **FieldWorks Classic value wins** |

A move in FieldWorks Lite can arrive late, for example from a device that was offline, when the entry or sense that something was moved into
has already been deleted in FieldWorks. Harmony then deletes what was moved, but FieldWorks still has it in its old place, and nobody deleted it.
So [the merge](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwLite/FwLiteProjectSync/LateMoves.cs) first creates it again in Harmony
where it was at the last merge, with what FieldWorks Lite changed in it since then and with its links to complex forms.
It doesn't do that when somebody in FieldWorks Lite deleted it, or what it was in at that time.
If somebody has restored the deleted entry in FieldWorks Lite meanwhile, what was moved goes into the restored entry instead.

The same goes for the opposite: FieldWorks Lite deletes an entry that FieldWorks merged into another one, or took a sense out of. The senses stay where
FieldWorks put them, as they do between two FieldWorks users, whichever of the two arrives first. A sense or example that was deleted by itself in FieldWorks Lite stays deleted.

**When FieldWorks swaps a lexeme form.** "Swap Lexeme Form with Allomorph" makes another object the lexeme form, but FieldWorks Lite
only stores the lexeme form's text, not which form it is. So the snapshot also has the id of each word's lexeme form. Before the entries are
compared, [the merge](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwLite/FwLiteProjectSync/LexemeFormSwaps.cs)
goes through the history of each word that was ever swapped. A correction that was typed while the old form was on the screen goes to that
form, which is an allomorph now, and FieldWorks Lite shows the new lexeme form again. If FieldWorks changed or deleted the old form too, that
stays, and the correction is only in the word's history. FieldWorks Lite notes in the commit what was on the screen. If that fits more than one form,
the correction is only in the history too. For an edit from a version that doesn't note it, only its time counts.

FieldWorks has one definition for a writing system that is both vernacular and analysis; Harmony has two. After step 2, both get
the name, abbreviation and font that FieldWorks has now. If someone changed only one of them in Lite, the other follows in the
same merge. If they were changed differently, the analysis one wins. A new writing system gets FieldWorks' default font.

**The tree of senses belongs to FieldWorks.** FieldWorks Lite edits a flat list of senses and only keeps a copy of
each subsense's parent, to number them 1, 1.1, 1.2. Neither diff writes the parent. After them, the merge
reads the tree from FwData, compares it with the parents stored in Harmony, not with the snapshot, and stores what
is different. So a project from before this existed gets its parents at its next merge, and FwData never changes because of them.

The first diff compares the order of senses with the same parent only. The flat list alone doesn't tell what was moved:
`a, b, c` becomes `a, c, b` by a move of `c` as well as of `b`, and a move of `b` would replace one that was made in FieldWorks Lite.
A sense that FieldWorks gave another parent is placed there like a new one, and the order of its own subsenses isn't touched.

Moving senses in FieldWorks Lite only changes the order of senses with the same parent. Between the two steps, the merge
puts each entry's senses in the nearest order that fits FwData's tree, and writes that order to Harmony too. A new sense is at the top level.

Entity order matters. Writing systems, publications, parts of speech, semantic domains, complex form types,
variant types and morph types are synced before entries, because entries reference them. Complex forms and variants
are two-phase for the same reason: links between entries come last, and removed links go before new ones. A link to a sense follows the sense to another entry by itself, in FieldWorks and in FieldWorks Lite, so a moved sense needs no change to its links. On the hg side, Chorus does the merging between FwHeadless's copy and other users' commits; FwHeadless
never resolves those itself.

**Custom fields** come before all of that, and only from FieldWorks: FW Lite gets the same fields, with their label,
type and, for list fields, which list, and never adds or deletes one in FieldWorks. Single-line text is synced both ways like any other text. Other types
(dates, numbers, lists, paragraphs) are only listed by name. Because a field that disappears takes all its
texts along, a field that FW Lite lost comes back with FieldWorks' texts, and the job fails before it changes anything if FW Lite still doesn't
have the same fields as FieldWorks. The job also fails if FW Lite has texts in a field that neither FieldWorks nor the snapshot has, for example
because an older backup was restored and accepted: FW Lite can't create the field in FieldWorks, and deleting it would delete the texts. The message names the
fields. Create them again in FieldWorks with the same name and type (`String` is the choice "first analysis" or "first vernacular" writing system,
`MultiUnicode` any other), do a Send/Receive, and the next job puts the texts back. A snapshot from before custom fields were synced says nothing about their texts, so the first merge after that only adds.

### Merged entries and senses

When somebody merged two entries or senses, the same merge is made on the other side, instead of moves and a delete.
Otherwise whatever only the other side knows about would be deleted: allomorphs, pronunciations and links from texts in
FieldWorks, comments and new senses in FieldWorks Lite.

FwHeadless does this for merges made in FieldWorks only when `FwLiteProjectSync__RepeatFieldWorksMergesInCrdt` is `true`. It is off by
default because apps from before FieldWorks Lite could merge can't read such a merge: they keep showing the merged entry, and nobody else sees
a note typed there. While it is off, the merge reaches FieldWorks Lite as moves and a delete. Every app understands those. Texts,
senses, examples and pictures that somebody added to the merged entry since the last sync go along: a text is written where the remaining entry has
none, and otherwise behind that one, as FieldWorks does it. A sense that somebody moved elsewhere stays there. But comments on the merged entry are
deleted with it, and so are new links and what a device sends later that was offline, and nobody can undo the merge in FieldWorks Lite.
Turn it on when hardly any such app is left. It can be switched at any time: only merges that are synced from then on are affected.
Merges made in FieldWorks Lite are always repeated in FieldWorks.

- From FieldWorks Lite, step 2 starts with FieldWorks's own merge. The values that were chosen in FieldWorks Lite are written after it.
- FieldWorks keeps no record of a merge. An entry that is gone counts as merged when all of its senses that still exist are
  in one other entry that has its whole headword as a form, and a sense when its examples and pictures are in one other sense.
  When the headword is an allomorph of an entry with another headword, which only a merge does, the entry counts as merged into
  that one also if somebody moved, edited or deleted some of its senses before the sync.
- When both merged the same two in opposite directions, the entry that FieldWorks Lite kept stays.
- When FieldWorks merged an entry or sense into one that FieldWorks Lite deleted, only the deleted one goes, and the merged one is there as before in both.
  What only FieldWorks knows of it, such as allomorphs, is lost. If the delete arrives after the merge was synced, both are gone.
- When FieldWorks deleted an entry or sense that something was merged or moved into in FieldWorks Lite, it is kept and created again in FieldWorks.
  If that merge only arrives after the delete was synced, it is undone instead: the entry or sense stays deleted, and the one that was merged into it is there as before.
- When the other side changed a note, literal meaning, citation form, gloss or definition of a merged entry or sense since the last sync, the new text
  takes the place of the old one in the remaining entry or sense, or comes after its text. So an entry without a citation form is listed under the one
  that was typed in the merged entry, as after FieldWorks's own merge. A changed lexeme form isn't carried over.
- Undoing a merge in FieldWorks Lite writes the texts that the merge had changed as they were before it. On a device that doesn't have yet what
  FieldWorks changed in such a text since the merge, the undo is the newer edit, so FieldWorks' text is replaced on both sides. The history still has it.
- A known limit when two people in FieldWorks Lite merge the same three entries or senses differently, before either hears of the other: one merges
  B into C, the other merges B into A and then C into A. In the end all three are one, but A can lack texts and the part of speech of B and C, because
  the one who chose them didn't know that B was in C. They aren't deleted: undoing the merges brings B and C back with theirs.
- When one side merged into an entry or sense without such a text, and somebody wrote one there on the other side meanwhile, both are kept.
- A merge in FieldWorks Lite joins the texts in custom fields of both, and the sync writes the joined text to FieldWorks like any other text.
  In a field with room for one text (`String`), a text replaces a recording. The recording's file stays.
  A merge made in FieldWorks itself leaves out the merged one's custom texts of the type `MultiString`.
- When FieldWorks can't make a merge, the senses still move. The rest of the entry stays in FieldWorks and comes back in FieldWorks Lite.
  The sync result says how many merges that were, in FieldWorks Lite and on the project page, but not which ones: only the log
  has their ids. They aren't counted among the changes made in FieldWorks.

### Homograph numbers

Both sides number homographs themselves, by the same rules, so the entry diffs leave the numbers out. After each diff the merge compares them for each
group of homographs, and usually has nothing to write.

- An order that somebody chose in FieldWorks goes to FieldWorks Lite. Entries that FieldWorks doesn't have yet keep their places among them, so a restored entry can be the first one again.
- FieldWorks has the last word. It can number by another writing system than the default vernacular one, and its numbers then go to FieldWorks Lite in the same merge.

### Variants

FieldWorks keeps "variant of" on the variant entry, in a reference that can name several main entries or senses at
once. FieldWorks Lite has one link per main entry or sense, each with its own variant types, "hide minor entry"
choice and comment. So:

- Editing one link of a shared reference first gives it a reference of its own. The other links don't change.
- When several references name the same main entry, only the first of them is read and edited. All of them go when the link is
  deleted.
- When the main entry or sense of a link is deleted, FieldWorks keeps the reference with its types and comment, whichever side
  deleted it. FieldWorks Lite doesn't show it. A new link that has all of its types and comments fills it again, for example
  when the deleted entry is restored. Otherwise the new link gets a reference of its own beside it.
- When both sides added the same link, it keeps the types and comments of both. FieldWorks wins where they differ.
- FieldWorks keeps the variant types of a link in an order. FieldWorks Lite has them without one, so the merge only adds and
  removes types and leaves that order alone. A type added in Lite goes last.
- When FieldWorks refuses a link because it would make a loop, the merge leaves it out and the next merge removes it from
  FieldWorks Lite too.
- When a type is deleted in FieldWorks Lite, its sub-types stay. A type FieldWorks protects comes back with the next merge.

FieldWorks Lite doesn't read the glosses, features and slots of irregularly inflected forms, how types are nested,
references without a main entry, a variant or component link from an entry to one of its own senses, loops of entries, or the
order of references. The merge leaves them as they are.

### Reversal entries

Reversal entries are the exception to the rules above: they only go from FieldWorks to Harmony, because FieldWorks Lite
shows them but can't edit them yet. After the entries, Harmony's reversal entries are made equal to FwData's, whatever the snapshot
says. Reversal indexes with the same writing system count as one, and an index that can't be read, for example because
its writing system code isn't valid, is logged and left as it is in Harmony.

One thing does go back to FwData: the links of a restored word or meaning. When a deleted meaning is removed from FwData,
its reversal entries there lose their link to it, but Harmony keeps the link, as it was in FwData just before that. When the meaning is restored in FieldWorks Lite, the
merge creates it in FwData again and links it to those reversal entries again. A reversal entry that was deleted in FieldWorks meanwhile stays deleted.

## Resetting the hg repo

An admin's project reset deletes FwHeadless's Mercurial working copy, but not its Harmony database or the snapshot.
The next job clones whatever is in the repo by then, but only merges it if it has everything from the last merge. See
"A repo that was reset" below, also for what an admin can do when there is only an older backup.

## Pictures and recordings

FwHeadless always takes a project's files from `LinkedFiles` in the project's folder, because Send/Receive only carries
those. In FieldWorks a user can choose another folder for linked files (`LinkedFilesRootDir`), but that folder is on their
computer. While it is somewhere else, files that are added in FieldWorks don't reach FW Lite, and FieldWorks doesn't see
files from FW Lite, because those arrive in the project's folder. Existing files and links stay, also when FieldWorks leaves
the files where they are and gives the pictures a full path on that computer.

A file that vanished from the repository is only deleted in FW Lite if nothing uses it any more, in FieldWorks or on a device. Otherwise
its link stays, and a device that has the file is asked to upload it again.

## Failure modes

A job ends in success (with counts of the changes made on each side) or a failure that names the step: the
project is unknown, FwHeadless can't authenticate to Lexbox (checked first, so the job fails fast), the project
is blocked, the repo isn't a FieldWorks project, a writing system's code is spelled differently in FieldWorks and
FieldWorks Lite (`pt-BR` and `pt-br`; the merge then changes nothing), the settings file of a
writing system in the project, even a hidden one, is missing or damaged (the merge changes nothing here either), Send/Receive failed, or the Harmony sync failed. A caller
waiting on a job can also time out while the job keeps running.

Old projects can have codes that FieldWorks no longer makes, such as `en-Latn`, which it now shortens to `en`. If such a
writing system is removed or replaced in FieldWorks, the merge doesn't add it back there. It stays in the FieldWorks Lite project,
and every merge fails while someone's new text is in it. If FieldWorks only hid the writing system, the text goes there, unseen until
it is shown again.

If FwData can't be written after the merge, the job fails before the Send/Receive: nothing is sent, and the
snapshot stays as it was. The status is then the general "unknown error", with the reason in the message.

**A pending merge.** Between saving FwData and the end of the job, FwData already has FW Lite's values and
the snapshot doesn't. A sync that started from there would take those values for edits made in FieldWorks, and write
them over newer edits in FW Lite. So [each merge](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwHeadless/Services/PendingMergeService.cs)
is recorded in `pending_merge/`, with its fork, its own snapshot and an id, before FwData is saved. The id goes into the hg
message, so FieldWorks users see `FieldWorks Lite sync 0a1b2c3d` in the project's history. If the job fails or
stops, the next one begins with that merge:

| What the next job finds | What it does |
|---|---|
| Nothing recorded, or FwData wasn't written since | Deletes the fork and starts over |
| The project's snapshot was replaced since the merge began | Sends and receives, moves the merge aside and starts over, see below |
| The record can't be read | Fails and keeps everything, because FieldWorks may have the merge. The log says how to restore the record or give the merge up |
| The Send/Receive (or a new clone, if the repo was deleted) fails again | Fails and keeps the merge, as often as it takes |
| hg has the commit with the id | Sends the fork to Lexbox, uses the snapshot of the merge, then goes on with a normal sync |
| hg doesn't have it, or Chorus undid it because it wasn't valid | Deletes the fork and starts over |

Whether there is something to send depends on whether the FwData file was written, not on the number of changes that the
merge reports. That number is counted by hand for each kind of change, and a missed one would never be sent. FwHeadless tells by the
file's time, so a merge waits 2 seconds if the file was written just before. The record also has a hash of the file, for a copy of the project folder
that lost the times.

Only the merge itself may be committed with its id. After a new clone, or once Chorus has undone the merge, FwData doesn't have it any more,
and whatever is uncommitted is something else, such as a picture. FwHeadless then sends that without the id.

Starting over costs nobody an edit, because nothing of the merge had left the fork. Once a merge is sent to FieldWorks, it's never
started over: FW Lite users may already have it, and may have edited it again.

**After a rollback.** An FwHeadless from before pending merges ignores `pending_merge/` and merges the same edits again. When a newer one is deployed later,
that old merge is out of date, and its snapshot would make everything synced since look like edits in FieldWorks. The record has a hash
of the project's snapshot that the merge started from, and only finishing a merge replaces that snapshot. So if the hash differs, or the
snapshot was written again after the merge began, the merge isn't finished. FwData can still have something of it that was never committed, so FwHeadless first
does a Send/Receive, even if hg reports nothing to send. Then the folder is renamed to `pending_merge_outdated_<id>_…` and logged as a warning.
It has a copy of the project's database, and an admin can delete it once the project is fine.

Don't reset the project, or delete its repository on FwHeadless, between a rollback or `discardPendingMerge=true` and the next successful sync. What FwData has
of the merge but hg doesn't would be lost, and that sync would take the older values for edits in FieldWorks and revert FW Lite's.

If Lexbox can't be reached after the Send/Receive, the job fails with `CrdtSyncFailed`, but the merge is finished: FwHeadless's own
database takes it straight from the fork, and FwHeadless keeps trying to sync that with Lexbox for about 25 minutes, and
then again once a day.

The admin routes `sync-harmony` and `regenerate-snapshot` answer `409` while a sync is queued or running, and no sync can
start while they work. `regenerate-snapshot` also refuses while a merge is pending, unless `discardPendingMerge=true`. That only drops
a merge that wasn't sent. If it's in FwData, the next sync sends that, moves the merge aside, and takes its values for FieldWorks' edits. A merge that was sent is finished instead,
and only together with `preserveAllFieldWorksCommits=true`, because the new snapshot has to include it. FwHeadless then sends it to Lexbox with a Harmony sync a few seconds later. If the fork of a sent merge is lost, syncs
fail and the route says what to do: delete `pending_merge/` by hand, at the cost of what FW Lite users changed since in the fields that FieldWorks
changed in that merge. `sync-harmony` leaves a pending merge alone, so it works even when the merge can't be sent.
Don't use it after a project's first sync was stopped. Repeat that sync instead: otherwise it can revert what FW Lite users edited in between.

**A repo that was reset.** An admin's project reset deletes FwHeadless's Mercurial working copy, but not its Harmony database or
the snapshot. With an older backup in the repo, a merge would take everything newer for deleted in FieldWorks. So one rule holds
from the reset on: FwHeadless only merges a repo that has everything from the last merge, unless an admin accepts the repo as it is.

1. **Lexbox marks the project as being reset.** Until the reset is finished, FwHeadless doesn't clone, or it could fetch the old repo
   and send it to the new one. A project that still has its working copy syncs as usual.
2. **FwHeadless records the last commit that it and Lexbox both had,** and deletes its working copy.
3. **Lexbox empties the repo.** Only then can the admin upload a backup, or leave the repo empty. Either one ends the reset. If a sync is
   running, or something fails before that, Lexbox takes back the mark. In either case, and also if Lexbox stops halfway, the admin can start again.
4. **The next job clones the repo, and only merges if that builds on the recorded commit.** Otherwise the job fails with
   `ProjectIncompatible` and changes nothing.

A refused project syncs again when:

- a FieldWorks user who still has that commit does a Send/Receive, or
- an admin restores a backup that has it, or
- an admin accepts the repo as it is, with `regenerate-snapshot`. That answers `409` until a sync has fetched the repo, so
  it can't accept one that isn't there yet. The `commitId` decides what the next merge does with words that the repo
  doesn't have: at the last Harmony commit from before the backup, it adds them to FwData; at the last commit of the last merge,
  it deletes them in FW Lite.

If the working copy was already gone or damaged at the reset, the last commit is unknown and only the last way is left. The same holds
if the last merge was by an FwHeadless from before resets were recorded, and the working copy is gone when a newer one syncs the project for the first time. A repo that was
rebuilt with new commit ids is refused too, even if it has the same entries. If a repo does have everything, use the last commit of the last merge.

Audio and pictures aren't covered by `regenerate-snapshot`: the next full sync deletes files in FW Lite that the repo doesn't have. Add them to the
backup first, or take a newer one. Until the check has passed, `sync-harmony` leaves files alone.

**Deleted settings.** Send/Receive copies FieldWorks' dictionary and reversal index settings between the repository and
`ConfigurationSettings/`, but it never removes a file there that somebody else deleted. FwHeadless keeps its folders between syncs,
so it would add the deleted file again with its next Send/Receive. Before each one, it therefore deletes the files in that folder
that the history says were deleted and that the current commit doesn't have. If it can't tell, it leaves them.

**Blocking.** If Chorus reports a rollback during Send/Receive, FwHeadless blocks the project from syncing
immediately, before *and* after the merge. A blocked project is refused at the trigger endpoint (HTTP 423) and
checked again when its queued job starts. Only an admin can unblock it (or block a project by hand); there's no
button for it.

**A stopped Send/Receive.** LfMergeBridge first merges or updates the files in hg, and then rebuilds the project's
`.fwdata` file from them. If FwHeadless is stopped in between, the next sync rebuilds that file before it does anything
else. Otherwise the next Send/Receive would write the old file over what FieldWorks users have sent. The same goes for a
Send/Receive that failed on the way. If FieldWorks users have upgraded the project to a newer data model since, such a
project can't sync until FwHeadless supports that model.

**Changes from a newer app.** FwHeadless keeps a change that it can't read, like an app does, but doesn't merge the
project until it is updated: what the change did looks undone in its copy, so the merge would undo it in FieldWorks. The job
ends with `UnableToSync` and says that Lexbox needs an update. FieldWorks' side isn't written, and the first sync after the
update brings everything over. Only an update that knows the change ends this; an admin can't unblock it. FwHeadless's log
names the change, its commit and its model version.

**A project that can't be read completely.** liblcm keeps a record half empty when it can't load all of it, for
example because of text in a custom field that isn't defined. The rest would look deleted in FieldWorks, and would
be gone from the file once that record changes. So the merge reads the whole lexicon before it changes anything, and
the job ends as `ProjectIncompatible` with the name of the record and how to repair it. A project that is opened
directly stops when it gets to that record. Records that FW Lite never changes, such as the notebook and texts, don't
stop anything: liblcm copies them to the new file as they are.

Two cases go unnoticed, in FieldWorks too: elements that liblcm doesn't know, and `AUni` texts in a writing system
that the project doesn't have.

Other landmines worth knowing: a stale snapshot makes every subsequent diff wrong; a stale hg lock hangs
Send/Receive; and a FieldWorks data-model version that doesn't match FwHeadless's risks corrupt data. When FieldWorks users have upgraded
the project to a newer data model than FwHeadless has, every Send/Receive fails until FwHeadless is updated too, or
someone sends an edit from the old model.
Otherwise it would commit to the branch those users have left.
