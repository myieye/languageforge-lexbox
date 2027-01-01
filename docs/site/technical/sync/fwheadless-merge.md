---
title: The FwHeadless merge
sidebar_position: 3
---

FwHeadless is the only place where Harmony data and FwData meet. It keeps a per-project Harmony database *and* a
Mercurial working copy of the FieldWorks project, and merges between them on request.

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
    E -- yes --> F[Send/Receive]
    E -- no --> G
    D --> G[Open FwData + Harmony copies]
    F --> G
    G --> I{Snapshot file exists?}
    I -- no --> J[Import: whole FwData project into Harmony]
    I -- yes --> H[Harmony sync with Lexbox<br/>pull Lite changes down]
    H --> K[Merge: two directional diffs]
    K --> L{FwData changed?}
    L -- yes --> M[Send/Receive<br/>retry once on HTTP 500]
    L -- no --> N
    J --> N[Save fresh snapshot<br/>from Harmony]
    M --> N
    N --> O[Harmony sync with Lexbox<br/>push FieldWorks-origin changes]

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

It's rewritten only **after** the post-merge Send/Receive succeeds, and from the Harmony data, not from FwData.
The [sync worker](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwHeadless/Services/SyncHostedService.cs) explains why both details matter.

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

Entity order matters. Writing systems, publications, parts of speech, semantic domains, complex form types,
variant types and morph types are synced before entries, because entries reference them. Complex forms and variants
are two-phase for the same reason: links between entries come last, and removed links go before new ones. A link to a sense follows the sense to another entry by itself, in FieldWorks and in FieldWorks Lite, so a moved sense needs no change to its links. On the hg side, Chorus does the merging between FwHeadless's copy and other users' commits; FwHeadless
never resolves those itself.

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
- When FieldWorks deleted an entry or sense that something was merged into in FieldWorks Lite, it is kept and created again in FieldWorks.
  If that merge only arrives after the delete was synced, it is undone instead: the entry or sense stays deleted, and the one that was merged into it is there as before.
- When the other side changed a note, literal meaning, citation form, gloss or definition of a merged entry or sense since the last sync, the new text
  takes the place of the old one in the remaining entry or sense, or comes after its text. So an entry without a citation form is listed under the one
  that was typed in the merged entry, as after FieldWorks's own merge. A changed lexeme form isn't carried over.
- When one side merged into an entry or sense without such a text, and somebody wrote one there on the other side meanwhile, both are kept.
- When FieldWorks can't make a merge, the senses still move. The rest of the entry stays in FieldWorks and comes back in FieldWorks Lite.

### Variants

FieldWorks keeps "variant of" on the variant entry, in a reference that can name several main entries or senses at
once. FieldWorks Lite has one link per main entry or sense, each with its own variant types, "hide minor entry"
choice and comment. So:

- Editing one link of a shared reference first gives it a reference of its own. The other links don't change.
- When several references name the same main entry, only the first of them is read and edited. All of them go when the link is
  deleted.
- When both sides added the same link, it keeps the types and comments of both. FieldWorks wins where they differ.
- When FieldWorks refuses a link because it would make a loop, the merge leaves it out and the next merge removes it from
  FieldWorks Lite too.
- When a type is deleted in FieldWorks Lite, its sub-types stay. A type FieldWorks protects comes back with the next merge.

FieldWorks Lite doesn't read the glosses, features and slots of irregularly inflected forms, how types are nested,
references without a main entry, a variant or component link from an entry to one of its own senses, loops of entries, or the
order of references. The merge leaves them as they are.

## Failure modes

A job ends in success (with counts of the changes made on each side) or a failure that names the step: the
project is unknown, FwHeadless can't authenticate to Lexbox (checked first, so the job fails fast), the project
is blocked, the repo isn't a FieldWorks project, Send/Receive failed, or the Harmony sync failed. A caller
waiting on a job can also time out while the job keeps running.

**Blocking.** If Chorus reports a rollback during Send/Receive, FwHeadless blocks the project from syncing
immediately, before *and* after the merge. A blocked project is refused at the trigger endpoint (HTTP 423) and
checked again when its queued job starts. Only an admin can unblock it (or block a project by hand); there's no
button for it.

**Changes from a newer app.** FwHeadless keeps a change that it can't read, like an app does, but doesn't merge the
project until it is updated: what the change did looks undone in its copy, so the merge would undo it in FieldWorks. The job
ends with `UnableToSync` and says that Lexbox needs an update. FieldWorks' side isn't written, and the first sync after the
update brings everything over. Only an update that knows the change ends this; an admin can't unblock it. FwHeadless's log
names the change, its commit and its model version.

Other landmines worth knowing: a stale snapshot makes every subsequent diff wrong; a stale hg lock hangs
Send/Receive; and a FieldWorks data-model version that doesn't match FwHeadless's risks corrupt data.
