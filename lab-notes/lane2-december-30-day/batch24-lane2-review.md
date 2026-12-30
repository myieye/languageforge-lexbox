# Independent reading of claude/lab-batch24-lane2 (from d925d69c8)

## My risk list, before reading the author's notes or descriptions
1. The control for "meanings of two words" adds the info to the target by hand before the move; LibLCM's own move picks equal info itself. The exception may only hide an artefact of that control, or a fault.
2. The whole comparison is skipped when empty info meets a chosen part of speech; anything could be wrong there.
3. Words held without a meaning during the move: get info of another word, lose info, keep their meaning emptied after an exception.
4. Plain move (#243): info named only by words, or by words with a third meaning, goes when LibLCM deletes it. Info with another stratum or features merged away.
5. Undo of a failed merge, subsenses that move along, homographs, two merges in one sync.
6. Migrations: order, snapshot equal to the model, both upgrade paths; model version numbers used twice; a type listed in none.
7. Sharing links: on by default in some configuration, reachable API while off, a database column that others need.
8. List by gloss with a custom field filter: two copies of the filter code that differ.
9. A plugin's waiting request that never ends, or is approved for another entry.
10. #308's own rule for a moved or deleted meaning with subsenses against FieldWorks' behaviour.

## Found and done
1. Combining meanings of two words
   - Author's exception 1 (equal info that nothing used): came from the control. It used SensesOS.Add, after which LibLCM leaves the info in the old word; with Insert LibLCM takes equal info itself.
     So "unlike in FieldWorks" was wrong. The exception also hid a real kind of bug: with MergeIntoEqualMsa switched off, only that case fails.
   - Exception 2 (empty info where a part of speech was chosen): harmless. The control now makes the same choice first, and every case is compared, also those where the source's part of speech is chosen.
   - One exact difference stays: unused info with another stratum (LibLCM loses the stratum, we keep both).
   - The new fix itself was wrong: words held without their meaning got no form of the new word and kept info of the old one (16 kinds of cases in the table). Taken out; #243 does it in the move now.
2. Plain moves: table of 1,960 cases, LibLCM as control. Two losses, both LibLCM's own too, neither in our merges:
   a. info that only words name goes when one of them has the meaning that moves
   b. the same when such a word uses a form of a variant and the meaning has no info
   Fixed on #243 (d6835e216, b2bc541f0). Only on #243, not with #292: unused info of the new word with another stratum goes.
   Not fixed, same mechanism: changing the part of speech of a meaning whose words have other info than it (SetPartOfSpeech, LibLCM's setter). From reading.
3. Migrations. FwLite: databases made by develop (a4187395b) and lab-batch23-b, with and without later edits, opened with the lab branch: same entries, schema equal to a new project's,
   search index refilled with custom texts, two copies synced, equal after a full rebuild. No pending model changes. Model versions 0 to 8, in order.
   Lane 3's default view (#334) was promised number 8, which subsenses have: it must take 9.
   Server: fails when several pods start together with two new migrations (CI found it: SeveralPodsCanMigrateTogether). EF locks each migration only. Draft #344 on #266: one lock for all.
   Sharing links: off, no configuration file or deployment names them; every endpoint answers 404 and the page shows nothing.
4. Other [combined] commits: read. The plugin fix's test fails without it. CreateProjectDialog went on purpose (#331).
   The sync dot's test still expected "No server configured" (WebKit in CI, fails in every browser): fixed.
5. Whole-project check: the new result is right. FieldWorks' file has the subsenses directly under the word after the sync, so FwLite's parent is empty.
Sync checks in CI: 2 replays with SetSenseParentChange x3 and x10, also on lab-batch23-b. Exactly the senses whose owner was already known to be wrong. Added to the known failures.

## End state
Lab head 6ea9c3694, pushed. CI started once: Fork FwLite 52684763283, Fork API 52684766045. The worktree b24l2 still has the old head.
Old runs for d925d69c8 are finished: FwLite red in the dot's test (Chromium, WebKit) and the two replays; API red in SeveralPodsCanMigrateTogether. No random failures.
Whole-project check: 01 both tests green, pushed on claude/lab-whole-project-check with the lab branch merged in (its head before #344's last test change and that merge).
Run locally: FwData tests of info, moves, merges (376), sync tests of merges and moves (332), 7 whole-project tests, 126 Chromium tests, the index migration on Postgres 16, upgrade test (not committed).
Planted: 8 bugs in moves and merges, 2 in the list by gloss, the plugin fix and the server lock undone. All noticed.
Not run: whole suites, WebKit, the two replays with their new line, FieldWorks itself, old apps syncing with new ones over a server, a cluster.
