# Does it leak?

Backend and page of develop (a4187395b) and of the combined app, release builds, 21,900 words. `page.mjs` does one thing many times, collects garbage and counts; `diff.mjs`, `who.mjs` and `lay.mjs` compare two heap snapshots; `back.mjs` watches the server; `recv.mjs` changes words in a second window; `con.mjs` shows what Chromium's console keeps without a debugger. They use the projects of `lab/speed-34`. The paths in them are those of the machine they ran on. `media.test.ts.txt` belongs in `frontend/viewer/tests/ui`.

## Page: two leaks, both develop's, fixed in claude/page-memory

- The console kept the last 1,000 calls to .NET with their answers.
- Svelte 5.60.2 kept every value that an `{#await}` block had shown.

No detached nodes and no listeners pile up in any of the actions.

## Backend: no leak

What is alive after a forced collection stays the same: 36 to 37 MB in develop, 45 to 47 in the combined app. The rest is

- garbage that .NET has not collected. How much it allows itself follows the processor's cache: 260 MB on the test machine, 8 to 32 on a laptop. With 10 MB set (`DOTNET_GCgen0size=0xA00000`) it holds 53 to 90 MB in place of 150 to 330.
- free memory that Linux' malloc keeps: 87 MB in develop, 130 in the combined app, given back at once by `malloc_trim`. Windows and Android have other allocators.
- one SQLite connection for every query that ran at the same time: 21 in develop, 31 in the combined app, closed after four idle minutes.

Results: see `results.txt`.
