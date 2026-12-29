# letters (#191, claude/letter-bar). Worktree /home/user/wt/letters
- Fault 1 (Thai/Lao) was already fixed in 002947856 (tracker check read older code). Added tests incl. Tai Viet, New Tai Lue.
- Fault 2 Tibetan: only ICU's "bo" order has stacks by root; root order goes by first letter. Fixed 9dfbc653a (TibetanRoots). Also Tamil consonant without vowel (ஸ் next to ஸ) merged.
- Chinese: already uses the sort order's own index marks (same data as AlphabeticIndex). icu.net has no AlphabeticIndex. Han in other orders: thinned out in viewer.
- "no letter twice": holds; exception by design: Chinese sound group and the same Latin/Bopomofo letter (A, ㄅ), two places in the list.
- Speed: scratchpad bench.mjs, app with/without finder, backend slowed by SIGSTOP duty cycle x5, Chromium CDP throttle x5. 1,500 words: no difference. 20,000: see PR.
- Heads: #191 e7582e6da, #301 d063bd1ec, trial claude/lab-letters-on-everything 3dee78d6e. CI runs 52547818185, 52547824825, 52547832630 (UI jobs open at 15:22 UTC); PR bodies say so.
- Speed 20,000 words x5 slower: no measurable difference; letters 431 ms after first row. Nothing optimized. Bench script: /tmp/run/keep/letters-bench.mjs
- Devin declined: Tamil pulli adjacent merge, two moved Ethiopic syllables share a label.
