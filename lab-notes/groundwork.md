# Groundwork release: rollout page

State of January 1, 2027. Nothing here is merged. `claude/lab-groundwork-together` is the release in one piece. [What it holds](groundwork/contents.md), [what was tested](groundwork/README.md).

It prepares every project, once, for new kinds of changes, and closes several ways to lose data in the sync with FieldWorks. *FwHeadless* is the server program that does that sync. *Harmony* is the library that stores the changes.

## The order
*A default from the review, not a decision by Tim.* Production and the apps are from December 1. So release in two rounds:

1. **Today's develop as it is: the apps first, the server about a week later.** #3247 asks for that. Once a text is cleared in a writing system whose code ends in a digit (`es-419`), older apps can't sync that project any more, in either direction.
2. **Then this release: the server first, the apps a few days later.** For this release the other order works too. From the next one on, the server must always come first.

Merge nothing from this page before both halves of round 1 are out: the release pipeline always takes develop's newest commit. Round 1 also gives the server a version to go back to. **If it has to be one release, the apps go first.**

## Before round 2: bring the code over
1. **Harmony's** fork pull requests to sillsdev/harmony, in this order: 13 (c9671ea), 14 (d5ff1be), 15 (a2748b9), 16 (f2320eb, it contains 4), 2 (a249534), 9 (804c86c), and of 7 only the commit 2b8541e. On 836c9ac nothing conflicts in this order, and the result is exactly the copy in `backend/harmony`. Each merge publishes a package `0.2.1-rc.<number>`.
2. **Lexbox** as one patch, not as single pull requests. Merged one by one they give other code than what was tested, without a conflict:
   `git diff --binary a4187395b claude/lab-groundwork-together -- . ':!backend/harmony' ':!lab-notes' > release.patch`, then `git apply --3way release.patch`
3. Put the last Harmony number into `backend/Directory.Packages.props`, in three lines. Let CI run.

## On the day
*The commands are for Tim. Agents don't touch the cluster.* Use bash, in the folder `lab-notes/groundwork`. First (the part with MSYS is for Git Bash on Windows, which changes paths otherwise):
`export MSYS_NO_PATHCONV=1; K() { kubectl --context aws-prod -n languagedepot "$@"; }; P=/var/lib/fw-headless/projects`

"Release pipeline" releases the server and the apps together unless you untick a box. **Run it twice, one box each,** and not for two app releases on one day (UTC), because Macs skip the second.

**For the server, in both rounds:**
1. Start the pipeline. It deploys to staging and then waits for your approval. Sync a project on staging, and look at the tests: it asks for the approval even if they failed.
2. Do the checks below.
3. **Approve only while no project is syncing:**
   `K logs deploy/fw-headless -c fw-headless --since=1h | grep -E "About to execute sync request|Sync job result|Sync job failed"`
   If "About to execute sync request" comes last, a sync is running, so wait. (After a repair through `sync-harmony` only that line comes.)
4. FwHeadless's new log must start with "FwHeadless version:" and the new version. The pipeline doesn't check that.

**If a sync was cut off anyway:** the next one could undo what FieldWorks users have just sent, because the version before this release leaves no trace of where it was. In round 2, before that project syncs again, tell the new version to rebuild the project's file. Edits from FW Lite that weren't sent are written again by that sync:
`K exec deploy/fw-headless -c fw-headless -- touch "$P/<code>-<id>/fw/.hg/unfinished-send-receive"`
In round 1 nothing understands that file. Block the project until then: logged in to lexbox.org as an admin, in the browser's console: `fetch("/api/fw-lite/sync/block?projectCode=…&reason=…", {method: "POST"})`. In round 2 create the file, then do the same with `unblock`.

**To stop the apps:** mark the GitHub release as a pre-release, run `curl -X POST https://lexbox.org/api/fwlite-release/new-release`, and halt the beta release in the Play Console. Who has the version keeps it.

## Checks before approving the server
1. **Room:** keep three times the largest database free.
   `K exec deploy/fw-headless -c fw-headless -- sh -c 'df -h /var/lib/fw-headless; ls -lS /var/lib/fw-headless/projects/*/crdt.sqlite | head -3'`
