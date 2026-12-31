# Robot user

Uses the real FW Lite (FwLiteWeb with the built viewer, in Chromium) at random, and looks for text that a person typed and
that is then gone, doubled or in the wrong place, although the app didn't say so.

```bash
pnpm -C frontend install && pnpm -C frontend/viewer run build      # after every change to the viewer
dotnet build backend/FwLite/FwLiteWeb
lab/robot-user/seed.sh /tmp/robot-user                             # once: a made-up project of ten words, three with meanings below others, and a FieldWorks project of thirty
cd lab/robot-user
node run.mjs 1 20                                                  # seeds 1 to 20, 25 actions each
node run.mjs 7 1 --verbose                                         # one seed, telling what it does
node run.mjs --replay /tmp/robot-user/found/7.json --tries 3       # the same actions again
node run.mjs --replay /tmp/robot-user/found/7.json --shrink --tries 3  # fewest actions that still fail, in 7.small.json
node run.mjs 100 6 --plant late                                    # with a fault put in (plants.mjs): it must be noticed
node plants-there.mjs; node plants-check.mjs                       # which faults still fit the built viewer, and are they all noticed
./many.sh /tmp/robot-user 5961 list.txt                            # many histories, each with a backend of its own; start it two or three times
node summary.mjs /tmp/robot-user 71000-76999                       # what they found
```

Options: `--actions 25`, `--profile basic` (no faults, nobody else), `rough` (mostly a slow or dead backend), `media` (mostly pictures, recordings, lists and links), `moves` (mostly moving, links to variants, another project, and typing on while a dialog closes), `same` (mostly somebody else at the same text), `fw` (a FieldWorks project opened directly) or `wide`, `--only openWord,link` (just these actions, good with `--plant`), `--crowd`, `--port 5931`, `--dir /tmp/robot-user`.
Analytics are off. `CHROMIUM` is the path of the browser.

- `robot.mjs`: the actions. A seed gives a list of actions with random numbers; which field or word they mean is decided by what is on the screen then.
- `wide.mjs`: deleting, other people (through the API), windows, tasks, "Add words", and faults (frozen, killed, locked database).
- `lists.mjs`: parts of speech, domains, links between words, and "Add as new meaning", also with a lost answer and somebody else's edit before the second try.
- `media.mjs`: pictures with captions, and recordings from a file or Chromium's fake microphone.
- `unanswered-restore.orders.mjs`, `cleared-after-leaving.orders.mjs`: like the other `*.orders.ts` files, they force every order of a race, here in the real app.
- `moves.mjs`: moving meanings and examples, a second project with the same words and ids, and typing on until a dialog has closed.
- `same.mjs`: a second person changes, clears, deletes or merges what is being typed, at a chosen moment: before the page hears of it, while typing, exactly
  between what the page last read and its save (the save is held back), right after it, or with a frozen backend. In words, examples, tasks and "Add words",
  also from a second window. The rules for what a person may expect are at the top of the file; they are checked at once, not only at the end.
- `colleague.mjs`: that person in a FieldWorks project, in a window of their own. With `--crowd` two of three calls go through the HTTP API instead.
- `crowd.mjs`: with `--crowd`, three programs that use the HTTP API all the time while people type.
- `drafts.mjs`: at the end, opens everything again that is only kept as a draft, also what was typed before Skip in a task and half-typed words
  of "Add words", and looks for its text on the screen.
- `model.mjs`: what a person would expect. Every typed text has a mark of its own, like `z12z`. Texts of the project are compared one by one, so damage elsewhere shows too.

A text counts as explained if the app named it in a message, or still offers it as a draft. The same seed can end differently, because
timing isn't repeated; `--tries` helps. Every history is written to `found/<seed>.json`, with a picture if something was found.

After a merge or a restored version it only checks that nothing vanished, not where each text went. A text that vanished in a merge
counts as explained if the merge page named it anywhere below "Will be lost", which is lenient.

The ids on the screen come from "Entry as JSON", which the release channel `dev` shows.

What it doesn't do: moving pictures, making meanings below others (FW Lite can't; the project has some, made in the FieldWorks project), types of
variants, moving things in two windows at once, renaming parts of speech, custom lists, playing a recording, replacing a picture or
a recording, plugins, allomorphs, FieldWorks itself in the project at the same time, a real Lexbox, Safari, and keyboards that compose letters.
What somebody types while a dialog closes is the letter `§`: it may get lost, but must not be in anything else.

Traps met so far, all faults of the robot: clicking while the page scrolls (it hit another button under a sticky header), typing into a
dialog that is just closing, and reading which word is open while the next one loads.
