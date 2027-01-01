---
title: Getting started
sidebar_position: 1
---

import AppIcon from '@site/src/components/AppIcon';
import Screenshot from '@site/src/components/Screenshot';

This page takes you from nothing installed to your first edit. To open a real project,
it has to be on Lexbox, with data sent from FieldWorks Classic, and with FieldWorks Lite
turned on. If that hasn't happened yet, your project manager starts with
[Turn on FieldWorks Lite](/lexbox/fw-lite).

## Install the app

Go to [lexbox.org/fw-lite](https://lexbox.org/fw-lite) and choose the download for your
device. On an Android phone or tablet, install it from Google Play like any other app.
On a Mac, see [the early-tester version](/fw-lite/faq#which-devices-can-i-use-it-on).

## Try it first, or log in

You don't need an account to look around. On the home screen, choose **Create example
project**. This makes a small practice dictionary on your device. Nothing you do in it
touches anyone else's work, and it never syncs, so its sync dot stays grey.

<Screenshot name="home-logged-out" width={688} alt="The FieldWorks Lite home screen, with Create example project and Log in to see projects" />

To work on a project that is on Lexbox, choose **Log in to see projects** and log in with your
[Lexbox account](/lexbox/get-an-account). Your projects then appear under **Lexbox
server**.

## Download your project

Find your project under **Lexbox server** and choose **Download**. FieldWorks Lite copies
the project onto your device. On a large project this can take a while the first time.

<Screenshot name="home-logged-in" width={688} alt="The home screen after logging in, with two projects to download under Lexbox server" />

After that, the project stays on your device, so you can work without an internet
connection.

### If your project isn't in the list

Your project shows up only when all of these are true:

- You are logged in with the account your project manager added. If **Lexbox server**
  shows a **Log in** button instead of your name, you aren't logged in yet.
- You are a member of the project. Your project manager
  [adds you](/lexbox/manage-members#add-people).
- The project is set up for FieldWorks Lite. A project manager
  [does this once on lexbox.org](/lexbox/fw-lite#turn-it-on-for-your-project).

Then press **Refresh projects** (the circular arrow next to your name). Still missing? Choose
**I don't see my project** below the list, or **Where are my projects?** if your account has no projects for
FieldWorks Lite yet.

If it says **Can't reach Lexbox** instead, check your internet connection and choose **Try
again**. Projects that are already on your device keep working.

## Open it and edit a word

Tap the project in the list to open it. **Browse** shows your words. Pick one and change a
field. To add a word, use **New word** (on a phone the button just says **New**).
You can also search for the word first: if it isn't in the dictionary yet, select
**Add to dictionary** at the end of the results.
Type an affix the way FieldWorks Classic does, such as `-ed` for a suffix or `re-` for a
prefix: FieldWorks Lite sets its morph type and saves the word without the markers.

If the word may already be in the dictionary, the window says so. Open that message to see the
words. To give one of them another meaning instead of adding the word twice, type the gloss or
definition and choose **Add as new meaning**. Only the meaning is added: if something else you typed
is left out, it is listed above the button. **Undo** in the message afterwards takes the meaning away again.
The message goes away after half a minute; later, delete the meaning in its word.

To change the morph type of a word later, use **Morph type** in the **FieldWorks Classic**
view. You can change one kind of affix to another, such as a prefix to a suffix, or one kind
of word to another, such as a stem to a phrase. A word that has components can't become a root
until you remove them, and a root becomes a stem when you add its first component. To turn a word into an affix or an affix into a word, or to change a
circumfix, use FieldWorks Classic.

<Screenshot name="project-word-open" alt="A project open in Browse: the word list in the middle and the selected word's fields on the right" />

If you are a **Viewer** or **Commenter** on the project, it opens read-only: there is a lock
next to its name and a **Read-only** label above each word, and you can't add or change
words (so there is no [**Tasks**](/fw-lite/tasks) page). A Commenter can still add comments. Ask your project
manager to make you an Editor.

To record how a word or a sentence sounds, or to add a sound file, choose the microphone at the
end of its text field. Afterwards the field has a play button, and a menu to replace, remove or
save the recording. If you write the word in several scripts, they share one recording: its button
is in the first of them, and its menu says which ones it is for. A recording has its own row
instead when your view hides the text it belongs to, or when it isn't clear which text that is. If
only the word itself has a microphone, or there is none, audio isn't on yet: see
[Record audio](/fw-lite/record-audio).

If someone else deletes the word or meaning while you record, you can still download the recording.

### Choose how your dictionary looks {/* #choose-your-view */}

The first time you open a project on a new device, a small card above the word list asks
**How should your dictionary look?**

- **FieldWorks Lite** has simple names, like *Word* and *Meaning*, and the most common
  fields. Choose it if you are new to dictionary programs. It is what you see until you
  choose.
- **FieldWorks Classic** has all the fields, with the names that FieldWorks Classic uses, like
  *Lexeme form* and *Sense*. Its word list also shows prefixes and suffixes. Choose it if you
  have used FieldWorks Classic before.

Either way you work on the same dictionary, and nobody else's screen changes. Your choice
also counts for the other projects you open on this device, except where you choose
another view. You don't have to choose: close the card, or ignore it. After you have opened
a project three times, it stops asking.

If a manager has [chosen a view for the team](/fw-lite/views#default-view), you get that one and
aren't asked.

**Want to change it later, or never saw the card?** Select
<AppIcon name="layers" label="view options" /> above the word list, then choose a view
under **View**. This changes only the project you are in. See
[Choose which fields you see](/fw-lite/views). Some FieldWorks Classic fields aren't in FieldWorks Lite yet.
Fields that your team added itself are: see [Use custom fields](/fw-lite/custom-fields).

<Screenshot name="view-options" width={271} alt="The view options, with FieldWorks Lite and FieldWorks Classic under View" />

## Search your words

Type in the box above the word list. FieldWorks Lite looks in the word itself and in its
glosses, and marks what matched. If the list doesn't show the text that matched, the word gets
an extra line with it.

The best matches come first: first the words that have the text in the word itself, then those with exactly this gloss,
then those with a longer gloss. A search for *house* lists the gloss *house* before *greenhouse*.

When your search has 3 letters or more, it can also look in definitions, example sentences,
their translations and the notes of words. If it finds any there, a button after the words says how many, for
example **3 more results**, **In definitions, examples and notes**. Select it to list them. On a project you opened from FieldWorks Classic on this
computer, the button says **Search definitions, examples and notes** and looks only when you select it.

To get these results for every search, select the filter icon in the search box and check
**Also search definitions, examples and notes**.

If your team added its own fields, both name them too, for example **In definitions, examples,
notes and custom fields**. See [Use custom fields](/fw-lite/custom-fields#find-words-by-their-custom-fields).

## List words by one field

To list the words with a certain text in one field, select the filter icon in the search box. Under
**Specific field**, choose the field: the word, its gloss, definition, example sentence, example
translation or note, or a field your team added. You see only the fields that your
[view](/fw-lite/views) shows. Beside it, choose the languages to look in.

Then choose how to compare, for example **Contains**, **Starts with** or **Ends with**, and type the
text. A word can have several meanings and examples. It is listed as soon as one of them fits.

To find what still has to be filled in, choose **Is empty in a meaning** (**Is empty in a sense** in
the FieldWorks Classic view), or **Is empty in an example** for an example field. A word with three
examples is then listed if one of them lacks the text in all the languages you chose. A word without
any example isn't: for those, choose **Example sentences** under **Incomplete words**.

A recording doesn't count as text here, so a meaning whose definition was only recorded is listed as
empty. Fields that your team added are different: there, a recording is enough.

## Find words that seem to be missing

The line above the word list says how many words it shows. When a filter leaves some out, it
says so too, for example **12 words · 34 hidden by filters.** Select **Clear filters** to bring
them back. Above that line, each filter that is on has a button with its name, for example
**Missing: Pictures**. Select it to remove only that filter.
[Filter your words](/fw-lite/filter-words) shows how to use filters, with an example.

The FieldWorks Lite view shows only whole words and phrases, so a suffix you just added isn't in
its list. The line then says for example **1 hidden by this view.** Select **Show all** to see
suffixes and prefixes as well.

## Work through the list

Your search, filters, sort order and selected word stay as they are when you go to another page
and come back. They start fresh when you close the app.

To go to the next word without returning to the list, use the up and down arrows at the top of
the open word, or press <kbd>Alt</kbd>+<kbd>Page Up</kbd> and <kbd>Alt</kbd>+<kbd>Page Down</kbd>.
With a filter such as **Missing: Pictures**, that takes you through everything that still needs
one. Beside the arrows (below them on a phone) you see how far you are, for example **13 of 56**.

To go to a letter, select the button at the bottom right of the list. It shows the letter you are
at, and opens all the letters your words start with. Select one, and the list moves to its first
word. All the words stay in the list.

The letters follow your language's own alphabet, so a letter such as *ng* gets its own place if
your project sorts it as one. **#** stands for words that start with something else, such as a digit
or a stress mark. Ethiopic words go by their consonant, and Tibetan words by their root letter if the
list is sorted that way. Chinese words go by sound or by strokes, whichever the list is sorted by.
Where a script still has very many characters, you see some of them, evenly
spaced: select the one before the character you want, then scroll.

The button shows when the list has 30 words or more and is sorted by word or gloss. A search sorts by
best match unless you choose another order.

To see the words by their meaning, for example to find two words for the same thing, choose
**Gloss A-Z** in the sort menu above the list. A word with three meanings is then listed three times,
once at each gloss. Each row starts with the gloss, with the word under it, and opens the word at that
meaning. If your view has several languages for meanings, choose the language of the glosses beside the
sort menu. Meanings and words without a gloss in that language come at the end of the list, under
their own heading. A filter such as part of speech then goes by the meaning, so it leaves out the
other meanings of the same word. So does a search, but when it finds the word itself, you see all its
meanings.

### Meanings numbered 1.1 and 1.2

In FieldWorks Classic a sense can have subsenses. FieldWorks Lite shows them under their
meaning, with the same numbers: **Meaning 1.1** and **Meaning 1.2** belong to **Meaning 1**.
You can edit them like any other meaning. To put a meaning under another one or take it out, use
FieldWorks Classic.

- The numbers come from the last [Sync](/fw-lite/how-sync-works) with FieldWorks Classic. If
  nobody has pressed **Sync** since your team got this version, you see 1, 2, 3 instead.
- Moving a meaning takes the ones under it along. **Meaning 1.1** can only change places with the others
  under **Meaning 1**.
- Deleting a meaning keeps the ones under it. They show as separate meanings at first. After the next
  Sync, the numbers match FieldWorks Classic again.

## Comment on a word

Open a word and choose **Comments** to ask a question about it or answer someone else's. See
[Discuss words with comments](/fw-lite/comments).

## Your changes sync on their own

You don't have to save your work to the server by hand. While the app is open and online,
FieldWorks Lite sends your changes to Lexbox and picks up other people's changes.

Each change to a word is saved on its own, also when you close the page or switch apps while
you're typing. Without internet, your changes are saved on your device. If you use FieldWorks Lite in a browser, a red
message above the word may say that the connection is lost. Then keep the page open: your changes are
saved when the connection is back. If a change can't be saved, a message shows the text you
typed, so you can copy it.

If the text you're typing in is also changed somewhere else, for example by a colleague, a note
below it shows the other text, so you can copy it. Yours replaces it. The note stays while you
type on, until you leave the field and come back to change it again. If you have already opened
another word, a message shows the other text instead. If the other person cleared the text, you're
told that too, and yours is kept. If the word is deleted, or the part of it you're typing in is
deleted or moved to another word, a message shows your text.

In a task or a dialog, for example for the caption of a picture, it is the other way round: the text of
the other person stays, and a message shows yours, so you can copy it.

Closing a task saves what you typed too. If you choose **Skip**, your text is kept until that word
comes up again or you close the app. A new word, meaning, example or comment that you didn't finish is also kept until
you add it, choose **Cancel** or close the app. In the app for phones and tablets, it is kept after that too.

See [How sync works](/fw-lite/how-sync-works) for what happens to your changes, what to do
if someone doesn't see them, and how FieldWorks Classic fits in.
