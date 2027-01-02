---
title: Questions and answers
sidebar_position: 99
---

Common questions about FieldWorks Lite. Questions about syncing are answered on
[How sync works](/fw-lite/how-sync-works).

## What is Lexbox?

Lexbox is the online service that stores your team's projects. FieldWorks Lite logs in to
it and syncs with it for you, so your everyday dictionary work happens entirely in the
app. The [Lexbox website](/lexbox/) is there for things like
[managing who is on a project](/lexbox/manage-members).

## Do I need a Lexbox account?

Not to try the app: choose **Create example project** to practice on a small dictionary
that stays on your device. To open a project that is on Lexbox you need a
[Lexbox account](/lexbox/get-an-account), and your project manager has to add you to the
project.

## Does FieldWorks Lite replace FieldWorks Classic?

No. It is a companion to FieldWorks Classic (the FieldWorks desktop program, also called
FLEx). Think of it as an easier way to do everyday dictionary work, especially away from
your desk. FieldWorks Classic is still the place for everything else in your project, and
it has its own [help and documentation](https://software.sil.org/fieldworks/help/).

## What can I work on in FieldWorks Lite?

The dictionary: words, meanings, definitions, example sentences, [variants](/fw-lite/variants),
the pictures and sound files that go with them, and text in
[custom fields](/fw-lite/custom-fields). You can also
[look words up in a reversal index](/fw-lite/meaning-index) made in FieldWorks Classic, but not
change the index. Other parts of a FieldWorks Classic project are not
shown, and some dictionary fields aren't shown yet.

## Which devices can I use it on?

Windows and Linux computers, and Android phones and tablets (from Google Play). It is the
same app on every device. There is no iPhone or iPad version yet.

:::warning[Mac: early testers only]
A Mac version is available for people who want to try it early. It is less tested than the
other versions. To try it, download `FieldWorksLite.dmg` from the **Assets** of the
[latest FieldWorks Lite release on GitHub](https://github.com/sillsdev/languageforge-lexbox/releases/latest).

It updates itself. When a new version is out, it downloads it in the background and then
asks you to **Restart** to finish installing. If you quit instead, the update is installed
the next time you open FieldWorks Lite.

Older Mac versions can't update themselves. They offer a **Download** button instead: open
the downloaded file and drag FieldWorks Lite into Applications, replacing the old one. After
that one manual update, later updates install by themselves. The new version keeps its projects
in a different place, so **sync your projects before updating**, then log in and download them
again afterwards.
:::

## Can I make the text bigger?

Yes. FieldWorks Lite uses the text size of your device:

- **Android:** open the phone's settings and search for _Font size_.
- **Windows:** open Settings, then Accessibility, then Text size.
- **In a browser:** make the page bigger with <kbd>Ctrl</kbd>+<kbd>+</kbd>, or <kbd>⌘</kbd>+<kbd>+</kbd> on a Mac.

On Android and Windows, your other apps get bigger text too.

## I deleted a word by mistake. Can I get it back?

Yes, if you can edit the project. When you delete a word from the word list, a message says so for half a minute. Choose
**Restore** in it. If the word is still open, **Restore** is also above it. If both are gone, open **Activity**, choose the line that says the word was
deleted, and choose **Restore** there. The word comes back with its meanings, example sentences and links
to other words, and with any changes that others made to it in the meantime. If you open a
link to a deleted word, **Restore** is offered there too.

Some things may not come back:

- Links to things that no longer exist, such as another deleted word or a deleted
  publication. FieldWorks Lite lists what it left out.
- Information that only FieldWorks Classic knows, such as pronunciations, if the
  deletion has already reached it. If you notice a mistake, restore the word soon.
- Meanings that are in another word now, for example because someone merged the two words in FieldWorks
  Classic. Then don't restore the word: use the other one.

What someone else added to the word, or moved into it, may not be there right away if it hasn't reached
you yet. It comes back when your device or theirs syncs.

If someone removed a meaning, an example sentence or a link to another word, or moved a meaning or example sentence
to another word, and that reaches you only after the word was restored, it is back in the word. Remove or move it again.
If the word or meaning that it was moved to was deleted too, it is back where it was before.

If you opened a **FieldWorks project directly** on this computer, there is no Activity page.
You can only choose **Restore** while the deleted word is still open, or in the message after you
deleted it from the word list. Each deleted word has its own message, which stays until you close it
or the project. **Restore** adds the word again with
what FieldWorks Lite shows, except allomorphs. A meaning, example sentence or picture that was moved to another word before
the deletion stays there, and a message lists it. Everything that only FieldWorks Classic knows is lost, such as
pronunciations, grammar notes, the creation date and links from texts. To get
that back, use a FieldWorks backup from before the deletion.

## I deleted a meaning or an example sentence. Can I get it back?

Yes, if you can edit the project. Right after you delete one, a message says so for half a minute. Choose **Restore** in it.
Later, or if someone else deleted it:

1. Open the word, open its menu and choose **History**.
2. Choose **See history of meanings and examples**. It says how many were deleted, and the list ends with them.
3. Choose the one you want back, and then **Restore**.

You can also open **Activity**, choose the line that says the meaning or example sentence was deleted, and choose
**Restore** there. If the word was deleted too, that brings it back as well.

A meaning comes back at its old place with its texts, pictures, example sentences and links to other words, and with
any changes that others made to it in the meantime. As with a word, some things may not come back: links to things that
no longer exist, and information that only FieldWorks Classic knows. If someone moved a meaning to another word after
you deleted it, it comes back there.

If you opened a **FieldWorks project directly** on this computer, there is no history, so a deleted meaning or example
sentence can't be restored. FieldWorks Lite says so before you delete it.

## Some text is gone or was changed. Can I get the old text back?

Yes, if you can edit the project:

1. Open the word, open its menu and choose **History**. For a text of a meaning or example sentence, select
   **See history of meanings and examples** there.
2. Choose the change that took the text away. It is red and crossed out there.
3. Choose **Undo this change**. FieldWorks Lite shows what will change. Nothing has changed yet.
4. Choose **Undo this change** again.

Only what that change did goes back. Newer changes in other fields stay, but a newer text in the same field is replaced.

To go back further, choose the change after which everything was right, and then **Restore this version**.
All fields of the word, meaning or example sentence go back to how they were then, so check whether you want
to lose a newer text in another field. That includes the text in [custom fields](/fw-lite/custom-fields). Only one
that your project didn't have at that time keeps its text.

Neither of them changes other parts: a word's meanings, example sentences and links to other words stay as they are now.
How to bring back a whole meaning or example sentence is described above. A link that was removed on its own can't be restored: link the word again. How to bring back a whole meaning or example sentence is described above. Removed pictures and translations come back, but none is deleted: delete those that you
don't want yourself. If something that should come back no longer exists, such as a deleted publication or custom field,
FieldWorks Lite lists it.

The result is a new change in the history, so you can undo it the same way.

If you opened a **FieldWorks project directly** on this computer, there is no history.

## How do I change the language of the app?

On the home screen, choose the button with the languages icon (文A) at the top right. Inside a
project, open **Help & more** at the bottom of the sidebar; the language is the last item. Each
language is listed under its own name. The app remembers your choice on that device.

If you have never chosen a language, the app starts in the language of your device as soon as
nearly all of the app is translated into it. Until then it starts in English. New texts that are
not translated yet are shown in English. You can always choose another language, even one that is
only partly translated.

## Is my work safe if my phone or computer breaks?

For projects on Lexbox, anything that has reached Lexbox is safe. You can install FieldWorks Lite on a new device,
log in and download the project again. A project that isn't on Lexbox is only on your device, so it isn't safe. Neither are changes
that haven't been sent yet, so open the project while you are online now and then. Open **Sync changes**
and check that it says **All changes on this device have been sent**.

## Something is missing or wrong in my project

Tell us right away at [lexbox_support@groups.sil.org](mailto:lexbox_support@groups.sil.org),
with the project name and what looks wrong. Until we reply, avoid editing the entries
that look wrong.

## Which font does FieldWorks Lite use for my language?

The one set for that writing system in FieldWorks Classic. You can't choose fonts in
FieldWorks Lite itself: change the font in FieldWorks Classic, sync, then close and reopen
the project in FieldWorks Lite.

Charis SIL and Times New Roman are exceptions. FieldWorks Classic sets them when nobody
chooses a font, so FieldWorks Lite keeps its own font and uses them only for letters its
own font doesn't have.

The font has to be installed on the device you are using. If it isn't, or if it has no
shape for a letter, FieldWorks Lite uses its own font or one from the device instead. Many
phones and tablets don't have special fonts, so text there can look different than on your
computer.

## My language is written from right to left. Does that work?

Yes. FieldWorks Lite writes Arabic, Hebrew and other right-to-left scripts from right to
left. It takes the direction from the code of the writing system, not from the
right-to-left setting in FieldWorks Classic. If the code doesn't name a script, the first
letter you type decides. The menus and buttons stay as they are.

## How do I remove a project from my device?

In the project list, right-click the project (on a phone or tablet, press and hold it) and
choose **Delete**. This removes only the copy on this device. If the project is on Lexbox, it stays
there and you can download it again. If it isn't, and you have no other copy, its words are lost. Changes that haven't synced yet are lost, so first open
**Sync changes** and check that it says **All changes on this device have been sent**.

If something that was typed or recorded here isn't saved in the project yet, a message says so before you
delete. Open the project first, and it is saved or you can finish it.

## I forgot my password

FieldWorks Lite uses your Lexbox password. Choose **Forgot your password?** on the
[lexbox.org](https://lexbox.org) login page ([more](/lexbox/get-an-account#forgot-your-password)).

## How do I report a problem or ask for help?

Inside a project, open **Help & more** in the sidebar, then **Feedback & support**. On the
home screen, it's in the ⋮ menu at the top right. From there you can choose **Get
support** to ask on the [community forum](https://community.software.sil.org/c/fwlite/48),
**Make a suggestion**, **Report a technical problem**, or **Send us a message** to email
[lexbox_support@groups.sil.org](mailto:lexbox_support@groups.sil.org). Telling us what
device you were using and what you were doing at the time helps a lot.

Include a screenshot or the exact text of any error. If support asks for your log file,
open **Troubleshoot** (in **Help & more** inside a project, or the ⋮ menu on the home
screen) and choose **Share log file**, or **Open log file** and attach it to your email.

## What is new after an update?

When an update brings something new, **What's new** appears in the sidebar of your dictionary
and at the top of the home screen, with the number of new things beside it. On a phone the
sidebar is hidden, so a blue dot on the menu button tells you to look there. Choose
**What's new** to see a short list. **Show me** takes you to the place in your dictionary,
and **Read more** opens a page of this guide.

Once you have looked, or chosen the ✕ on the home screen, it moves out of the way. You can
always open the list again: inside a project under **Help & more** in the sidebar, or on the
home screen in the ⋮ menu at the top right. The list works offline. The full history is behind its **Release notes** link.

## Is FieldWorks Lite finished?

Not yet. It is still being developed, and new things arrive regularly. If you hit a
problem with a project, please say that you are using FieldWorks Lite when you contact
support.
