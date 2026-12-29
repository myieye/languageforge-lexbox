# The reviewed mark: design (stage 1)

A person marks a word as checked. The mark says which changes to the word that person had. If the word has any other change, now or after a later sync, it needs checking again.

## Stored format

One record per word beside the entry, like a comment thread, and one new change type.

Marked:

```json
{"$type":"SetReviewMarkChange","EntryId":"11111111-2222-3333-4444-555555555555","Seen":["aaaaaaaa-0000-0000-0000-000000000001"],"EntityId":"0515230a-911e-586e-16e8-152a8597f83d"}
```

Mark taken away:

```json
{"$type":"SetReviewMarkChange","EntryId":"11111111-2222-3333-4444-555555555555","Seen":null,"EntityId":"0515230a-911e-586e-16e8-152a8597f83d"}
```

- `Seen`: the ids of the commits that changed this word and that the reviewer's device had when the word was loaded on the screen.
- `EntityId`: the first 16 bytes of SHA-256 of `reviewed/<entry id, lower case with dashes>`. The same on every device, so two reviewers write one record. Harmony needs an id that no other object has, so it can't be the entry's own id.
- Who and when come from the commit, as Harmony stores them anyway.
- The change creates the record or edits it. The later one wins. The record is never deleted.

**Permanent:** the type name, the three fields, how the id is made, and "the later one wins". **Not permanent:** which kinds of changes count, the table, the filter, the screens.

The table `ReviewMark` (`EntryId`, `Seen`, `ReviewedAt`, `AuthorId`, `AuthorName`) is rebuilt from the changes.

## When does a word need checking?

1. No mark, or `Seen` is null: not reviewed.
2. A commit changed the word and isn't in `Seen`: changed since. The app can list exactly these changes, with who and when.
3. Otherwise: reviewed.

**What counts as a change to the word:** a stored change to the entry, its senses, examples and components, deleted ones included; a sense or example moved in or out; a merge into it or its undo. **What doesn't:** comments, a change that only sets the homograph number, being a component of another word.

This rule is only code that reads. It can change later without touching stored marks, as long as it gets narrower. So when marking, store the wide list (also homograph numbers and links from other words) and judge by the narrow one. A rule that gets wider must skip changes written before it.

A commit this app can't read (from a newer app) is not put into `Seen`, because the reviewer didn't see it. That app doesn't hold it against the mark either. After an update the word needs checking.

## What the reviewer had seen: four ways compared

Tested on the prototype, each situation again after a full replay. "Wrong" answers in bold.

