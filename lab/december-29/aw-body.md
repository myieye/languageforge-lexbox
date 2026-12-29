[Claude, autonomous] Not reviewed by a person yet.

One page, **Add words**, in the side bar for everyone who can edit. Press the microphone, say the word, press again: it is saved and plays itself back. A photo, or typed text (word, Enter, meaning, Enter), works the same way. No step needs reading.

**One rule instead of questions:** a sound, photo or text goes to the word on the card while that has none, and otherwise starts a new word. A green check mark ends a word early.

- **Topics** are optional and chosen by picture, for the two top levels of the semantic domains. Finer ones are found by typing.
- **Never lost:** each word is kept on the device as a whole until the project has it, with the same ids on every try. A recording is stored piece by piece, so a killed app keeps it. Undo delays the deletion, so a closed app keeps the word.
- **Duplicates:** same word and same meaning isn't added; a note offers "Add anyway". Nothing else asks.
- **Words without text** say "Recorded word" or "Photo without a word" in the list. The task "Word or Display as" plays the recording and shows the photo.

No new stored formats or change types. The docs page is `docs/site/fw-lite/add-words.md`.

**Why it is based on the combined branch:** it needs #174 (topics), #238 and #265 (photos), #254 with #251 and #197 (audio), #280 (likely duplicates), #162 and #184 (the list), #305 and #306. To split it later: "Recorded word" in the list on #162, the player in the tasks on `develop`, and the page once those are merged.

**Tests:** 14 for saving, 2 for the pictures, 6 for words without text; 9 Playwright tests of the page at phone and computer width and 1 of the list and the task, in Chromium with a humming microphone.

**Not done yet:** a try with the real backend and a FieldWorks sync, WebKit, a real phone, a screen reader, right-to-left. SIL's English questions aren't shown. Unsaved words are in the browser's storage, and FW Lite Web starts on another port each time, so there a killed app doesn't get them back.

### Review record

| Review | Done | At commit | Result |
| --- | --- | --- | --- |
| Risk agent | no | | |
| /polish | no | | |
| /code-review | no | | |
| Devin | no | | |
| CodeRabbit | no | | |
| In the combined branch | no | | |

**Changed since the last review:** not reviewed
**Worth more review:** high. It must never lose a word, and only the author has read it.

🤖 Generated with [Claude Code](https://claude.com/claude-code)

https://claude.ai/code/session_01AM78WC3WYWH4euAHNzvjeA