2. **Backup,** while nothing is syncing. The nightly one doesn't have these folders, and FwHeadless can't make its databases again. Ask LTOps for a snapshot of the volume, or:
   `export KUBECTL_REMOTE_COMMAND_WEBSOCKETS=false; set -o pipefail; K exec -i deploy/fw-headless -c fw-headless -- python3.12 - < backup.py | gzip > fw-headless-$(date +%F).tar.gz`
   Then `gunzip -c fw-headless-$(date +%F).tar.gz | tar t | tail -1` **must say `BACKUP_IS_COMPLETE`.** Anything else: don't go on. Keep the file private.
3. **Only round 2, projects that this release will stop:**
   `K exec -i deploy/fw-headless -c fw-headless -- python3.12 - $P < unreadable.py`
   It lists dictionary records with text in a deleted custom field. To repair one, open *another* project in FieldWorks, choose Tools > Utilities, and run the tool that finds and fixes errors in a data file on this one. That removes the text, so ask for help first if it has to be kept. The script doesn't find rarer damage. For that, search FwHeadless's log for "Project contains a corrupted record".
4. **Only round 2, projects that could lose newer edits from FW Lite:**
   `K exec -i deploy/fw-headless -c fw-headless -- python3.12 - $P < behind.py`
   - "UNFINISHED MERGE": the last merges failed at the end, so the next complete sync writes FieldWorks' values over newer edits. Block the project before the update. `regenerate-snapshot` at the last commit before the old snapshot, with `preserveAllFieldWorksCommits=true`, should repair it. Nobody has tried that, so do it on a copy first. A merge dated in the future only means that a device's clock was ahead.
   - "RESET": block it too, until somebody has made sure that its repository isn't older than the last sync. Otherwise the sync deletes what is newer in FW Lite.
5. **The database,** read only, in a quiet hour: `K exec -i deploy/db -- sh -c 'psql -U postgres -d "$POSTGRES_DB"' < checks.sql`
   - Changes that this version doesn't know, for example from test builds. Such a project would stop syncing. The answer should be empty.
   - Projects with a writing system whose code ends in a digit: who has an app from before round 1 there must update.
   - Which versions wrote something in the last 30 days. FwHeadless is one of them.

