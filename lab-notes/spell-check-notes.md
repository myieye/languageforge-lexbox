# Spell check (rank 6, C57): stopped at the finding, December 28, 2026
No code, no commit, no pull request. Worktree wt-spell is clean at origin/develop.
Chromium 159 on Linux, new profile (display language | navigator.languages | enabled dictionaries):
en-US | en-US,en | en-US
fi | fi-FI,fi,en-US,en | en-US (no Finnish dictionary)
es | es-ES,es | es
de | de-DE,de,en-US,en | de
id | id-ID,id,en-US,en | id
fr | fr-FR,fr,en-US,en | fr
sw | sw,en-GB,en | en-GB (no Swahili dictionary)
So English counts as a computer language under de/fr/id, but only de/fr/id is checked: English glosses would be all red.
Sources: chromium spellcheck_service.cc (EnableFirstUserLanguageForSpellcheck, GetDictionaries), input_method_controller.cc, ImeUtils.java.
WebView2 not tested; user reports say it checked only English, and that navigator.languages stayed en-US,en on Arabic Windows.
Autocorrect: no word field sets it, and Android turns autocorrection on unless autocorrect="off".
Possible smaller rule: navigator.language only (the first), and only if Chromium has a dictionary for it. Needs a Windows test.
PR 278, claude/no-autocorrect-in-vernacular d8069a1e2: Devin clean. UI job: Viewer UI tests and build	completed	failure	161440241325
UI job: attempt 1 failed only on WebKit entries-list.test.ts:441 (also failed in run 52160059734 on another branch), attempt 2 passed with 2 other flaky WebKit tests.
