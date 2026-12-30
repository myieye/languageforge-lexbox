# Buttons for special letters (experiment)

A row at the bottom of the entry, the word list and the dialogs, above the phone keyboard. It shows while a vernacular field or the word search has the focus, and types the letters of this project that an ordinary keyboard lacks. Nobody sets anything up. Code: `frontend/viewer/src/lib/special-letters`.

## Can the app know the letters by itself? Yes, from the words

- **Not from the writing system.** `Exemplars` comes from the "index" character set. In sena-3 that is `-` and A to Z, while its words use `á`. The main character set in its LDML file isn't read at all, and has only a to z too. The other writing systems of sena-3 have none.
- **From the words, yes.** A letter counts from two words on. A mark on three or more letters gets one button for the mark; otherwise the whole letter gets one.
- **Measured** with the code itself on the Universal Declaration of Human Rights in 376 texts (NLTK's `udhr2`), taking each distinct word as a headword:

| Buttons | Texts |
| --- | --- |
| none needed | 128 |
| 1 to 8 | 239 |
| 9 to 12 | 7 |
| 14 and 17 | 2 |

| Orthography | Row |
| --- | --- |
| Hausa | ‘ ɓ ɗ ƙ |
| Yoruba | e̩ o̩ ◌́ ◌̀ |
| Ewe | ɖ é ɛ ƒ í ŋ ò ɔ ʋ ◌̃ |
| Vietnamese | ă đ ơ ư and six marks. As whole letters it would be 55 |
| Kyrgyz | ң ө ү |
| Uyghur (Arabic script) | پ چ ڭ گ ھ ە ۆ ۇ ۈ ۋ ې |
| Arabic, Russian, Thai, Tamil, Amharic | nothing: such scripts need a keyboard of their own anyway |
| sena-3 | á |

- **Weak spot: small projects.** With 20 words the row has a third of its letters, with 50 words 56%, with 100 words 71%, with 200 words 82%. An empty project has no row. A single word as the limit helps little (46% at 20 words) and lets typing mistakes in.

## Where the row goes

- **Bottom of the pane, chosen.** Nothing in the form moves or is covered, and on a phone it is where the thumbs are.
- **Under the focused field, tried as a mock-up.** Closer to the eye, but it covers the next writing system's field, or moves everything below it at each change of field.
- **A popup** costs an extra tap for a letter that may be in every other word.

## Details that matter

- The row must not go away between press and release. Otherwise the page moves and the click misses its button. The first version did this and a test caught it.
- Plain inputs use `execCommand('insertText')`: the only way that keeps the browser's undo. The rich text editor inserts it as a transaction of its own.
- A writing system with fewer than ten words gets the letters of the others.
- Marks are inserted as combining characters. The backend stores NFD, and finds the word whichever way it was typed.
- Someone who types half of the letters without the buttons has a keyboard for them, so the row hides for good on that device. The view menu brings it back. The only thing stored is this choice.
- The search box has the focus when the app starts, so there the row waits for a click or a key.
- Recordings inside the field (#251) aren't affected, because the row isn't in the field.

## Speed

Measured on a fast computer, FwLiteWeb with sena-3 copied up to 50,000 words. `getEntries` sorts the whole project for each page (0.1 s at the start, 0.65 s at the end), so 20 small pages took over 20 s in total. The experiment reads 5 pages of 200 words instead: the row appears after 2.4 s, once per session. Reading only the forms with one SQL query takes 0.1 s for all 50,000 words, and picking the letters 0.2 s.

## Before this can be real

1. A backend method that returns the word forms (or the letters), for CRDT and FwData. This also removes the guesswork of sampling.
2. A way to add a letter by hand, for new projects. Perhaps start from the SLDR's main characters: for Sena they are á à â ã ç é ê í and so on, too many, but better than nothing.
3. Real phones: Android's WebView, and an iPhone, where only a simulated keyboard was tried.
4. Reaching the row by keyboard. It isn't in the tab order; a shortcut such as Alt+F10 must put the caret back exactly, because the rich text editor selects everything when it gets the focus from the keyboard.
5. The page for adding words (#316): one line, `<SpecialLetterRow />`, below what scrolls. Also the dialog that picks an entry, which has its own search box.
6. The user guide, and what people think of a button for a mark alone.

Found on the way, and not caused by the row: in rich text, undo does nothing after ordinary typing over the whole selected text.
