# small31 (start 09:05 UTC Dec 31)
- 2: autosave.svelte.ts #send marks a refused edit 'unanswered' -> interrupted -> "Not saved yet". Introduced by #399; fix there.
- 3: #407 doesn't touch MergedEntryAlert (the note on the open word / in Edit word dialog); fix belongs to the merge screens PR.
- 1: SubjectPopup focuses only input/.ProseMirror, audio fields have neither.
Done 09:43 UTC. #399 87e160d08, #167 a841fe354, #298 8fa7eeb49, branch claude/lab-small-screens-31 (holds origin/claude/lab-batch32 at fc22d76ea).
- All three failed first in the demo. 3 isn't settled by #407. "Edit word" part only on the lab branch (needs #167 and #298 together).
- Left: tasks for part of speech and semantic domains still put the focus on nothing.
- #298 moved: #388, #392, #407, #362 above it need it merged up.
