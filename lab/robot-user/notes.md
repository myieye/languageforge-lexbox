# Runs of December 30, 2026, evening

On claude/everything 0937bfb64, later with claude/lab-batch28-lane3 (bd06f6973, then 7d7132ba7).

## Seeds

118 histories without a plant, 35 actions each, so about 4,130 actions. Chromium only.

| Profile | Seeds | Histories |
| --- | --- | --- |
| media | 20000 to 20016, 23000 to 23013, 28000 to 28009, and a few that were cut off | 47 |
| rough | 22000 to 22017, 24000 to 24005, 27000 to 27008 | 33 |
| wide | 21000 to 21004, 25000 to 25003, 26000 to 26008, 29000 to 29013, 31000 to 31005 | 38 |

The first ones to work in earnest were seeds 9001 to 9039 and 9100 to 9123, while the robot was still being repaired; they aren't counted.
By mistake, 23003 to 23013 and 28000 to 28009 ran on the same backend at the same time, so the faults of one also hit the other.

## Found in the app

1. **Typing on after "Add as new meaning" was lost** (9101, 9103, 9120). The dialog took more text while the meaning was being added, and
   closed without saving it. Fixed in #392, and in one version with #390 on claude/lab-batch28-lane3. develop doesn't have the button.

Nothing else. The case of a lost answer, somebody else's edit and a second try was done 15 times without a plant, and nothing was overwritten.

## Seen, and left alone

- What is typed while the dialog closes goes on in the word that opens: the last letters of a gloss landed in the word itself (22000). It took
  typing at the very moment of closing. Fixed later, see below.
- A text of the word itself, e.g. "Display as", that is typed after "Add as new meaning" was pressed is left out (23000). The dialog says so.
- A closed tab takes its drafts along, also the text of a save that is still under way (21000). Known limit.
- 23009: a second try after a lost answer didn't end within 6 s. Not seen again in 8 more tries; two robots shared the backend then.

## False alarms, all repaired

Text typed over in a merged word (501); two tasks one after the other (9030); a file of a picture in a new meaning (20000, 20010); a second comment
draft behind "Draft" (22001, 22009); a dialog that closed while another window was in front, or after the last action (23003, 25000, 26008, 27002);
an example deleted after a merge (29008); a page that wasn't in the project any more (29013); an edit by somebody else in a meaning that was
just being deleted (31000); Escape that didn't reach the recording dialog (23012).

## Plants

All 14 are noticed when the history does the action. Each was run for 2 to 4 histories, with `--only`: late, twice, draft, picture, caption, recording,
pos, domains, link, unlink (1 of 3), hiddenMeaning (2 of 3), hiddenWord, hiddenCaption (2 of 3), overwrite.
`link` wasn't noticed at first: the robot believed the app about which meaning it had linked. Now it compares.

# Runs of December 30, 2026, night

On claude/lab-batch28 (8e90d170f), from seed 43000 on with the focus fixes of claude/lab-batch29-lane3, from 43500, 45200 and 53000 on also with #400.
The backend was built once, at 8e90d170f; the small changes to the order of moved things that came later aren't in it.

## Seeds

202 histories without a plant, 35 actions each. Every run had a backend and data folder of its own, three at a time. The machine was overloaded for
most of the time, up to a load of 34 on 4 cores, which made everything slower than it is for people. 41000 to 43001, 44000, 44001, 51000 and 51001 used the older project,
without meanings below others.

| Profile | Seeds | Histories |
| --- | --- | --- |
| media | 44000 to 44001, 44100 to 44106, 44200 to 44205, 44300 to 44321 | 37 |
| moves | 51000 to 51001, 52000 to 52001, 53000 to 53004, 53100 to 53104, 53200 to 53211, 53300 to 53312 | 39 |
| rough | 42000 to 42012, 45000 to 45001, 45100 to 45118, 45200 to 45206, 45300 to 45305 | 47 |
| wide | 41000 to 41011, 43000 to 43001, 43100 to 43105, 43200 to 43202, 43300 to 43304, 43400 to 43411, 43500 to 43507, 43600 to 43604, 43700 to 43725 | 79 |

Of 41000 to 41059 only the first twelve count: then the run was stopped, and the rest found no backend.

## Found in the app

1. **The last letters typed while the new word dialog closes changed the word** (22000, from the evening). Now the word as a whole gets the focus, and Tab
   goes to its first field: #390, and for "Add as new meaning" #392. The action `typeOver` types across the closing; it did so 56 times, and nothing else was changed.
