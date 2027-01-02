---
title: Choose which fields you see
sidebar_position: 3
---

import AppIcon from '@site/src/components/AppIcon';

A **view** decides which fields FieldWorks Lite shows, and what they are called. It changes
only what you see. Nothing is removed from the dictionary.

Every project has two views:

- **FieldWorks Lite** has simple names and the most common fields.
- **FieldWorks Classic** has all the fields, with the names that FieldWorks Classic uses.

A project can also have **custom views**, which its managers make for the team.

## Change your view

1. Select <AppIcon name="layers" label="view options" /> above the word list.
2. Choose a view under **View**.

FieldWorks Lite remembers your choice for this project on this device. Nobody else's view
changes.

## Go back to your project's view

A manager can choose a view for the whole team. In the view options it says **Project
default** behind its name. Choose that view to go back to it. From then on you follow the
project again: when a manager sets another default, you get that one.

If no view says **Project default**, there is none. You then start with **FieldWorks Lite**, or with the view that
you chose when the app asked **How should your dictionary look?**

## A field has a lock {/* #read-only-field */}

The view shows this field, but doesn't let you change it. A manager set it up that way. You
can still copy the text, play recordings and open pictures. Select <AppIcon name="lock-outline" label="Read-only" />
to see which view it is.

- **Do you need to change the field?** [Choose another view](#change-your-view), for example
  **FieldWorks Classic**.
- **Are you adding something new?** You can fill in every field of a new word, meaning or
  example. The lock appears once it is added.
- **Is a task missing?** Tasks for read-only fields aren't in the list. Choose another view
  to see them.

## The heading isn't the same as the word {/* #display-as */}

The heading shows the word as the dictionary displays it. If your view has no **Display as**
field, a grey line under **Word** shows that form where it differs. Neither of them is a
mistake. To change the displayed form, choose a view that has **Display as**.

## Choose the default view for your team {/* #default-view */}

For managers of projects on Lexbox.

1. Select <AppIcon name="layers" label="view options" />, then **Manage views**.
2. Choose a view under **Default view**. It is saved at once.

People get the new default the next time they open the project after their device has
synced. Nothing changes while they are working, and that goes for your own screen too.

Anyone can still choose another view. **Someone doesn't get the default?** Then they have
chosen a view themselves on that device. Ask them to choose the one that says **Project
default**. If no view says that, their app needs to sync or to be updated first.

If you delete the custom view that is the default, people see the view that they started
with, usually **FieldWorks Lite**, until you choose another default.

## Make a custom view

Managers can make as many views as the team needs, for example one with only the word and
its recording.

1. Select <AppIcon name="layers" label="view options" />, then **Manage views**.
2. Choose **New custom view**, give it a name, and select its fields and writing systems.
3. Choose **Create view**.

Everyone in the project can choose it. To give it to everyone who hasn't chosen a view, make
it the **Default view**.

## Show a field without letting people change it {/* #make-read-only */}

For example, the people who record words can see the gloss but not change it by mistake.

1. Select <AppIcon name="layers" label="view options" />, then **Manage views**.
2. Select <AppIcon name="pencil" label="Edit" /> next to the custom view.
3. Next to the field, open the list that says **Can be edited**, and select **Read-only**.
4. Choose **Save view**.

This guides people, but it doesn't protect the field. Anyone can choose another view and change
it there. They can also still delete whole words, or restore an older version.

A word that has only a recording or a photo can still be written down, also when **Word** is
read-only. Once you leave the word, its text is read-only too.

People need an up-to-date FieldWorks Lite. In older versions the field can still be changed.

If every field of a meaning or example is read-only, people can't add, move or delete
meanings or examples in that view either.
