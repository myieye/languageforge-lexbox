# taskerrors
- getScrollOffset: 300 ms timer in SelectedEntryFollower outlived the list. #401 (develop, fd8776951).
- 'id': NOT clearer-tasks and not on closing. It comes when a recorded word opens in a task: add-words' SubjectPopup lists sense.pictures, and 1726 demo senses had none. The error boundary replaces the task, which also kills the list within 300 ms, so both messages come together. Demo only (backend column is non-null, default []). #402 (develop, d00e4390b).
- On clearer-tasks (and probably develop): typing in a gloss, then Back = reading 'sense' of undefined. Already fixed in #167 (b9fde44af), which is in everything.
- Show selected: 56b7b00fd on #396.
- Probe: 4 tasks x 8 ways to leave on phone size; lab: 32 of 32 without an error.
- a4f0535aa: 6 parts undone, 4 caught. 5cd73c3b3: labels right; tasks.md still says "Part of speech" for a task that Classic calls "Grammatical info."
