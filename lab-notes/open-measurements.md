# How long does it take to open a project?

December 30, 2026. Develop at a4187395b; the combined branch (claude/lab-batch25-lane3) at 4b5e08bba, before and after the fixes below.

## Short answer

- **Opening is mostly waiting for .NET to get going, not for the project.** The first opening after starting the app costs 3.3 to 3.7 s of processor time in .NET. The database queries take a few milliseconds each. A project of 29,280 words opens about as fast as sena-3 with its 1,462.
- **The warm-up that starts with the app already takes most of that away.** With it, the first opening goes from about 5 s to under 2 s. By the code, `develop` starts it on all platforms; it was measured here only with FwLiteWeb.
- **Our own work had made two things slower,** and both are fixed: opening a word fetched all semantic domains (0.9 MB), and the word list waited for one more round trip because of the default view.
- **FieldWorks projects** wait for LibLCM to read the file: 9 to 11 s for the made-up large one.
- **After the update that holds our work, each project is rebuilt once.** That took 61 s for the large project and 17 s for sena-3, and it will take longer on a phone. It is meant to happen, and a notice says so.

## How it was measured

FwLiteWeb as a Release build with the production viewer, in Chromium, 1280 by 800, with the page's processor slowed down 5 times. .NET itself was **not** slowed down, so on a cheap phone its part is longer than here. Every run starts a new server and a new browser. Without the warm-up, unless it says so. The files were always in the disk cache.

The machine was shared: 4 cores with a load between 5 and 28. **The seconds therefore vary by a factor of two between runs.** Processor time, calls and bytes are the better evidence. Only compare columns within one table, because the load differed between them.

- **First words:** from the click on a project until the first word shows in the list.
- **Open a word:** from the click on a word until its first field can be edited.
- **First / second opening:** the first after starting the app; then back to the home page and in again.
- The large project is made up: every word of sena-3 20 times, with its whole history (29,280 words, 131,162 changes, 187 MB). The FieldWorks file was made the same way (130 MB).

## Develop against our combined branch, before the fixes

Medians. 5 runs for sena-3, 4 for the large one, 3 and 2 for the FieldWorks projects.

| | sena-3, develop | sena-3, ours | Large, develop | Large, ours | FW sena-3, develop | FW sena-3, ours | FW large, develop | FW large, ours |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| First opening, first words | 4.5 s | 5.2 s | 4.4 s | 5.5 s | 7.8 s | 5.4 s | 11.3 s | 9.8 s |
| processor time .NET | 3.4 s | 3.7 s | 3.3 s | 3.7 s | 3.7 s | 3.3 s | 8.9 s | 8.8 s |
| processor time page | 1.7 s | 2.2 s | 1.7 s | 2.0 s | 2.4 s | 2.1 s | 3.4 s | 3.2 s |
| calls | 22 | 35 | 22 | 35 | 18 | 27 | 18 | 27 |
| Open a word | 0.6 s | 0.8 s | 0.8 s | 0.8 s | 0.8 s | 0.8 s | 0.8 s | 0.7 s |
| processor time page | 0.7 s | 1.2 s | 0.8 s | 1.2 s | 0.8 s | 1.1 s | 0.9 s | 1.3 s |
| Second opening, first words | 0.6 s | 1.3 s | 0.8 s | 1.2 s | 0.6 s | 1.5 s | 0.6 s | 1.9 s |
| received | 87 KB | 1,004 KB | 85 KB | 1,002 KB | 88 KB | 1,002 KB | 88 KB | 999 KB |

App start to the home screen: about 1.1 to 1.7 s until the server answers, then 1.8 s (develop) and 2.6 s (ours) until the projects show. The page needs 1.07 s and 1.24 s of processor time for that, and loads 5.7 and 6.6 MB of scripts. Not looked into.

**Why the second opening is slower with ours:** on a wide screen, ours opens the last word again, together with the list. The word shows first, so part of the difference is a word that develop doesn't show at all. On a phone's width the word isn't opened, and the second opening took 0.9 to 1.3 s.

## Where the time goes, first opening of sena-3 on develop (one run)