| Situation | Should say | Hash of the word | Latest commit | Newest per device (Harmony's sync heads) | All commit ids |
| --- | --- | --- | --- | --- | --- |
| Nothing; a comment | reviewed | reviewed | reviewed | reviewed | reviewed |
| Later edit; sense deleted; sense moved away | changed | changed | changed | changed | changed |
| Offline edit, older than the newest one seen | changed | changed | **reviewed** | changed | changed |
| The same, but it loses against the text seen | changed | **reviewed** | **reviewed** | changed | changed |
| An earlier commit of a known device arrives later | changed | changed | **reviewed** | **reviewed** | changed |
| Part of speech renamed | reviewed | **changed** | reviewed | reviewed | reviewed |
| Homograph number changes | reviewed | **changed** | reviewed | reviewed | reviewed |
| Sense edited in the word it was moved to | reviewed | reviewed | reviewed | reviewed | reviewed |
| Deleted and restored | changed | **reviewed** | changed | changed | changed |
| Changed and changed back | reviewed | reviewed | **changed** | **changed** | **changed** |
| Part of speech deleted | changed | changed | **reviewed** | **reviewed** | **reviewed** |

**Chosen: all commit ids.** It never misses an edit to the word. Of its two wrong answers, one only asks for a second look; the other is under "Known limits".

- **Hash:** each app version would have to compute the same hash for ever. One new field changes it for every word, and two app versions side by side would never agree (from the code, not run). It can't say what changed. Leaving out names and numbers would cure two rows, and those exceptions would then be permanent.
- **Latest commit:** misses the late offline edit, which is the one case that was asked for.
- **Newest per device:** smaller for words with many edits, but Harmony had to learn to repair gaps in a device's commits, so gaps happen, and then an unseen edit counts as seen.
- **A count of changes** (not built): a change of the counting rule would break every old mark.
- **The whole project's sync state** (not built): right, but about 50 bytes per device that ever wrote, in every mark.

## A typed record, not the generic one of #205

The generic record would store `{"SubjectId", "Kind": "reviewed", "Key": null, "Value": "…"}`. Its advantage was that a new kind needs no model version. The storage tests in #211 show that suggestions can't use that: they need one record per device, and an approval that is final, so "the later one wins" is wrong for them. They need change types of their own anyway. So the generic record would only add a text field with JSON inside. What #205 proved is kept: a record beside the entry, an id made from its subject, not deleted with it, one change that creates or edits.

**Room for approval later:** a suggestion becomes its own record that points at the entry. Approving it is an ordinary edit, and the approver's app writes a mark in the same commit. Nothing here needs to change. Should one mark per person be wanted, the same change type can write several records per word, so readers must accept more than one ("one of them covers everything") and `EntryId` gets no unique index.

**Per word only:** yes. The list, the button and the request are about words. A mark per sense would need its own answer to moves and merges.

## What happens when

| Case | Result | How known |
| --- | --- | --- |
| Two reviewers offline, both saw the same | One mark, reviewed | Tested, both sync orders |
| Two reviewers offline, each saw another edit | One mark, "changed since": nobody saw both | Tested |
| Two reviewers offline, the later one saw less | "Changed since", though the other saw all. One extra look | From the rule |
| Mark and unmark offline | The later wins | Tested |
| Word deleted, marked offline, restored | The mark is back, "changed since" | Tested |
| Merge, and undo | Both words "changed since". A late edit to the merged word's sense counts for the word that stays | Tested on #288, both orders |
| FieldWorks sync, nothing changed there | Still reviewed, also after an edit in Lite went there and back | Tested with a real FieldWorks project |
| FieldWorks edits the word | Changed since | Tested, the same way |
| FieldWorks renumbers homographs | Still reviewed | Tested, the same way |
| Replay, rebuild | No commit changes, so no answer changes | Tested |
| App without the mark | Keeps the change unread, edits go on, passes it on | Tested |
| Older app with the mark, newer field in it | Keeps the field and passes it on | Tested |
| FwHeadless | Never compares or sends marks. It must be updated before the apps, as for every new type: with #267 it stops at types it doesn't know | Sync tested, order read in the code |
| Fields hidden in the reviewer's view | A change to them counts, and the list of changes names them | From the rule |

## Speed, 20,000 words, all marked

Generated project, one sense per word, 2,500 extra edits on 500 words, one run each on this shared machine.

| Step | Time |
| --- | --- |
| Find all words changed since their mark | 0.5 s |
| Mark one word | 12 ms |
| Mark all, 100 per commit | 3.8 s |
| Load all words, as a hash would need, without hashing | 1.0 s |
| Changes of one word | 0.36 s, too slow. The query works out all words first |
| Database | 58.9 MB, with marks 84.7 MB: about 1.3 KB per mark |

For stage 2: a query for one word that starts at that word, an index on `ChangeEntities.EntityId` if a measurement shows it helps, and the 0.5 s result kept until the data changes instead of asked for every page. No phone was measured.

## Risks, for the critic

1. **Many marks go stale at once** when FieldWorks fills a field that is new to Lite, such as custom fields, in every word. The rule can ignore such changes later, but somebody has to decide it before that release.
2. **`Seen` must come from the moment the word was loaded,** not from the click. Otherwise an edit that syncs in between counts as seen. The API must hand it out with the word and take it back unread.
3. **Commit ids must stay.** If Harmony ever joins old commits into one, all marks go stale (safe, but annoying).
4. **A word with hundreds of edits** stores 39 bytes for each, again at every marking.
5. **A project created anew from FieldWorks** has no marks, because it has no old commits.
6. **The rule reads change types by name in SQL.** A new type that moves things between words must be added to it. Needs a test that fails for an unlisted type.
7. **Old senses of a word:** the move rule looks at all former words, so a second move also counts for the first word. One extra look.
8. **Clock:** a device with a wrong clock can make an old mark or unmark win for good. The same as for every edit today. `Seen` itself doesn't use clocks.
9. **Rights:** the server doesn't check who may mark. Commenters and viewers are held back by the app, as for edits.

**Known limits:** deleting a part of speech, publication or semantic domain empties it in the word without a change to the word, so the mark stays.

## Where it goes

- **Storage, API and filter:** a branch on claude/keep-unreadable-changes (#267, which contains #257). It takes model version 4 there, in one constant, `ReviewedMarkModelVersion`. On #149 that is 7. No rebuild is needed.
- **Screens:** a second branch on it, with claude/list-state (#162) merged in, because design 1 needs its named filters and "next word".
- **Clashes, small:** `LcmCrdtKernel.cs` (version block) and the migration snapshot with #281 to #293, #202/#203/#222/#303 and #219/#233 (tried with git for #288, #222, #233 and #149); `ChangeType.ts` with #281 to #293.
- **Clashes in the screens:** `BrowseView`, `EntryRow`, `EntryView`, `EntryMenu` and the demo API with #162, #301, #298, #285, #302, #303 and #182.

## Prototype

Branch claude/lab-reviewed-mark, never to be merged: `WhatWasSeenTests`, `ReviewMarkTests`, `LabTouches` (the rule in SQL), `LabReviewMarkSyncTests`. It takes a throwaway model version. The wide list and the handling of unreadable commits are designed, not built. The merge test and its rule are on claude/lab-reviewed-mark-on-merge, which is this branch merged with #288.