## What users will notice
- **Mac, once, in round 1: sync before installing the new version.** It keeps projects in another folder and starts empty, so they must be downloaded again. Edits that weren't synced stay behind in `~/Library/Containers`. Say so in the release notes.
- **The first opening of a project takes longer, once.** With 21,000 words 34 seconds instead of 3, on a computer with 4 cores. Closing the app in between does no harm. The first sync with FieldWorks takes longer too.
- **Projects that were stuck sync again by themselves,** with the edits made meanwhile ([which faults](groundwork/contents.md)).
- Where #158 freed a project with a nameless type or domain, people with an older app can't save words that use it until they update. Nothing is lost.
- A writing system that is hidden in FieldWorks stays visible in FW Lite. One that is *deleted* in FieldWorks comes back there, without its texts, as today.
- **A project with a dictionary record that can't be read completely stops syncing,** with a message that names the record. Before, it lost data without a word. Edits in FW Lite stay on Lexbox until the repair.
- The Sync dialog says "Unknown" when Lexbox can't count what is new in FieldWorks.
- **Projects whose FieldWorks users keep linked files in another folder** (#436) get the links to their recordings and pictures back with the next sync, as far as the files are in the repository and FieldWorks still has the link. As long as the folder is somewhere else, files that are added in FieldWorks don't reach FW Lite, nor the other way round. To change that, choose the project's own `LinkedFiles` folder again in FieldWorks.
- **A word without a text no longer breaks the word list** (#437). Before, such a word as part of a complex form could keep the list and the sync of its project from being read until the app or the server was started again. Nothing has to be done for it.
- **A meaning that a FieldWorks file lists twice** no longer stops every sync. It is read once, and the file isn't changed. This was added after the rehearsal in kind, like #437. Deleting such a meaning in FW Lite, or a word that lists it, works too. Without that cure, such a deletion mostly saved a file that no later sync could read, and deleting the word that a meaning was moved out of also deleted the meaning in FieldWorks.

## What to watch in the first days
- **App errors in Mixpanel** (event `error`, property `message_template`):
  - "Failed to migrate database for project": the project **doesn't open**. Stop the rollout, unless `sqlite_error_code` is 13 (device full) or 5 (open in another program).
  - "Failed to reconcile model versions": the project opens with its old data, and the next start tries again. Stop only if it piles up without code 13.
- **FwHeadless opens every project within 24 hours,** also those that nobody syncs. So faults with opening show on the first day. Left out are blocked projects and those whose first sync never finished: they are migrated and rebuilt when they sync again.
- **FwHeadless's own log:** "can't be read completely" is a project to repair, but sync once more first, because too little memory can give the same message. "which this server can't read" means that somebody uses a newer app than the server. "media files vanished from the repository without being deleted in FieldWorks" is no fault: their links were kept (#436).
- **Failed syncs per day:** in Honeycomb, `SyncHostedService.ExecuteAsync` of `fw-headless` with an error, compared with the week before. Nobody is told about them.
- **Memory and disk,** at 27,000 words: up to 2.1 of its 2.4 GB. The first sync needs about 600 MB of disk for a moment, every later one 420 MB. If the disk is full, syncs fail. Make room and sync again, nothing has to be repaired.
- **Who still has an old app:** the event `fw_lite_sync` now has the version. "unknown" is older than this release. Release the next kind of change when few are left.
- **Don't restore an older backup of a project that uses FW Lite.** No version notices that, and the next sync deletes everything newer in FW Lite, for everybody.

## How to go back
On the server it's never free after the first day, because FwHeadless has then opened every project. On a device it's the first opening.

- **Server, to round 1's version: works.** It rebuilds each project once more. It can't finish what the new version has begun, so first sync the projects that this lists:
  `K exec deploy/fw-headless -c fw-headless -- find $P -mindepth 3 -maxdepth 4 '(' -path '*/pending_merge/state.json' -o -path '*/fw/.hg/unfinished-send-receive' ')'`
  Then look for projects that the new version was migrating when it was stopped:
  `K exec -i deploy/fw-headless -c fw-headless -- python3.12 - $P < locks.py`
  The old version never answers for such a project: starting a sync and asking for its state both hang, until the new version is back. Other projects go on syncing, and edits from FW Lite stay on Lexbox. Sync it with the new version, which removes the lock, and look again.
  Also repair the projects first that stopped with "can't be read completely": the old version syncs them and loses what it can't read. Then run the workflow "Deploy" from that version's tag `lexbox-v…`, with `version` = `v…`, `image` = `ghcr.io/sillsdev/lexbox-fw-headless`, `k8s-environment` = `production`, `deploy-domain` = `languagedepot.org`. Lexbox can stay new.
- **Server, to December 1: only with the backup** ("no such column: c.Hash"). Not tried with that version, only putting a folder back under this release. With the old version running and nobody syncing, rename the project's folder to `<code>-<id>.replaced`, put the one from the backup in its place, and restart the pod:
  `gunzip -c fw-headless-….tar.gz | K exec -i deploy/fw-headless -c fw-headless -- tar x -C /var/lib/fw-headless 'projects/<code>-<id>'` **Don't delete the old folder:** pictures and recordings that weren't sent are only there. Lexbox still has every edit, but the next sync can put an older text from FieldWorks over a newer one. The older the backup, the more.
- **Apps: don't go back, release a repaired version.** December 1's app opens the project and shows every word but can't save or sync, and the text stays in the field as if it were saved. Tell people not to start an old copy and not to uninstall, which deletes what isn't synced.
- **After a later release with new kinds of changes, never go back to before this one.** FwHeadless would delete in FieldWorks what it can't read.

## Not tested
Phones, Windows and Mac; FieldWorks itself opening the result; a power cut; December 1's app or server on the other side of a sync, or a backup under it; the release pipeline and the workflow "Deploy"; large projects on the deployed service. The update, going back and updating again were tried with the real Lexbox, FwHeadless and Mercurial in a throwaway cluster, from develop, on four copies of the public project Sena-3 ([what was done](groundwork/README.md)). The page's commands for FwHeadless and the database ran there too, those with a browser didn't. The scripts also ran on made-up projects and rows.
