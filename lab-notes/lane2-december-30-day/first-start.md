# First start (idea K), claude/first-start

## What was built
A card above the word list, "How should your dictionary look?", with the two built-in views and samples of their names (built from the existing messages Word, Meaning, Lexeme form, Sense, so already translated). One tap answers. One line on the home screen while no project is on the device. Files: `src/lib/first-start/start-view.svelte.ts`, `src/project/browse/StartViewCard.svelte`, small edits in `view-service.svelte.ts`, `HomeView.svelte`, `BrowseView.svelte`, `App.svelte`; `PreferenceKey.StartView`.
One preference: empty (undecided) | `ask:3..0` | `FwLite`/`FieldWorks` | `closed` | `existing`.

## Compared in the running app
- **Quiet line** ("Used to FieldWorks? Switch view"): 40 px instead of 160 (phone) or 240 (desktop, narrow list). Dropped: it asks about a program newcomers don't know and says nothing about what changes; the people who think data is missing overlook it.
- **Card (chosen):** nobody has to know what FieldWorks is; you recognise the names or you don't.
- Dialog or question on the home screen: rejected on paper. Blocks, and a joining link skips the home screen.
- Starting in Classic when the computer has FieldWorks projects (the design's pick): rejected. It shows what the computer has, not what the person knows, and phones have no such sign.

## Labels as a separate setting: not included
A view's base also decides the kinds of word in the list and the fields in dialogs, so names alone would promise less than they do. In a team "which view?" would become two questions, and managers' instructions could name fields that a reader doesn't see. Nobody asked for it. Existing custom views would need a rule for whose names win. Tying labels to the view was mostly right.

## Managers
No separate flow: they get the same question, because role says nothing about FieldWorks experience. Managers' tools are already under View options. The Lexbox help page now tells them about the question and to say which view their instructions mean.

## Risks, and how each is covered
| Risk | Covered by |
| --- | --- |
| Existing users asked, or their view changed | New = no AppLastUrl and no Lite project, decided once at app start, before the URL is tracked. Unit tests; tried on the real host with a project and empty preferences |
| Can't find out (error, no host) | Doesn't ask, stores nothing |
| Several projects | One answer for the device; own choice in a project wins. Unit and UI tests |
| Custom view picked first | Ends the question, sets nothing for other projects |
| Several devices | Asked once on each. Accepted |
| Offline | Nothing needs a server |
| Nagging | Closed or answered: never again. Ignored: three project openings; coming back from a word or page isn't one |
| Paratext | No card, no opening used. Checked by hand on the real host, no automatic test |
| Manager's default (#333, #334) | Trial branch below |
| Joining links | Same card at the first opening. Not tried: sharing links are switched off and in other branches |
| Keyboard, screen reader | Region with heading, real buttons, aria-current, focus goes to View options (which had no name). No real screen reader used |
| Phone | 320 and 360 px, Spanish, dark |
| Desktop host | Preferences go through the same service; MAUI itself not run |

## With the manager's default view (#334)
`claude/lab-first-start-default-view` (24b2e666b, never merge) shows the conflict solution and passes: 110 unit tests, 18 UI tests. When both are combined, take from it: `view-service.svelte.ts`, `loading` in `start-view.svelte.ts`, the extra condition in `StartViewCard.svelte`, the four new tests in `opening-view.svelte.test.ts`, one UI test, one docs paragraph. Order: own choice, manager's default, answer for the device, Lite. Trap: #334 drops a stored Lite when there is no default; with Classic as the answer that must not happen (`comparableDefault`).

## Conflicts to expect
- #218: put the home line at the top of its `space-y` block, `{#if localProjects.value?.length === 0}`.
- #331: one more sentence could name "start a dictionary" once its flag goes.
- button labels (#332): same label on View options, identical line.
- #327: both decide "new" from AppLastUrl, independently.

## Not done
MAUI, real phones, real screen reader, WebKit, the new Storybook story (needs Firefox here; runs on CI), docs screenshot of the card.
