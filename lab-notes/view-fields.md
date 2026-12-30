# Read-only fields in custom views

Design with a working prototype, on `claude/lab-view-fields`. It also judges two smaller wishes: languages per field, and hiding a language whose box is empty. Status: read by a critic. **[The specification at the end](#11-specification) wins** over everything above it.

| Wish | Verdict |
| --- | --- |
| Fields that a view shows but doesn't let people edit | **Build now.** The storage and the screens work in the prototype |
| Languages chosen per field | **Don't build.** Decided against in the design of custom views |
| Hide a language whose box is empty | **Don't build now.** Too little asked for, and it needs new screens |

## 1. Is it wanted?

**Read-only fields: yes.** In upstream issue 1985 (closed, custom view data model) the team made a view's fields objects instead of names "so we can add metadata in the future (readonly, show-if-not-empty, etc.)". It proposes to do this in the view instead of with permissions per field. The model in the code names `IsReadOnly` first among its future possibilities. Users ask for it too.

People may expect a permission and get guidance. The words on the screen must not promise protection.

**Languages per field: no.** The same issue says: "Custom views will not support per field writing system visibility, if that is desired then that would fit better with tasks." A comment in the code still lists it as a possibility, but nobody has taken the decision back. If they do, see "Room for more".

**Hiding empty languages: not now.** The issue's "show if not empty" is about whole fields, not languages. Somebody has to be able to fill in the empty box, so it needs a "more languages" button in every text field, and rules for recordings, the new word window, and a box that is emptied while typing. Choosing the view's languages solves most of it today.

## 2. Stored format

**Decision: three new optional members on the two changes that exist. No new change type.**

```json
{"$type":"EditCustomViewChange", "Name":"…", "EntryFields":[{"FieldId":"note"}], …,
 "ReadOnlyEntryFields":["note"], "ReadOnlySenseFields":[], "ReadOnlyExampleFields":[]}
```

| Stored for good | |
| --- | --- |
| Members | `ReadOnlyEntryFields`, `ReadOnlySenseFields`, `ReadOnlyExampleFields` on `CreateCustomViewChange` and `EditCustomViewChange`: lists of field ids, the same ids as in `EntryFields` and the others |
| Left out | "Unchanged" in an edit, "none" in a create. An empty list means "none" |
| Change types, tables, columns, migrations | none |
| Model version | one, which lists both changes again. It is 5 here and provisional: whoever merges takes the next free number |

The rules:

1. A mark counts only for a field that the view shows. A field that is hidden loses its mark.
2. A field in `EntryFields` never carries the mark itself. In the model it does (`ViewField.IsReadOnly`), because a snapshot can be rebuilt and a change can't.
3. An edit that doesn't touch the marks leaves them out, so it can't undo somebody else's.
4. A view without marks is stored byte for byte as today when it is created. An edit then has no new member either.

### Why not `{"FieldId":"note","IsReadOnly":true}`

That is the obvious format, and what the team had in mind. **It loses data on devices that haven't been updated.** Since the release of December 1 an app keeps members that it doesn't know, but only those on the change itself. It reads a field into its own class, which drops anything else. The app stores its shortened copy and never downloads the change again. After its update that device would show the field as editable for good, while others show it as read-only. A device that gets the change from it directly would have the same gap.

Tried with the change classes of the December 1 release on the Harmony package it was built with: `"readOnlyEntryFields":["note"]` on the change was still there after storing, `"isReadOnly":true` inside the field was gone.

### Compared

| | Members on the changes (chosen) | Inside each field | A change type of its own |
| --- | --- | --- | --- |
| An old app receives it | Keeps it, applies it after the update | **Loses it for good** | Keeps it, applies it after the update |
| An old app edits the view | Marks stay | **Marks are gone for everyone** | Marks stay |
| FwHeadless must be updated first | No | No | Yes: it stops the FieldWorks sync at a type it doesn't know |
| One save in the form | One change | One change | Two changes |
| New permanent names | 3 members | 1 member | 1 type and its members |

### Which app does what

| App | Shows a view with marks | Edits and saves it |
| --- | --- | --- |
| Before December 1 | As today, every field editable. Loses the marks for good on that device | Marks stay for the others |
| December 1 and later | As today. Keeps the marks, and applies them after its update | Marks stay on the fields it leaves in the view. A field it takes out and puts back in a later save has lost its mark |
| With this feature | Read-only | Writes the marks if they changed |

Today's stored views have no marks and need nothing.

**Needs `claude/keep-unreadable-changes` (#267).** An old app stores an unknown member as the server sent it, with a small first letter. Only #267's Harmony reads names whatever their capitals.

### Two managers at the same time

As for the rest of a view, the later edit counts. A rename doesn't touch the marks, so one manager can mark fields while another renames the view, in either order. When both change the marks of the same part (word, meaning or example), the later list counts as a whole.

### Room for more

Each new setting of a field gets members of its own beside these, such as `OnlyWithTextEntryFields`, with the same rule that left out means unchanged. An app that knows read-only but not the newer setting then leaves the newer one alone. Every such addition needs one model version that lists both changes. One general "settings per field" object was rejected: an app that knows the object but not a new setting inside it would drop that setting again.

## 3. What read-only means

**One rule: it protects what is there. It guides, it doesn't forbid.**

| Where | What happens |
| --- | --- |
| Text | Can be selected and copied, not typed in |
| Pickers, lists, links to other words | Show their values. No list opens, nothing can be added, removed or moved. Following a link works |
| Pictures | Can be opened and downloaded, not added, replaced or deleted. The caption is part of it |
| Recordings | Can be played and downloaded, not recorded or deleted |
| Complex forms of a meaning | Follow the field of the word, as they do for showing |
| Add, move and delete a meaning or example | Works as long as one of its shown fields can be edited. If all are read-only, these buttons go away too |
| New word, new meaning, new example | **Every shown field can be filled in,** also a read-only one. Otherwise a required text could block adding anything. Once it is added, the marks count |
| Editing a linked word in its own window | That window shows all fields, but the marks count there too |
| Tasks | A task for a field that is read-only in the current view isn't offered. (Tasks for hidden fields still are, as today.) **Not in the prototype** |
| Deleting a word, merging, restoring from History | As today. These work on whole words and aren't editing a field |
| Comments | As today. Commenting on a field that you can't change is a good use of this |
| Plugins | As today: they get the data and not the view |
| Sync with FieldWorks | Not involved. Custom views never go there |
| A project opened from FieldWorks | Has no custom views, so nothing changes |
| Someone who can't edit at all | Everything is read-only as today, and without the lock, because the view isn't the reason |

**Anyone can switch to another view and edit the field.** That is intended. Together with the default view, most people never see an editable field that their manager didn't mean for them.

**The screen says why.** A small lock behind the field's name opens: *The view "Translators" shows this field, but doesn't let you change it. To change it, choose another view.* It is a button and not only a tooltip, so it works on phones and with a screen reader.

## 4. One place

Every field is wrapped in `Editor.Field.Root` with its id. That component now looks the id up in the current view. **The basic editors ask it** (`useFieldReadonly` in `field-root.svelte`), in addition to the `readonly` that they are told. The word, meaning and example editors know nothing about it, and neither does a new field.

- Asked by: the four text editors, `Select`, `MultiSelect`, `ItemList` (all links between words) and `PicturesEditor`. Recordings are inside the text editors.
- Custom fields use the same basic editors, so they should obey without a change. That is from the code, not tried. Variants need one, see the critic's section.
- The lock is shown only if an editor was really blocked by the view.
- **The test finds the fields by itself:** it opens a word in Classic, which shows every field, makes a view with all of them read-only, and looks for anything editable. A new field with an editor that doesn't ask fails there.

Rejected: `readonly={…}` at each of about 20 fields, because one is forgotten sooner or later. Rejected: turning off a whole field with `inert`, because then nobody can copy, play or open anything. Rejected: refusing the save, because then people type first and lose it afterwards.

## 5. For managers

In the form for a custom view, each selected field has a button behind it that says **Can be edited** or **Read-only**, and changes when pressed. Unselected fields have none. On a phone it stands at the right edge of the same row. There is no other new screen.

"All read-only" in one press was left out. It can come when somebody with a long list asks.

## 6. Risks

| Risk | Test | State |
| --- | --- | --- |
| The stored format changes by accident | `TheStoredFormat`, `AViewWithoutReadOnlyFields_IsStoredAsBefore` | done |
| An old app edits the view and wipes the marks | `AnOldAppEditsTheView_TheMarksStay`, with the text that such an app stores | done |
| An old app loses the marks, or doesn't pass them on | `AnOldApp_KeepsSyncing_AndPassesTheMarksOn` (imitated) | done |
| The marks aren't applied after an old app's update | `WhatAnOldAppStored_IsReadOnlyAfterItsUpdate`, from version 2 and the one before, for a create and for an edit | done |
| Devices differ after concurrent edits or a replay | `TwoManagersOffline`, both orders | done |
| An editor doesn't obey, now or later | `every field can be made read-only, and says why` | done |
| Everything becomes read-only by mistake | `the same fields can be edited when the view says nothing` | done |
| Nothing can be added, because a required text is read-only | `a new meaning can have a read-only field` | meaning done; word and example: builder |
| The form drops marks or ids that it doesn't know | `a manager makes a field read-only`, on a computer and a phone | done |
| Typed text is lost when the view changes to one where that field is read-only | `what is being typed is saved when another view makes its field read-only`, for a plain and a formatted text | done; during a recording: builder |
| The window for a linked word gets around the marks | Playwright: open a linked word from a read-only view | builder |
| A task offers a read-only field | Vitest for the list, Playwright for a view switch while a task is open | builder |
| Custom fields and variants don't obey | The same "every field" test on the combined branch | builder |
| Somebody takes it for protection | Words in the form and the guide; ask testers | builder |
| Another branch takes the same model version | `VerifyModelVersions` conflicts in the merge | known |

Eight faults were put in on purpose, and a test failed for each: "left out" meaning "none", each of the two changes missing from the model version, four editors not asking (`Select`, `RichWsInput`, `PicturesEditor`, `ItemList`), and marks that count in the window for a new meaning. The first version of the update test missed one of them and was made stricter.

## 7. Build order

1. **`claude/view-read-only`** on `claude/default-view`: the first commit of this branch (storage). The default view isn't needed for it, #267 is. Based there only so that the model versions don't clash.
2. **`claude/view-read-only-screens`** on `claude/default-view-screens`, with 1 merged in: the second commit, plus tasks, the tests marked "builder" and a paragraph in `docs/site/fw-lite/views.md`. Try it once with a real backend.
3. **For the combined branch:** a lab branch with the next free model version. Conflicts today are the version list and its verified file, the generated types setting, `select`, `multi-select`, `multi-ws-input`, `ItemList`, `EntryEditor` and the translations. By hand there: `CustomViewCustomFields.svelte` needs the same button, `resolveCustomFields` and `withCustomFields` must pass the mark on, and `OverrideFields` must keep dropping it.

The server can be updated before or after the apps.

## 8. Not done or not tested

- Tasks, the user guide, and the tests marked "builder".
- A real backend, a real device, two real apps, and the whole test suites.
- Seven tests in `tasks.test.ts` fail here with and without this branch's code. The reason wasn't looked for.
- Morph type: on this base it can't be changed for an existing word, so its lock isn't tested.

## 9. For the critic

1. Is "every shown field can be filled in for something new" right, or should a new word leave out read-only fields that aren't required?
2. Should the buttons for adding and deleting go away when everything is read-only, although the mark is on fields?
3. Is a lost mark acceptable when an old app takes a field out and puts it back in two saves?

## 10. Critic

**Verdict: the format is ready to build.** No name or shape in it had to change. Two faults in *when* the marks are written are fixed here, because each of them lost another manager's marks. One hole was found in the "one place".

### What real releases do

A change of each kind was given to the real code of four releases: receive, replay everything, edit the view, pass everything on.

| Release | Member on the change | Mark inside a field | A type it doesn't know |
| --- | --- | --- | --- |
| December 1, 2026 | **Kept**, passed on, and still there after an edit of its own | Lost | Kept |
| November 26, 2026 | **Lost** | Lost | Kept |
| October 28, 2026 (.NET 10 code, run on .NET 11) | **Lost** | Lost | Stops syncing |
| August 4, 2026 (the same) | **Lost** | Lost | Stops syncing |

- The first claim is right: a mark inside a field is lost for good, in every release.
- **The counter-claim, that members survive in every release, is wrong.** Only December 1 and later keep them. Custom views have been in releases since April, so there are eight months of releases that lose them, as section 2 says.
- That is acceptable. Lexbox keeps the full change, so only the device that hasn't been updated is affected, and what it lacks is guidance. It is put right the next time somebody changes the marks of that part. A type of its own would survive in the November releases, but older ones and FwHeadless stop syncing at it. That is worse.
- Such a device can hand its shortened copy to others by folder or Wi-Fi once it is updated. That is so for every member that is ever added, and isn't a reason against this one.

### Changed

| Fault | Now | Test, seen failing first |
| --- | --- | --- |
| **Hiding a marked field wiped another manager's marks.** Fewer fields had a mark afterwards, so the whole list was sent | The list is left out if the marks of the fields that are still shown are the same. The field that goes loses its mark by itself | `HidingAMarkedField_KeepsWhatAnotherManagerMarked` |
| **Saving a form that was opened before a sync wiped the marks that had arrived.** They were compared with the view as it is now, not as the manager saw it | `UpdateCustomView(customView, before)`: the form gives the view that it opened | `ARenameInAFormOpenedBeforeASync_KeepsTheMarksThatArrived` |
| "A new field with an editor that doesn't ask fails" is not true for what is behind a closed menu | A test that opens the menu of a link. With the links left editable it fails, and `every field can be made read-only` still passes | `a link in a read-only field can be followed but not removed` |

The name, base and field lists of an old form still win as a whole, as before this feature.

### Kept, after an attack

- **"Unchanged" and "none".** Left out and `null` are the same: unchanged in an edit, none in a create. `[]` is none. 25 random histories on three devices, with older apps and old forms among them, ended the same everywhere and after a replay (not committed).
- **Marks for fields that aren't shown** are ignored, and so are unknown ids, `custom-…` ids of a deleted field and double ones. Nothing remembers them: a field that comes back has no mark (`MarksOfFieldsThatAreNotShown_AreIgnored_AndNullMeansLeftOut`). A custom field that only gets a new label keeps its id, and so its mark.
- **Two managers who mark different fields of one part offline:** the later list wins. The field lists work the same way. A change per field would cure it, but then a view would be stored in two ways.
- **One map from field to settings instead of lists: no.** An app that knows the map but not a new setting inside it drops the setting when it reads the change (tried). A member of its own is kept (`ALaterSettingIsKept_ButTheShapeOfTheListsIsForEver`). Three more members per setting is the price, and there won't be many.
- **The default view (#333)** follows the same rule: a member that is left out means unchanged. There, `null` is a value of its own ("no default"), and is always written. Here nothing needs that, because `[]` says it.
- **ADR 0003, rule 6** is met: both changes have the members, and one model version lists both.
- **#267 is really needed.** An app without it leaves the marks that an older app stored unread, because of the small first letter. This must not be released before it or without it.
- **Restoring a view** isn't possible today; restoring from History is for words. If it comes, it must save the older *view* with `UpdateCustomView`, and never send an older *change* again: what that change left out would then mean something else.

### As a user

- **"Read-only only when it is already filled in": nobody was found who asks for it.** The public issue and forum topic want limits by field. It also has a trap: the first letter that is saved locks the box, typing mistake included. Don't build it now. There is room: a later list such as `FillableEntryFields`, for fields that are *also* in the read-only list. An app that doesn't know it then keeps the field read-only, which is the safe side.
- **By language is the likelier next wish:** somebody who fills in one language of the gloss, but must leave the other one alone. This feature can't do that. There is room for it too, as lists beside `Vernacular` and `Analysis`.
- **A new word** can be added in a view where everything is read-only (now tested). After that the marks count, so a typing mistake in it can only be corrected in another view. The lock says so. Acceptable.
- **Tasks** still let people edit a read-only field. Section 3 is right that they must not be offered. That has to be done before a release.
- **Switching the view** is explained by the lock, and what is being typed is saved.

### As a maintainer: is one place enough?

For the fields, yes. Whole meanings and examples need the second place that they have, in `EntryEditor`.

| | Obeys? |
| --- | --- |
| Text, pickers, recordings, pictures with their caption, links between words | Yes |
| Order, move and delete of a meaning or example | Only when every shown field of it is read-only. As designed |
| **The types of a variant** (on the combined branch) | **No.** Their menu in `VariantLinks` looks only at its own `readonly`. It has to ask `useFieldReadonly`. Read in the code, not run |
| Custom fields | Should. Read in the code, not run |
| The word's own window | Yes, by the code. It opens from the Activity view and a task's list, not from a link |
| Deleting or merging words, restoring, plugins | No, on purpose |

So the rule for a new editor is: whatever offers a change, also inside a menu, asks `useFieldReadonly`, and its test opens the menu.

### The questions of section 9

1. **Yes, every shown field** can be filled in for something new. Leaving some out would hide the reason.
2. **Yes, the buttons go** when everything is read-only. While one field can be edited, deleting stays possible, as for a whole word, and still asks first.
3. **Yes, acceptable.** Remembering marks of hidden fields would need a new column, for a rare case that one press repairs.

### Not tested

The form with a real backend, two real apps, a phone, FwHeadless, and the combined branch. The old releases ran as their real code inside a test, not as installed apps. No CI has run.

## 11. Specification

**Permanent from the first release:**

1. `CreateCustomViewChange` and `EditCustomViewChange` have three optional members: `ReadOnlyEntryFields`, `ReadOnlySenseFields`, `ReadOnlyExampleFields`.
2. Each is a list of strings: field ids, spelled as `FieldId` is in the list of the same part, `custom-<definition id>` included. The order means nothing. **They never hold anything else:** an app can't read the whole change if they do.
3. Left out or `null`: in a create none, in an edit unchanged. `[]`: none.
4. An edit is applied in this order: the new field list replaces the old one; the marks are the list in the change, or without one the marks that the view had; a mark whose field isn't in the new field list is dropped and not remembered.
5. The mark is never written inside `EntryFields`, `SenseFields` or `ExampleFields`.
6. Of two edits at the same time the later one counts, for each of the three lists on its own.
7. One model version lists both changes. The number is given at the merge; once released it stays.

**Rules for writing** (can be changed later, but breaking them loses marks):

8. A create leaves out empty lists.
9. An edit sends a list only if the manager changed a mark: compare with the view as the form opened it, and only for fields that are still shown.
10. Only ids of shown fields are written. Ids that the app doesn't know, and their marks, are kept.

**Later settings of a field** get members of their own, with rules 2 to 7 and a model version that lists both changes. A setting that only softens read-only leaves the field in the read-only list as well.

**Not permanent:** `ViewField.IsReadOnly` (it is only in snapshots, which can be rebuilt with a new model version), `UpdateCustomView`, the screens, and everything in section 3.

**Before a release:** #267, tasks, `VariantLinks`, the user guide, and the tests marked "builder" that are still missing.
