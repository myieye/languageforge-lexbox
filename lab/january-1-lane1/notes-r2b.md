# r2b (January 1, 16:02 UTC on)
- Worktrees r2b (local branch r2b, pushed to claude/lab-release2-together) and r2b-undo (detached at 9d1439a89, only for the undo table; can be deleted).
- Release 2: picks cc6f1d74c, 255dd1767, 4f95df57d's history part, dcc07e406, 9d1439a89, c941bb600 (#298's form of e9957db70), a joining commit, tests that only the combined branch had. contents.md and rollout.md updated. #293 is in.
- Found: release 2 had lost tests of custom texts in merges, because those files came with [combined] merges; compare.py doesn't list such files. They pass.
- Open for a decision: #369 isn't in release 1 or 2 (a sync that stops at every try after Send/Receive leaves a translation in an example with a new id). MovedTranslationSyncTests fail there.
- Rehearsal 53158275091: everything passed. The one entry "gone" after an app went back and forward is the word that the test itself deletes. 29 logged errors of FwHeadless: refusals by release 1 on purpose, and Lexbox not reachable while it restarts.
- Description of #149: batch thirty-nine in, batches up to thirty one line each, 113,231 bytes. Whole text: lab/january-1-lane1/desc149-full.md. Script: r2b-short.py. Before batch forty goes in, fetch the body anew; cur.md has it.
- b40-*.md ready for 9d1439a89. desc.py 40 39 4f4160096 9d1439a89 b40-ci.md; then change "(this state, batch thirty-nine)". Fill CI_RESULT in b40-ci.md first.
- About 20 rows of #149 name older commits than their pull requests have now (#118, #143, #135, #167, #185 ...): not looked at. r2b-heads.py lists them.