2. **A half-filled new meaning or example was gone when the window got narrow** (43406), if its word was only shown beside the list. #400.

## Seen, and left alone

- What is typed and never left before the tab closes was gone three times (41004, 43301, 43304), each time on the overloaded machine. In 12 tries
  one after the other it was always saved. It is sent while the tab closes, and that can be too late. Known limit, as for a save under way.
- 45106: text typed in a word that somebody else deleted was gone without a message. Not seen again in 3 tries, nor in a short history made for it, where
  the app named the text each time. In 45106 the word was also deleted, restored, and deleted again. Most likely explained on December 31:
  whether a missing word was merged or deleted decides what happens to text typed in it, and the app waits for that answer. In the history, one of the two
  windows never showed "This word was deleted" for the second deletion before the backend was killed, so it was probably still waiting; a call whose
  connection drops is never answered, and the reload dropped the text. `deleted-while-typing.orders.ts` (copy it to `frontend/viewer/tests/ui/` as a
  `.test.ts`) forces 240 orders of typing, saving, deleting, restoring, slow answers and leaving. Before the fix 14 of the 72 that were run lost the text,
  the order of 45106 among them; after it none of the 240. Fixed on #298 (0b0dbaa12, 202879f46).
- When the backend dies while the page is loading, the page stays empty until it is loaded again (52000). Nothing is lost.

## False alarms, all repaired

A caption that was saved (42009); a meaning that moved in a merge (43103); a text that was typed over, or deleted with its meaning, in a word that was
just added (53004, 53104, 43600); typing in the comment box while the last comment is sent, when it takes nothing (45204); what is still being saved in the
other project (51001, 43507); meanings below others, which can't be made through the API (51000); a word deleted twice (44205); a new word of which somebody else replaced every text (53207); Back that led into the other project, where the robot went on
typing (53309); a move that the app said it couldn't save (43724); buttons of "Meaning 1.1" taken for those of "Meaning 2".

## Plants

Eight new ones, all noticed: move, moveExample, subsense, variant, hiddenTask, hiddenAddWord, project, stray, each in at least one of 1 to 4 histories
made for it. At first subsense, variant, hiddenAddWord and project weren't: the histories didn't get there, and half-typed words weren't required to stay.
The 14 older plants weren't run again.

# Runs of December 31, 2026, early morning

On claude/lab-batch30-lane3 (fecb06f01), built once at d82fcaecc. Each history had a backend and data of its own, three at a time, 20 actions, the first ones 28 or 32.

## Seeds

| Profile | Seeds | Histories |
| --- | --- | --- |
| same | 71000 to 71089, 77001 to 77003, 77301 to 77303 | 96 |
| fw | 72012 to 72089, 72501 to 72514, 77101 to 77103, 77201 to 77203 | 98 |
| wide | 73000 to 73029 | 30 |
| rough | 74000 to 74027 | 28 |
| media | 75000 to 75017 | 18 |
| moves | 76000 to 76017 | 18 |

72000 to 72011 aren't counted: there the second person used the HTTP API. The robot was repaired while the runs went on; the last twelve ran with all repairs.
In `same` and `fw` the second person met the typed text 975 times.

## Found in the app

1. **An edit through the local web API at the same moment as one from a window breaks a FieldWorks project** (72001, 72006, 72012). liblcm takes one edit at a
   time. Afterwards edits are refused or never answered until the project is closed, some are gone although the API said OK, and the app can hang. Reading through the
   API saved the project too, so it was enough. Fixed on claude/local-api-in-save-order: the test hung before.
2. **In Browse, somebody else's text is overwritten without a word if it arrives after the field was left, or before the page shows it** (first seen in 61001, then in 121 of the histories). The same
   with two windows left shortly after each other. #185 and #399 name it as open. In a FieldWorks project there is no history to find the text in. Failing test, no fix:
   claude/overwritten-after-leaving. In tasks and "Add words", which use #399, it never happened.
3. **In a FieldWorks project an edit that was answered as saved can be gone if the app is killed right after** (72060, again on the first try). liblcm writes the file on
   another thread after the answer. Not fixed: waiting for the file would make each save as slow as writing the whole project. The robot now waits before it kills the app.

## Seen, and left alone

