# Can an existing tool replace Harmony?

Research of 2026-12-14. Shortened public copy: the appendices are not published.

**Update after this was written:** the Loro spike was run the same day and came out as no-go on memory ([loro-spike-results.md](loro-spike-results.md)). Harmony was then measured against the same limits and misses most of them too, mainly because each delete scans every snapshot ([harmony-baseline-results.md](harmony-baseline-results.md), measured on rc.498). The sized list of Harmony fixes is in [harmony-work-list.md](harmony-work-list.md).

## Answer

No existing tool replaces Harmony today. About 105 candidates were catalogued and 16 compared in depth against a rated requirement list. Each one either lacks a .NET client for Android and iOS, needs the server to be the only authority (which ends device-to-device sync), merges in a way users would notice, or is too young to build on.

Three results are still worth acting on:

1. **Loro is the one credible engine swap.** Its merge behaviour meets every must-have, and it brings moves, cycle-safe trees, forks, time travel and history trimming. A 4-day spike on real phones decides whether it is viable. Even then we keep writing the read model, sync relay, history views and migration (6 to 9 months), so it is a choice, not a shortcut.
2. **Fixing Harmony in place costs about the same as any swap** (5 to 8 developer-months for the must-haves), carries no migration risk, and most of today's pain comes from two design choices that can be removed without changing the core.
3. **The surveys found ready-made answers to Harmony's open design questions** (truncation, entry merge, referential integrity, sync gaps). See "Techniques to borrow".

My recommendation: keep Harmony, take the borrowed techniques, and run the Loro spike only if the team wants a real second option on the table. Revisit DoltLite and Jazz 2 in about a year.

## How the comparison was done

- **Requirements**: 22 Harmony features FwLite uses and 21 wishes or pain points, from the code and both issue trackers. Each is rated Must / Probably needed / Possibly dispensable by the user outcome it serves, so that tools are not ruled out over mechanisms that happen to be how Harmony works.
- **Surveys**: CRDT libraries (about 50) and sync engines, local-first and versioned databases (about 55), found through crdt.tech, the localfirst.fm landscape, awesome lists, GitHub topics and NuGet.
- **Deep comparisons** of the shortlist against the requirement list and eight hard cases (sense moved while edited elsewhere, entry deleted while a sense is added, concurrent list inserts, per-writing-system fields, entry merge, 50k-entry import, mixed app versions, a device offline for months).
- **Baseline**: what it costs to keep Harmony and close its gaps.

All of this is desk research. Nothing was built or run; claims in the appendices are marked verified (with source) or unverified.

## What actually filters candidates

Requirements that removed candidates, in order of how many they removed:

| Requirement | Why it filters |
|---|---|
| .NET client on Android and iOS (MAUI) | Nearly every CRDT engine is JS or Rust with at most a desktop-only community C# binding. |
| Works offline for weeks, then merges by edit time | Rules out engines where arrival order decides (Jazz 2, plain PowerSync), where deleted-item markers expire in days (Ditto, Couchbase), or that reject offline writes (Zero). |
| Device-to-device sync (Wi-Fi and USB folder ship today) | Rules out every server-authoritative design: PowerSync, Jazz 2, LiveStore, Zero. |
| Self-hosted, open source, no SaaS | Rules out SQLite Sync's coordinator, Ditto, Couchbase's licence terms, Turso. |
| Per-field and per-writing-system merge | Rules out whole-document and whole-row merge (Couchbase, Datasync, Dotmim.Sync). |

Requirements that turned out not to filter, because the outcome can be reached another way: app-written apply logic, library-owned projected tables, cascade on delete, projection hooks, drafts and review, character-level rich text. Full history is undecided (see "Decisions").

## Shortlist results

| Candidate | Verdict | What decides it |
|---|---|---|
| **Loro** (Rust CRDT engine) | Replace Harmony, only if a spike passes | Meets every must-have on merge behaviour. No .NET binding for Android or iOS, and the C# binding generator has an open crash under iOS AOT. Phone memory for a 300k-object document is unmeasured. Mostly one developer. |
| **DoltLite** (SQLite fork with Dolt version control) | Borrow ideas now, revisit in a year | The only candidate that keeps EF Core over SQLite and adds history, branches and push/pull. Convergence without a human is achievable. But it is nine months old, keeps roughly 8 to 16 KB per separately committed row change, has no history truncation, and has no packaged Android or iOS builds. |
| **PowerSync** (self-hosted, .NET SDK) | Could replace part (transport, client store, upload queue) | Merge logic becomes our own code on the server, which makes entry merge, review, truncation and live server state easier. Costs: no device-to-device sync, the server becomes the only authority, more to operate (Node service, logical replication, MongoDB recommended), and a small .NET user base. |
| **SQLite Sync** (sqlite.ai) and cr-sqlite | Borrow ideas only | The sync coordinator is closed and hosted. Merge picks the side with more edits, not the latest. No history, no .NET package, JSON columns merge as whole cells. |
| **Jazz 2** | Borrow ideas only | Beta. One server decides every write, so no device-to-device sync, and old offline edits beat newer ones on arrival. Good history, truncation, schema lenses and permissions. Worth another look if it gains a peer mode. |
| **Automerge** | Borrow ideas only | No usable .NET binding, never trims history, no move or tree type. |
| **LiveStore** | Borrow ideas only | Closest design to Harmony, but TypeScript only and in-memory. |
| **Ditto** | No | Closed source, self-hosting is quote-priced, deleted-item markers expire after 7 days on devices, no history. |
| **Couchbase Lite + Sync Gateway** | No | Whole-document merge with no common ancestor, 3-day purge of deleted-item markers, unclear licence for shipping in a free app. |
| any-sync, p2panda, m-ld, Fluid SharedTree, Dexie Cloud, Autobase, CoMapeo | Design references | Not usable from .NET. CoMapeo (Awana Digital) has nearly our mission and problems and is worth a conversation. |