| Part | Time |
| --- | --- |
| Draw the empty project page; nothing else happens | 0 to 0.8 s |
| .NET opens the project: Entity Framework, Harmony, migrations and model version checks. 15 or so queries of 0 to 2 ms | 0.8 to 3.6 s |
| Writing systems, features | 3.6 to 3.75 s |
| The first 50 words; again nearly all set-up in .NET | 3.75 to 4.75 s |
| Draw them | to 4.8 s |

The second time, .NET opens the project in 30 to 60 ms.

## What was fixed

| Fix | Where | Before | After |
| --- | --- | --- | --- |
| Ask .NET to open the project before the page is drawn, without asking for its name first | claude/open-faster (#353) | asked after 0.7 to 2.2 s (median 1.2) | after 3 to 84 ms (median 31), 20 runs each |
| A picker reads its options only when opened | d49a1e7a3 in #274 | | |
| The same for its search results | 790aef988 and bae0b7de6 in #261 | all 1,792 domains with the first word, and again at each opening that shows a word: 1,004 KB | 113 KB |
| Ask for the views together with the features | 2fff04643 in #334 | 2 round trips between opening the project and asking for the list | 1 |

Each has a test that counts calls or their order, and fails without the fix.

Our combined branch before and after all of them. Medians; the first two columns ran in the order new, old, old, new on a machine under heavy load (17 to 28), 8 runs each; the last two with the warm-up, 4 runs each, at a load of 7 to 23.

| sena-3 | Before | After | Before, warmed up | After, warmed up |
| --- | --- | --- | --- | --- |
| First opening, first words | 8.7 s | 7.2 s | 1.8 s | 1.6 s |
| processor time page | 2.8 s | 2.3 s | 1.5 s | 1.35 s |
| Open a word | 1.9 s | 1.6 s | 0.8 s | 0.9 s |
| processor time page | 1.5 s | 1.1 s | 1.1 s | 1.1 s |
| processor time .NET | 2.1 s | 1.7 s | 1.1 s | 1.4 s |
| Second opening, first words | 1.9 s | 2.2 s | 1.0 s | 1.0 s |
| received | 1,004 KB | 113 KB | 1,004 KB | 113 KB |

**What this shows, and what it doesn't:**
- The first opening gains about 1 to 1.5 s when .NET is not warmed up yet, and little once it is.
- Another series, always old before new, showed no clear gain: sena-3 7.5 to 6.6 s, but the large project 6.2 to 7.0 s, and opening a word 1.1 to 1.4 s and 1.3 to 1.8 s (6 runs each). Its processor time went down slightly or stayed the same. The order was unfair and the load rose during it, but it can't be ruled out that the gain is smaller than the table says.
- The second opening isn't measurably faster. It only fetches 0.9 MB less.

## Ideas, not built

| Idea | Expected gain | Why not now |
| --- | --- | --- |
| Warm up when FwLiteWeb is started by Paratext too. Today only a start that opens the browser does it | First opening from about 5 s to 2 s there | The host would have to know which project; it also starts the rebuild of an update earlier |
| Compile .NET ahead of time (ReadyToRun) for FwLiteWeb | 6.1 to 5.0 s for the first words (3 runs), 1 s less processor time | The app grows from 95 to 149 MB, and opening the first word got slower, 0.8 to 1.6 s |
| Show the list before the word that is opened again | List up to 0.4 s earlier on a wide screen | The word comes later by as much; a matter of taste |
| Shorten the rebuild after an update | Up to 50 s, once per project | Harmony's core; the rebuild was added on purpose |
| Send the features and views with the opened project | One more round trip | A few tens of milliseconds |

## Not measured

Phones, Windows and Mac with the real app, a cold disk, and a project with a real server behind it. One run is missing from two of the series because the test failed, probably since its port was already taken by another program; with other ports it didn't happen again.

## Do it again

`lab-notes/open-measurements/`: `big.py` and `bigfw.py` make the large projects, `build.sh` builds, `bench.mjs` measures, `sum.py` gives the medians, `calls.py` and `parts.py` show the calls over time.