- When a task's save is refused, "Not saved yet: your last changes will be saved when the connection is back" appears for a moment before the right message.
- After a merge by somebody else the word says "Your last edit wasn't saved [...] copy it before you leave", without the text. Who presses Next word then, loses it (71069).

## False alarms, all repaired

A field that wasn't left, because the button wasn't there (71018, 71042, 72072); a second translation of an example (72000); an added word that somebody deleted, and that Enter
adds again (71081); a form that a merge keeps as an allomorph (72017); the page loaded again while a new meaning was being added (73018, 74000, 75017); the search text in a
new word (73002); a task whose text somebody wrote on (71054) or merged (72062); a window behind another one, which isn't drawn, so the focus came late (71010, 71019).
73028 wasn't looked into further: a part of speech chosen in a word that was just being deleted; the app said that the word was deleted.

## Plants

All 27 are noticed: the 14 oldest, the 8 of the last night and 5 new ones (blindSave, blindAddWords, silentRefusal, silentNote, silentDeleted), each in at least one of 3 to 5 histories
made for it. At first three weren't. `link`: the histories never linked a meaning from the side that it breaks. `hiddenAddWord`: the page has got a second way to a half-typed
word since, so the plant had become harmless. `blindAddWords`: the other change has to come exactly between reading and saving, and the word has to be corrected there.
In a FieldWorks project late, picture, recording, move, blindSave, silentNote and draft were run, and noticed.

# Runs of December 31, 2026, morning: a FieldWorks project and the local web API

On claude/lab-batch31-lane3. New: `--crowd` (`crowd.mjs`), three programs that use the HTTP API the whole time. Two change which dictionaries a word is in, one
reads all words. What was answered as OK has to be there at the end. In a FieldWorks project the second person also uses the HTTP API for two of three calls.
`ROBOT_BIN` starts another build of the backend.

