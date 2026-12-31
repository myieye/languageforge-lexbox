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
