# tryout30-lane2 (start 01:45). Worktree /root/wt/tryout30, run dir /tmp/t30, scripts Tryout/scripts/t30 (repl.mjs driven by p.sh)

A manager 5940, B editor 5941 (desktop), C speaker 5942 (phone); vite 5945, postgres 5949, server stand-in 5948 (now with file uploads), repl 5947
New against earlier tryouts: real uploads/downloads of pictures and recordings through the stand-in, offline switch (/tmp/t30/offline-C)

## Ledger

Mon C: pwani (rec, ar, by mama asha, beach, photo phone.jpg caption 'pwani picha') online; offline: bahari (rec, by baba juma, sea, photo.png 'bahari picha'), samaki2 (rec, fish: duplicate)
Mon B: mto citation+gloss 'river, stream'; kisu def+elder; upepo note 'ask about storm'; dhoruba (new). Mon FW: kisu note, upepo->upepo mkali, mvua sense shower, jicho def. Evening: all four equal.
Tue A: pwani reviewed. B: samaki2 merged into samaki1, meanings joined. C offline: samaki2 photo2.png 'samaki picha', by bibi mwana, fr poisson, example 'samaki anaogelea'+rec; pwani fr plage; bahari ar البحر, definition none; new word 'wimbi' (rec only, no text!). FW: pwani gloss coast, samaki note, bahari sense ocean + tip.
Tue evening: four equal. Known limit hit (tracker 731): 'bibi mwana' (C) and the FW note, both on merged-away samaki2, gone on all sides.
Wed plan: C offline Add words + edits bahari; B deletes bahari, replaces a picture; FW renames field Spoken by->Speaker, adds sense field Region; A changes view

## Findings

F1 (#309): adding or replacing a picture yourself says "This word changed while it was open. Look at it again." (text edits don't). PicturesEditor saves past OpenWordReview.saving.
F2 (merge PRs): the green "Merged ... Undo" message never goes away (timeout infinite), stays over buttons like Add example until closed by its x, also on other words.
Wed: A nothing yet; B: bahari deleted, pwani picture replaced by photo.png, kisu fr couteau, mlima picture photo2.png; C offline: Add words: card photo+rec -> mawimbi/waves; rec -> mvua(2)/rain; bahari by 'baba juma wa pwani', fr mer, example 'bahari ni kubwa'
B njira example 'njira ndefu', meaning 'way of life'. Wed evening: equal; bahari deleted, C sees it with own late edits and Restore. FW: field renamed Speaker, Region added, pwani note.
Thu: C (offline) + A both restore bahari; A gloss ocean->open sea; A view: + Region; B fills Region by filter; FW merges mvua2 into mvua
F3 (develop, change-summary.ts "Assume audio"): Activity says "Added/Uploaded audio recording" for a photo. The change has metadata.mimeType. Small: own PR on develop.
Thu B: filter Region empty + Next through 6 words, filled 'coast<i><m>': good. A: view renamed 'Speakers (phone)' + Region.
Thu/Fri: bahari restored on two devices at once: one word, all late edits there. B undid own picture replacement; C replaced pwani audio offline (earlier), B removed it (later): none, last one wins. A marked 5 reviewed with the to-review list: good. C photo on mlima meaning offline, B deleted that meaning: gone everywhere; equal.
F4 (develop?): history/activity "Created entry" shows the word in the alphabetically first writing system (Arabic) instead of the project's first.
F5 (history, #302/#380, needs building): a deleted meaning (or example) can't be brought back: the word's history doesn't mention it, "See history of meanings..." lists only living ones (missing altogether if none left), and Activity > Delete sense has no Restore (only Edit entry). faq.md says meanings "have to be restored on their own". Seen: mlima, meaning with 2 photos.
F6 (minor, #309): Activity "Marked as reviewed" names no word for a word that has only a recording.
Sat plan: C offline comments on bahari + its meaning; B merges bahari into maji, undoes after a FW sync; A reviewed bahari before; FW deletes field Region while B filters by it and C types in it

- 02:13 ChangeSerializationTests' random data fault (run 52855167055) is owned by the helper 'unexplained' (/tmp/run/notes/unexplained.md); please don't work on it.
  Sat: comment kept, merge maji->bahari synced to FW, undone on B while C edits meanings offline and FW renames/nests them: everything back in the right word, equal. Field Region deleted in FW while C typed: C told with both texts.
  F3 fixed: claude/activity-pictures-by-name from develop (PR to open). F1 fixed in /root/wt/t30-309 (#309), Playwright red/green running 02:20

## ChangeSerializationTests on #396 (52855167055)

Not two tests at once, not product code: Soenneker.Utils.AutoBogus 4.0.991 keeps its generators in a dictionary whose key is only Type.GetHashCode() (GeneratorService._cachedGenerators, CachedType.CacheKey; decompiled). Type hash codes are random 26-bit numbers per process; when two types get the same, the second one gets the first one's generator: "Unable to cast CreateRemoteResourcePendingUploadChange to RichSpan", then every test of the class with that Faker in that process. Chance with ~150 types about 1 in 6,000 runs. A faker per type only lowers it (~5x). Real fix is in the package (key by Type); rerun when seen.
F3: PR #404
F1 fixed: b4518975c on #309 (push pending full review+pictures run), merged into lab (efd270c15), checked in the app with add, replace caption, delete, mark.
Now: failing uploads / phone tasks
Real picture-editor tests caught a fault of my F1 fix (a meaning without a pictures list): fixed, rerunning.
Upload refused by server (503): words sync, B sees a crossed-out cloud and "File not found" on play; after the next sync of C the file is there. F7 (text, small): "File not found" while the recording is only still on a colleague's phone.
F8 (#167 family, not touched): recording task for example sentences, word with many meanings, 390x800: after Next the focus jumps into the Translation field (not the recording), and the marked sentence in the preview is scrolled out of sight, so the speaker can't see which sentence to record. Opening the word anew shows the mark, but then "Add audio" is below the fold.
Tasks: recordings for 2 sentences; dhoruba deleted by B meanwhile. equal, media ok.
CI: #404 Fork FwLite 52885631660, Fork UI 52885631586; dispatched Fork FwLite on #309 and the lab (ids below). F4 also seen: LinqToDB "Mapper has switched to slow mode, String to Byte[]" once in A's log when Activity opened (result right).
findall.mjs: each of 36 words found by each of its texts, 170 searches on 3 devices.
Editor: renaming a headword moves the word in the list, Previous/position follow; filter after rename fine; search 145 ms.
Lab browser tests review+sense-pictures+activity: rerunning (first run cut by my own time limit at 74 of 85)
CI dispatched: Fork FwLite #309 52887948833, lab 52887951138
Lab: review + sense-pictures + activity browser tests 85/85 (chromium). #309: review + sense-pictures 55/55, before its last tiny commit's hook only. Stopped 02:50. Worktrees left: /root/wt/tryout30, /root/wt/t30-309 (removable). World with all data: /tmp/t30/T/worlds/week.
Not tried: real server/login/roles, real phone, WebKit, FieldWorks itself, big project, repeated random runs with files.