| Profile | Seeds | Histories | Built at |
| --- | --- | --- | --- |
| fw | 82000 to 82039, without those that were cut off | 22 | before reading waited for edits (#409) |
| same | 83000 to 83019, the same | 10 | the same |
| fw | 84000 to 84031 | 32 | ca316e051 |
| same | 85000 to 85015 | 16 | ca316e051 |
| fw, only moving | 86000 to 86002, 86100 to 86105 | 9 | ca316e051 |

In the first four rows about 26,000 edits and 19,000 readings went through the API. None that was answered as OK was gone, and no project broke.
With the lock taken out of the same build, 80001 to 80004 broke and the run got stuck.

## The fault of 72001, and its fix

It was on develop too. Fixed by #408 (one edit at a time, inside FwDataMiniLcmBridge, so for windows, the API, saving and closing), #409 (reading waits for an edit)
and #410 (the API saves before it answers). They replace claude/local-api-in-save-order.

## Found in the app

1. Reading the words while another one is deleted broke off in the middle with an error (82023). Nothing was lost. #409.
2. "Overwritten after leaving", also with two windows: as in the last night, nothing new.
3. An example that was moved was back in its old place (84028): **the robot's mistake.** The log has every save with its text. The one after "Move Example 1" moved
   meaning 1, and no save ever changed the examples: the page moved in the last moment, and the robot hit "Move Meaning 1", whose menu also had two places.
   Now it looks which menu is open. `moved-example.orders.ts` forces the orders in which a move, its save, eight changes from elsewhere and a refusal can meet:
   64 cases, and none loses a move without a message. The object in `moveExample` is always the one on the screen, because the menu asks for it when a place is chosen.
4. A meaning that wasn't expected (85014): **the robot's mistake.** The app did right: somebody else changed the added word while its translation was typed, and the
   translation was saved after that. The robot had taken the draft of the translation for its final place, and noted the word without the meaning 0.1 s before it was saved.

An edit of a word that somebody just deleted is answered with 500 instead of 404 (82023).

## How long an answered edit isn't in the file yet

liblcm writes the whole file on a thread of its own, right after every edit. Measured on a local SSD, made-up projects, while nobody else edits:

| Words | File | Until it is written, median and longest | Edits every 0.2 s for 6 s |
| --- | --- | --- | --- |
| 200 | 5 MB | 0.1 s, 0.2 s | 30 writes, 2.1 s of processor time |
| 5,000 | 11 MB | 0.1 s, 0.2 s | 30 writes, 3.1 s |
| 30,000 | 40 MB | 0.3 s, 0.5 s | about 20 writes, 5.4 to 6 s; the last edit was in the file up to 0.9 s later |

A slow disk or a virus scanner takes longer; not measured. Quitting and closing the project wait for the file, only a crash or a killed app loses that much.
Writing after two idle seconds or when the window loses focus wouldn't help, because it is already written sooner. The only gain would be to say "saved" when
the file is written, which makes each save up to half a second slower with 30,000 words. Not built.

# Runs of December 31, 2026, noon: four finds on claude/lab-batch32-lane3

Followed up on 83056e329, all with `--crowd`.

1. **91003 and 91000: typed text was gone after somebody else merged the word.** One fault of the app, fixed in #417. Whoever types in a word that is merged meanwhile
   is told to copy the text before leaving, but Back or a reload that loads the page anew took the note away at once. Worse, the text is often only sent while the page
   closes. Blazor has closed its connection by then, the call fails at once, and the app took that for a refusal and dropped the text. Then nothing was ever said.
   In 91003 the other window lost it, in 91000 Back did. `merged-while-typing.orders.ts` forces 240 orders; of the 80 that end with a reload, 6 lost the text
   before the fix and none after it. The same 80 for a deleted word pass too. On the real app, 36 merges with Back right after lost nothing; before the last part of the fix it was
   about one in three. After the reload the message says that the word was deleted, also if it was merged.
2. **92001: the robot's mistake.** While the robot was in its second project, the programs of `--crowd` changed the words there, which have the same ids, and it compared that with the first project.
   They keep to the first one now. Three tries found nothing.
3. **93005: the robot's mistake.** It chose a picture for the old word while the next one was opening. The page is `inert` then, so nobody can press the button, but Playwright hands over a file anyway.
   The dialog closed when the word arrived, and the last letter went into its headword. Now the robot leaves out what is inert.

"Overwritten without a word" in Browse came up in the replays too: known, not looked into here.

# Runs of December 31, 2026, afternoon: five finds on claude/lab-batch33-lane3

Followed up on 6af4724f1. One was a fault of the app, four were the robot's.

1. **96206, a deleted word that was restored was gone: the robot's mistake.** Restore had reached the backend, but waited for the edits of `--crowd`. The app was killed
   before it was stored and before it was answered. The robot took it for done. `unanswered-restore.orders.mjs` kills the app before it hears of it, while it waits for the
   database, and after storing but before the answer, on a wide and a narrow screen. In all six the page then shows the truth: the word, or "This word was deleted" with
   Restore. Now the robot accepts both if the button was still there when the app was killed, but only the whole word or nothing.
2. **96305, a text that somebody cleared was back without a message: a fault of the app,** though not of FieldWorks projects or formatted text. The own edit wins, and a note
   below the field says so. If the field was gone by then, the message for that names the replaced text, and an empty one ended it without a word. Fixed on
   claude/cleared-after-leaving (#419). `cleared-after-leaving.orders.mjs`: of 24 orders in each kind of project the same 6 were silent before, those that cleared the text and
   left with Next word or to another page. Nothing typed was lost.
3. **96000, another part of speech than the one that was chosen: the robot's mistake.** Its Enter opened the list of parts of speech again. It then handed over a photo without
   pressing the button, which would have closed the list. The page scrolled for the next click, the list followed its field a moment later, and the click chose "Verb".
   Now it closes an open list first, and looks again what is under the mouse right before it clicks.
4. **96107, an example in another meaning: the robot's mistake.** Its click beside the dialog of meaning 3 closed that, with a draft in it. Then it opened the dialog of
   meaning 4, and took it for the same one. The example was saved where it was typed, and the draft was kept.
5. **96302, a half-typed word that wasn't shown: the robot's mistake.** It was in the other window. When windows load again, one can take over what was half typed in another.
   Ten orders of two windows and their reloads: both words are always shown, in three of them exchanged. Now the robot looks in all windows.

The five histories again with the repaired robot, up to four times each: nothing found. Nineteen new ones (97500 to 97503 media, 97510 to 97513 moves, 97520 to 97523 rough,
97530 to 97533 fw, 97540 to 97542 same, all with `--crowd`): nothing found. `hiddenAddWord` is noticed in the same 4 of 5 histories as before the repairs, `moveExample` in 1 of 4.
**The plants draft, picture, caption, project and silentNote no longer fit the built viewer** (`plants-there.mjs`): the code they look for has changed. They have to be written
anew before they prove anything.
