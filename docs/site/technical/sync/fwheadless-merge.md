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
    E -- "yes, or a pending merge" --> F[Send/Receive]
    E -- no --> G
    D --> Q[Finish or drop a pending merge]
    F --> Q
    Q --> G[Open FwData + Harmony copies]
    G --> I{Snapshot file exists?}
    I -- no --> J[Import: whole FwData project into Harmony]
    I -- yes --> H[Harmony sync with Lexbox<br/>pull Lite changes down]
    H --> K[Merge: two directional diffs]
    K --> R[Record a pending merge<br/>if FwData changed]
    R --> P[Close FwData<br/>waits until it's written]
    P --> L{FwData changed?}
    L -- yes --> M[Send/Receive<br/>retry once on HTTP 500]
    J --> P
    L -- no --> N[Snapshot of the merge<br/>becomes the project's]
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

It's replaced only **after** the post-merge Send/Receive succeeds, and from the Harmony data, not from FwData.
The new one is written beside the old one and then moved into place, so a crash can't leave half a file.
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
are two-phase for the same reason: links between entries come last, and removed links go before new ones. Before the diff, links whose sense was moved on another device are put on the sense's current entry, so that deleting the old entry doesn't take them along. On the hg side, Chorus does the merging between FwHeadless's copy and other users' commits; FwHeadless
never resolves those itself.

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
references without a main entry, a variant of one of its own senses, loops of entries, or the order of references. The merge leaves them as they are.

## Failure modes

A job ends in success (with counts of the changes made on each side) or a failure that names the step: the
project is unknown, FwHeadless can't authenticate to Lexbox (checked first, so the job fails fast), the project
is blocked, the repo isn't a FieldWorks project, Send/Receive failed, or the Harmony sync failed. A caller
waiting on a job can also time out while the job keeps running.

If FwData can't be written after the merge, the job fails before the Send/Receive: nothing is sent, and the
snapshot stays as it was. The status is then the general "unknown error", with the reason in the message.

**A pending merge.** Between saving FwData and the end of the Send/Receive, FwData already has FW Lite's values and
the snapshot doesn't. A sync that started from there would take those values for edits made in FieldWorks, and write
them over newer edits in FW Lite. So [each merge that changes FwData](https://github.com/sillsdev/languageforge-lexbox/blob/develop/backend/FwHeadless/Services/PendingMergeService.cs)
is recorded in `pending_merge/`, with its own snapshot and an id, before FwData is saved. The id goes into the hg
message, so FieldWorks users see `FieldWorks Lite sync 0a1b2c3d` in the project's history. If the job fails or
stops, the next one begins with that merge:

| What the next job finds | What it does |
|---|---|
| FwData wasn't written since | Drops the merge and starts over |
| The Send/Receive (or a new clone, if the repo was deleted) fails again | Fails and keeps the merge, as often as it takes |
| hg has the commit with the id | Uses the snapshot of the merge, then goes on with a normal sync |
| hg doesn't have it, or Chorus undid it because it wasn't valid | Drops the merge and starts over |

"Starts over" isn't perfect: a FieldWorks edit that was already merged into Harmony is merged again, and wins over a
newer FW Lite edit of the same field. The same goes for a job that stops in the middle of the merge.

The admin routes `sync-harmony` and `regenerate-snapshot` answer `409` while a sync is queued or running, and no sync can
start while they work. `sync-harmony` leaves a pending merge alone, so it works even when the merge can't be sent.

**Blocking.** If Chorus reports a rollback during Send/Receive, FwHeadless blocks the project from syncing
immediately, before *and* after the merge. A blocked project is refused at the trigger endpoint (HTTP 423) and
checked again when its queued job starts. Only an admin can unblock it (or block a project by hand); there's no
button for it.

Other landmines worth knowing: a stale snapshot makes every subsequent diff wrong; a stale hg lock hangs
Send/Receive; and a FieldWorks data-model version that doesn't match FwHeadless's risks corrupt data. When FieldWorks users have upgraded
the project to a newer data model than FwHeadless has, every Send/Receive fails until FwHeadless is updated too, or
someone sends an edit from the old model.
Otherwise it would commit to the branch those users have left.
