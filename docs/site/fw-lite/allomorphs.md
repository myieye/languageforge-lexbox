---
title: See and add allomorphs
sidebar_position: 3
---

import AppIcon from '@site/src/components/AppIcon';

An allomorph is another form of the same word or affix, such as *im-* beside *in-*.
FieldWorks Lite can show the allomorphs that an entry has in FieldWorks Classic, and add new
ones. You can't change or remove them in FieldWorks Lite.

## Where do I find them?

1. Open a FieldWorks project that is on your computer. It is listed under **Classic
   FieldWorks projects** on the home screen.
2. Select <AppIcon name="layers" label="view options" /> above the word list, then under
   **View** choose **FieldWorks Classic**.
3. Open an entry. Its allomorphs are listed under **Allomorphs**.

## Can I search for them?

Yes. In a **Classic FieldWorks Project**, search finds an entry by its allomorphs too, in both views, and
so does the check for similar words when you add a new one. The project from Lexbox doesn't know
them, so search doesn't find them there.

## I don't see the field

- You are using the **FieldWorks Lite** view.
- You opened a project that you downloaded from Lexbox. Allomorphs aren't shown there yet, but they are
  safe in the FieldWorks project.

If it says **Couldn't load the allomorphs**, choose **Try again**. Nothing is lost.

## What do the lines say?

The allomorphs are in the same order as in FieldWorks Classic. Each line shows:

- **The form**, in each of your writing systems.
- **Where it is used**, for example `/ _ [V]` for "before a vowel". FieldWorks Classic calls
  this an environment. If your project gives the environment a name, that is shown too. For an
  infix, this includes its position.
- **Its morph type**, if it isn't the same as the entry's.
- **Abstract**, if it is marked as an abstract form.

A line that says **Affix process** is a rule that makes the form. A line that says **(no form)**
has nothing filled in.

## Add an allomorph

1. Under **Allomorphs**, choose **Add allomorph**.
2. Type the form. You can type an affix with or without its hyphen.
3. Choose **Add allomorph**.

The new allomorph goes to the end of the list, with the same morph type as the lexeme form.

:::warning[You can't undo this in FieldWorks Lite]
Check the form before you add it. Afterwards you can only change or remove it in FieldWorks
Classic.
:::

A new allomorph has no environment, so the FieldWorks parser may use it anywhere. If it is
only used in certain places, open the entry in FieldWorks Classic and set its environment
there.

### When is it not possible?

Some allomorphs have to be added in FieldWorks Classic, and FieldWorks Lite then says so:

- **The lexeme form is only used in certain environments.** The FieldWorks parser could prefer
  the new allomorph, and then no longer recognize words that use the lexeme form.
- **The morph type needs more than a form.** An infix, for example, needs a position. This is
  also true for circumfixes and some rare types.
- **The form is a pattern,** such as `[C][V]`.

Fill in the lexeme form first, in every writing system that you want to use for the allomorph.

## How do I change or remove one?

Do that in FieldWorks Classic, in the entry's **Allomorphs** section.

In the Classic view, an entry with allomorphs can't change between a bound and an unbound morph type,
because the FieldWorks parser could then miss some words. The Lite view and projects downloaded from
Lexbox don't know the allomorphs, so there it is still possible.
