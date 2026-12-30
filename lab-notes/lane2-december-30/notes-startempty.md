# Start a dictionary without FieldWorks (private notes, never paste into the fork)

## Verdict (Dec 30, 00:20 UTC)
- **Starting an empty dictionary on this device: safe, build it.** Upload stays developers only.
- **Upload to Lexbox: stop.** FwHeadless has no answer for a project whose words came first. It needs a decision by a person, below.

## Is it wanted?
For: R99 (two people, sharing), R102 (one interviewee, first start), the vision (a trained steward isn't always there, so starting should be easy).
Against or open:
- Upstream issue 1041 (open since 2024): one team member strongly prefers creating the project ON LEXBOX FIRST, because that settles the important questions (language, code, who) early. Nobody decided it either way. T.md says nothing on it.
- The code says why it's dev only: "Dev-only feature for now", purpose preselected as Software Developer, which only admins may choose.
- So: no "decided against", but the upload has one documented objection and no decision. A local start doesn't close either road.

## End to end today (develop)
- Template: LcmCrdt/Templates/blank-project-template.json, made from a blank FieldWorks project. 5 parts of speech, 1,792 semantic domains, 19 morph types, 7 complex form types, 1 publication (Main Dictionary), all with FieldWorks' own ids. English analysis writing system. Variant types only on claude/everything.
- Writing systems: any valid tag; name = the code. The code can't be changed afterwards, so the choice at the start matters.
- Project id: a new guid, kept on upload. Code: name + language, made in the dialog.
- Creating on Lexbox: website only (/project/create with id, code, name in the address). Needs a verified email address. Who has managed a project gets it at once as Manager, everybody else asks and an admin approves. So a newcomer (exactly R102) waits for a person.
- After an upload the project page says "Using FieldWorks Lite" and still offers the steps to send a FieldWorks project for the first time.

## FwHeadless with words but no FieldWorks repository
Read in SyncWorker (SyncHostedService.cs):
1. Empty repository: the Clone fails or finds no file; nothing is written. Every press on Sync fails with an error.
2. Somebody later sends ANY FieldWorks project to that code (the project page invites them to): SetupCrdtProject throws "Project already exists, not sure why it's not on the server" (its todo: "determine what to do in this case, maybe we just download the project?"). Nothing is lost, but the two halves never meet and every sync fails, for good.
3. initFwDataProject (admin only) always makes a NEW Lexbox project; it can't fill an existing one.

Tried with real liblcm, two real CRDT databases and the real sync code (/tmp/run/se-experiment.cs, log /tmp/run/se-exp.log). If that exception were taken away:
| How the server starts | After the 2nd sync |
| --- | --- |
| Import FieldWorks into an empty database, then fetch the Lite words (what the code would do now) | Both words on both sides. No duplicate parts of speech, domains, types, publications or writing systems |
| Fetch the Lite words first, then import (what the todo suggests) | **EVERY word from FW Lite is deleted, on the devices too.** The snapshot has them, FieldWorks doesn't, so they look deleted in FieldWorks |
| First way, but an unrelated FieldWorks project in another language | Mixed for good, without a question |

So it can get a FieldWorks file later without loss or duplicates, but only in the first order, and nothing checks that it is the right project.

## What would settle it (for a person)
1. May a dictionary start on a device and go to Lexbox later, or must it start on Lexbox (upstream issue 1041)?
2. Who may do that without an admin, and with what purpose and role?
3. FieldWorks later: a) never, and the page then must not offer the first Send/Receive; b) Lexbox makes the FieldWorks project itself from the template (initFwDataProject for an existing project), which is the safest, as nobody can send a wrong one; c) people send their own, after a question.
Advice: b, right at the upload. Then every Lexbox project keeps having both halves, and the usual sync applies from day one.
Tests it needs: the table above as real tests in the order of SyncWorker; a kill between import and snapshot; two people sending at the same time; a wrong project sent; pictures and recordings; a project code that is taken; an upload cut off halfway.

## Risks of the local start, with a test each
| Risk | Test |
| --- | --- |
| Wrong language code, can't be changed | Picker by name, with the code explained; backend test for search; UI test |
| People think it is online or backed up | Text in the dialog and docs; UI test |
| Name in a non-Latin script gives an empty or taken code (the code is also the file name) | Test for codes |
| Two dictionaries with the same name | Test |
| Data not fit for a later upload | ids equal the template's: existing CreateFromTemplateMatchesTemplateFilePlusRequestedVernacular; experiment above |
| Offline | Language list from the package, no network |

## Built (Dec 30, 00:42 UTC), commit a2a5cdd20, base develop
Beta flag new-dictionary. Files: viewer/home/new-dictionary/*, FwLiteShared/Projects/LanguageCatalog.cs, CrdtProjectsService.UnusedProjectCode, ProjectTemplate. Replaces CreateProjectDialog.svelte.
- Why beta: outside it there is no way to get a copy off the device (folder sync is beta too, computers only). Drop the flag when folder sync or the upload is released.
- LanguageCatalog avoids the Sldr on purpose: it needs Mono.Unix locks, which the Android app excludes, and FwData initializes it itself.
- #218 (home screen) and claude/everything conflict in HomeView.svelte: use a HomeRow there for "New dictionary", with a FlagContent around it, instead of the DevContent row.
- Left out: script variants (e.g. a language in a second script), changing the language later, audio, editing the template's English names.
- Next: a review by another agent, an Android try, about five newcomers.
- Test tools: /tmp/claude-0/-home-user/8fc0ee6e-c785-5d6a-b11a-c3b116e9f7d1/scratchpad/se/web.sh, t1-t3.mjs; /tmp/run/se-sb.sh for Storybook (needs a vitest.local.config.ts with executablePath /opt/pw-browsers/chromium).
