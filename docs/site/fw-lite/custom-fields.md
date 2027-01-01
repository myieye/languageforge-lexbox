---
title: Use custom fields
sidebar_position: 3
---

import AppIcon from '@site/src/components/AppIcon';

Custom fields are fields that your team added to its project in FieldWorks Classic, for
example for a region or a speaker. If they are for text, FieldWorks Lite shows them on words,
meanings and examples, with the names your team gave them. You can change the text there
like any other text.

## Where are my custom fields?

They come after the other fields of a word, a meaning or an example. Which ones you see
depends on the view. To change it, select <AppIcon name="layers" label="view options" />
above the word list.

- **FieldWorks Lite** shows a custom field only where it has text. To fill in an empty one,
  select **More fields** below the word, meaning or example, and choose the field.
- **FieldWorks Classic** shows all custom fields for text, also the empty ones.
- A **custom view** shows the ones that are ticked in it. Views from before custom fields
  were shown have none ticked.

If a field is in FieldWorks Classic but not in FieldWorks Lite, someone probably needs to
press **Sync**. [How sync works](/fw-lite/how-sync-works) explains when.

## Choose and order them in a custom view

Managers can create and change custom views with **Manage views** in the view options.
In the form, the custom fields are under **Custom fields**, below the other fields. Tick the
ones you want. To change their order, use the arrow button beside a ticked field.

The **New word** window shows them too, if the custom view you are using has them ticked.

## Find words by their custom fields

**Search:** a search with 3 letters or more also looks in custom fields. If it finds any there,
select **more results** below the words. A line under each word names the field that matched.

**Filter:** to list words by one field, select the filter icon in the search box. Under
**Specific field**, choose the custom field, and then one of these:

- **Contains**: the field has the text you type, in any language.
- **Is empty**: the word lacks the text. This helps to find what still has to be filled in. For a
  field of meanings it says **Is empty in a meaning**: a word with two meanings is listed if one of
  them lacks the text, and a word without any meaning isn't listed. For a field of examples it says
  **Is empty in an example**.
- **Is not empty**: there is text or a recording.

A field is offered as soon as its text has been synced from FieldWorks Classic. If the field is
deleted there, the filter goes away and you see all words again.

## Which fields can't I change here?

- **Dates, numbers, lists and texts with paragraphs** are only in FieldWorks Classic. The form
  for custom views lists their names after **Only in FieldWorks Classic**.
- **The fields themselves**: adding, renaming and deleting a field is done in FieldWorks
  Classic. FieldWorks Lite follows with the next sync.
- **Text in a language that isn't in the project's lists** can be read, but only changed in
  FieldWorks Classic.

## What happens if someone deletes a field?

When a custom field is deleted in FieldWorks Classic, all text in it is deleted too, and the
next sync removes both from FieldWorks Lite. If you were typing in the field at that moment, a
message shows your text, so that you can copy it.