Details: Loro and Automerge, DoltLite, PowerSync and LiveStore, SQLite Sync, second tier.

## The baseline: keep Harmony

From appendix/keep-harmony.md, estimated by reading the code and last year's PRs:

- **Must-haves fixed in place: 5 to 8 developer-months.** Convergence test harness, sync cursor that cannot strand commits, apply that never throws, indexed references, lossless data across versions, a command to rebuild projected tables.
- **Everything wished for: 18 to 28 developer-months** (adds truncation, entry merge, drafts and review, media, server-side state).
- **Upkeep: 0.35 to 0.6 FTE over the last year** (low confidence), expected to fall to 0.25 to 0.4 after the must-haves.
- **Not inherent to the design:** the FK breakage, slow cascading deletes, wedged projects, drifting search data and stranded commits come from two removable choices: projection owned by the library (with FKs and cascades), and timestamps as sync heads.
- **Inherent:** late commits rewind replicas, history must be kept wherever a late commit can land (so truncation and full history pull against each other), apply code must behave the same on every app version forever, and client clocks decide the winner.

Every replacement path was estimated at 5 to 9 months too, plus migration of live projects and devices that return months later with old-format commits. So replacing buys nothing on cost unless the new engine also removes upkeep, and only Loro might.

## Techniques to borrow

| Harmony problem | Technique | Seen in |
|---|---|---|
| Stranded commits, full-history resends | Per-client sequence numbers as the sync cursor; client-id collision check at first push | cr-sqlite, Loro, LiveStore |
| History truncation with offline clients | Server-signed "final up to here" checkpoint; squash below it into a baseline; re-baseline clients that are too far behind | Autobase, any-sync, Loro shallow snapshots |
| Entry merge, including senses added to the merged-away entry later | Changes that carry a condition checked at apply time ("all senses of A", "only if B exists") | Dexie Cloud, Fluid SharedTree |
| Wedged projects, dangling references, hierarchy loops | Apply never throws: failures become recorded no-ops in a violations table, followed by a repair pass by one designated peer | Dolt, Fluid |
| FK and cascade bugs, drifting search data | Projected tables as a disposable cache the app owns and can rebuild; integrity checked at read time | LiveStore, DoltLite, CoMapeo |
| Slow deletes at 100k+ objects | Indexed reference table in place of scanning snapshot JSON | cr-sqlite's per-column metadata |
| Long rewinds on late commits | Server-assigned order, with clients rebasing only unconfirmed commits | LiveStore, Zero |
| Drafts and review | Fork, merge and rebase branches | Fluid SharedTree, Patchwork, DoltLite |

## Decisions that change the answer

These matter more than any tool choice. Each one, if answered differently from today's assumption, reopens a candidate.

1. **Is device-to-device sync required to converge without the server?** If not, PowerSync and Jazz 2 come back, and truncation gets much cheaper.
2. **May the server apply changes, or must it stay a relay?** A server that applies changes makes entry merge, review, truncation and a live API easier.
3. **Is full history on every device a user requirement, or is a server-side audit log enough?** The team has not settled this. This sets the cost of truncation and decides whether compacting engines qualify.
4. **How urgent is truncation?** Nobody has measured commit counts per project. A read-only count on the server's commit table would say.

## Suggested next steps

1. Settle decisions 1 to 3 with the team.
2. Measure commit counts and database sizes per project (needs permission for a read-only production query).
3. If a real alternative is wanted: the Loro spike (4 days, synthetic data). Day 1 desktop size, memory and rebuild time at 50k entries and 300k edits. Day 2 Android and iOS Release builds on real phones. Day 3 the hard cases under random sync order. Day 4 a version-vector relay with duplicated, missing and reordered updates. Stop if cold open exceeds 2 s on a phone, peak memory exceeds about 300 MB, a full rebuild exceeds 60 s, or the iOS binding fix takes more than a day.
4. Otherwise start on the Harmony must-haves, beginning with the convergence test harness and the sync cursor.
5. Talk to the CoMapeo team.
6. Recheck DoltLite (mobile packages, truncation, production users) and Jazz 2 (peer mode at GA) in late 2027.

## Limits of this research

- Desk research only. Performance, memory and platform claims about candidates are from their docs and source, not from running them.
- Effort estimates are rough and unverified.
- Facts newer than mid-2026 (DoltLite, Jazz 2 beta, SQLite Sync 1.x, PowerSync .NET 1.0) come from the agents' web research and were not cross-checked a second time.
