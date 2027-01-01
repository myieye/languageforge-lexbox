# small36 (started 01:33 UTC, January 1)
Branch claude/lab-small36, cut from claude/lab-batch36 (87a29f3a8).

## 1. Tasks on a phone
- The fault as reported (Next hides the marked sentence, focus in Translation) is cured since a841fe354 (batch 32). With that undone, the new test (a real recording, then Next, three times) fails. Test added on #167: 6784a2c92.
- All kinds of tasks looked at with 5 meanings and long sentences, 390x780, 390x400, 360x330, four steps each: what has the focus, and how much of the field, the question, the marked part and the word is visible. Two real faults found:
  - Typing an example sentence (any task in a language with special letters): the row of letters measured its place while the drawer was still sliding in, took that for a keyboard, moved to the top for good, and scrolled the word and even the field away. Fixed on #343 (845ed4da5, lint 58d34e712).
  - Semantic domains: focus on nothing; the first combobox of the meaning is the hidden part of speech. Fixed on #412 (7f59647fc), which has the fallback for lists.
- On #412 alone, the first part of speech task on a phone can still lose the focus, when the list arrives late and the field changes from popover to drawer. Not on the lab branch, where the list is loaded with the project.
- Left: with a keyboard open (400 high) the box with the word is 80 px. The marked meaning is in it, the headword isn't from the third meaning on, and a sentence of 4 lines shows 3 (can be scrolled).
- Lists and recordings don't open a keyboard; typing tasks do, as meant.

## 2. Another user on the open page
- Reachable: MAUI signs in without a reload (sync dialog), and SyncService publishes user and role with the next sync. In the web version the page reloads, but another window can sign in. Signing out alone changes nothing (UpdateLastUser ignores null). Only with #167; before it, the page doesn't hear of it.
- Rule: AddedWords belongs to one user. WordsByUser closes it and opens a new one when another known user is signed in; {#key} starts the page again. Every request goes through #api, which throws once somebody else is signed in. The first user of a project without one goes on with what is there.
- The word list goes on (its place is one per device), only takes the new user's words.
- Random visits: switch on the open page is a real one now, and who sends each change is checked. Found one more loss (bin before the search answered, came back): fixed.
- Limit: a request that was sent already is booked under whoever is signed in when the backend handles it. What is written in other open dialogs isn't touched (waiting edits belong to a user since batch 32).

## 3. CI run 53069070246: green, all 21 jobs.

## Heads
#343 58d34e712, #412 7f59647fc, #167 6784a2c92, #374 2df4065a0, #375 03cded3d0, #355 45ce16347, #349 9243b86a5, lab dc16608e4.
Worktrees: small36 (lab), small36b, small36c (local names tmp-s36*).
Browser tests on the lab branch (Chromium): tasks and letters 65 of 65; adding words, word list, forget-unsaved, screen reader and new entry 112 of 115. The 3 were in add-words-windows, the first ones to start on a cold server at load 15; their message was cut off by my script, so the reason isn't proven. Green alone, and the whole file 4 times (24 of 24).
Unit tests: 779 (src/project, letters). Visits 5000001- and 5100001-, 3000 each. WebKit not run for #374 and up. No .NET, no real app.
End 02:45 UTC.
