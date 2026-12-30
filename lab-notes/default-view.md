# A manager sets the default view of a project

Design with a prototype of the storage. Status: not reviewed. No screens are built.

## Is it wanted?

Yes, but the team put it off, so it needs a go-ahead before it is released.

- Upstream issue 1050 (open since 2024, FW Lite, vNext) asks for exactly this: a manager's default view, synced to everyone, so that people with little computer experience get the right view. A comment there also wants views per role or person.
- Upstream issue 1985 (closed, custom view data model) first planned a `DefaultAsOf` date on the view. Its decisions of February 2026 left that out for now: it can't make a built-in view the default, and default views and assignments "need separate classes". That is a postponement with a direction, not a rejection. This design follows the direction.

Out of scope: views for a role or a person, filters in a view, and locks. They come later and must fit.

## 1. Stored format

**Decision: a small record `ViewAssignment`, written by one change type `SetViewAssignmentChange`. The record for everyone has a fixed id.**

| Stored for good | Value |
| --- | --- |
| Change type | `SetViewAssignmentChange { ViewId }` |
| Record type | `ViewAssignment { Id, ViewId }` |
| The id for "everyone" | `7a82333b-75cd-41cc-ace5-1a9652551cb8` |
| `ViewId` | the id of a custom view, `"FwLite"`, `"FieldWorks"`, or null for "none" |
| Model version | one, listing one change type. It replays only what was skipped; no rebuild of the project |

The rules:

1. **The later one wins.** The change does nothing else, whatever happened to the view.
2. **No delete change.** Null takes the view away. A record that can't be deleted has no "deleted or not yet there" case either.
3. **`ViewId` may name a view that is gone, or that this version doesn't have. Then there is no default.** The storage keeps the id; whoever shows a view applies this one rule.
4. **The record is looked up by its id, never by listing records.** So a later version can write records for a role or a person, and this version won't take one for everyone's default.

`ViewId` is text because the two built-in views have no record. These two names are already stored for good, as the base of every custom view, and the viewer uses the same ids. A future built-in view then needs no new type, and an app that doesn't have it falls back to rule 3 instead of failing to read the change.

### Compared

| | Record + set change (chosen) | Property on `CustomView`, in the edit change | Something that exists |
| --- | --- | --- | --- |
| Older apps | Keep the change unread and pass it on. They work as today | An older manager app that saves the view sends the whole view without the property and wipes the default | Would show it as a strange extra view |
| Two managers offline | One record, the later one counts | Two views are both "default". The newest date would have to decide | |
| Built-in view as default | Yes | No: there is no record to put it on | |
| The view is deleted | Rule 3 | The default goes with it | |
| New permanent things | 1 change type, 1 model version | 0 types, but still 1 model version, because older apps applied the change without the property | 0 |
| Role or person later | Another id, same record | Needs a separate record anyway | No |

"Something that exists" means a custom view with a fixed id that points to another view. No existing change has a member for that, and putting the target in the name is a hack that every old app would show. The project data on the device isn't synced, and project settings on the server don't work offline or between two devices.

Also rejected:

- **A set and a delete change.** Null says the same with one type fewer.
- **A reference to the view, so that Harmony clears it when the view is deleted.** That adds a rule to the replay for something the screen can see for itself. It would also need a second rule for "set after the view was deleted".
- **A dynamic change (#109).** Nothing is copied from the view, so nothing can go stale. This doesn't wait for #109 and needs nothing from it.
- **Members for role, person or lock now.** Nobody has decided what they mean, and what is stored can't be taken back.
- **A fixed guid for each built-in view.** It adds two more magic ids where stored names exist.

### How later features fit

- **A role or person:** the same record with another id, and a new member that says for whom. Needs its own model version. Tested here: this version keeps such a change with its unknown member, and doesn't treat it as the default.
- **Lock:** its own change type on the same record. `SetViewAssignmentChange` touches only `ViewId`, so an older manager app that picks another default doesn't remove a lock.
- **Filter:** belongs to the view, not here.

### Sync

- **FieldWorks:** never involved. The record is in no snapshot of the sync, and a sync with a default view set counts no changes (tested).
- **FwHeadless must be updated before any app that writes this.** With #267, a server that finds a change it can't read stops the sync with FieldWorks for that project until it is updated. So a mere default view would stop it. Nothing is lost, but the usual release order isn't optional here.
- **Very old apps,** from before unknown changes were kept, have the problem they have with every new change type. No released build was run.
- **Order of model versions:** the prototype uses 4, because its base has 3. On the combined branch 7 is the reviewed mark, so this would be 8. The number is provisional: a build of this branch must never open a real project.

## 2. Who gets it

**One rule: your own choice, or else the default, or else Lite.**

```ts
view = find(ownChoice) ?? find(defaultViewId) ?? FW_LITE_VIEW;
```

**A choice can be told from no choice.** The viewer stores `project:<code>:currentView` only when somebody picks a view: in the view picker, with "Use", or by creating a view. Nothing is stored for someone who never did. Before custom views existed, an older viewer stored the view at every start, but under another key that isn't read any more. (Read in the code and its history.)

**Picking the view that you would get anyway removes your own choice.** That is the way back to the default, without an extra button or a second entry for the same view. It also helps somebody who tried Classic and went back to Lite: they still get the manager's default later. The price: you can't pin the view that is the default today. If the default changes later, you get the new one once, and picking your view again then sticks.

| Situation | What happens |
| --- | --- |
| Never chose a view | Gets the default at the next opening of the project |
| Chose a view | Keeps it, also when the default changes. A stored "Lite" from before this feature counts as a choice |
| The default changes while the project is open | Nothing moves until the project is opened again. Fields must not disappear under somebody who is typing, and edits to a custom view arrive the same way today. A manager's own device follows at once |
| The default view is edited | As for every custom view today: at the next opening |
| The default view is deleted | Lite, unless a manager sets another. Somebody who had chosen the deleted view gets the default |
| New device, or project downloaded again | The default, because it comes with the project. If the device still has a stored choice for that project code, that one |
| Readers and commenters | Get the default and can choose for themselves, as they can today |
| FieldWorks project opened directly | No default and no way to set one, as with custom views. Lite, or the person's choice |
| Paratext extension | Shows the same viewer, so the same rule. It has a data folder of its own, so a choice made in the FW Lite app doesn't count there, and the default helps more. The extension's own small windows don't use views |
| Plugins | Get the data and not the view, so nothing changes. A word that a plugin opens in FW Lite shows in the current view |
| App without this feature | Lite, or the person's choice, as today |

**Loading:** three things arrive one by one: the stored choice, the custom views and the default. Until all three are there, the screen must not show Lite first and then jump. Load the views and the default together, and hold the editor and "New word" back until then. If loading fails, use Lite.

**Existing limits that this makes more visible,** not changed here:

- A choice belongs to a device and a project code, not to a person. Two people who share a phone share it.
- A FieldWorks project and a Lexbox project with the same code share one stored choice.

Rejected:

- **Everyone switches when the manager sets a default** (issue 1050 can be read that way). It takes away a choice somebody made on purpose, and would repeat with every change.
- **Copy the default into the person's choice once.** Then nobody can tell the two apart later, and a manager can't correct a wrong default.
- **A message when the default is applied.** Everyone would see it at the first opening, and the people it is for don't know what a view is. The label in the picker is enough. If testers are confused by a view that changed overnight, add one then.
- **An extra "Follow the project" entry in the picker.** Two entries that show the same view are hard to explain.

## 3. Who may set it

**Managers only,** with the check that custom views have (`AssertManagerRoleForCustomViewWrite`), and the control is hidden for others.

This guides people, it doesn't protect anything:

- The app knows the role from the last successful sync. Somebody who was just promoted has to sync first. Somebody who lost the role can go on setting it until then, and the change counts.
- The server doesn't look inside a commit, so a changed app of a commenter or editor could set it. If the server gets rules per kind of change, `SetViewAssignmentChange` belongs with custom views: managers only.
- Two devices that sync directly don't check roles at all.

The harm is small: anyone can pick another view, a manager can set it back, and the activity says who did it.

## 4. Screens

**For managers, in the dialog that now says "Manage custom views".** The dialog lists only custom views, so a "make default" button per row couldn't offer Lite and Classic. Instead, one select at the top:

> **Default view** [ FieldWorks Lite ▾ ]
> People see this view until they choose another one on their device.

- It offers Lite, Classic and all custom views, and saves at once. A status line says "Default view changed. Others get it when they next open the project." No question first, because choosing again undoes it.
- The select shows Lite when nothing is set. There is no "none" to choose: for users it is the same as Lite. Choosing Lite stores Lite.
- If the default view was deleted, the select shows Lite and says "The default view was deleted."
- The view's row gets a "Default" badge beside "Current".
- Rename the button and the dialog to "Manage views", because a manager who only wants Classic for everyone won't look under "custom".
- "Each person chooses which view they use" becomes "Everyone can choose another view."
- Deleting the default view adds a line to the existing question: "This is the default view. People who haven't chosen a view will see FieldWorks Lite."

**For everyone, in the view picker:** the default view has the words "Project default" behind its name, always readable and not only on hover. That shows where it comes from and what to pick to get back. If nothing is set, no label.

**On a phone** the dialog is already a drawer. The label goes above a full-width select, and the picker entry may wrap to two lines.

**Activity:** "Set the default view: ‹name›", and "Removed the default view" for null. Built-in views by their translated name, a deleted view by its last name.

Docs: the user guide has no page about views yet, only mentions on other pages (such as custom fields, on their branches). Add a short one that covers the default, and fix the old button name where it occurs.

## 5. Risks

| Risk | Test | State |
| --- | --- | --- |
| The stored format changes by accident | `TheStoredFormat`, and the verified files | done |
| Devices differ after concurrent changes, or after a replay | `TwoManagersOffline_TheLaterOneCounts`, `EveryOrderOfArrival_GivesOneAnswer` | done |
| Deleting and setting the view at the same time | `TheViewIsDeletedByOneAndMadeTheDefaultByTheOther`, both orders | done |
| An older app stops syncing, loses the change or doesn't pass it on | `AnOldApp_KeepsSyncing_AndPassesItOn` (imitated, no released build) | done |
| The change isn't applied after an older app is updated | `WhatAnOldAppStored_IsTheDefaultAfterItsUpdate`, from version 2 and from the one before | done |
| A later record for a role is taken for everyone's default | `AnAssignmentForSomebodyElse_FromALaterVersion_IsNotTheDefault` | done |
| It reaches FieldWorks, or counts as a difference | `DefaultViewSyncTests` | done |
| Somebody without the role sets it | `OnlyManagersSetIt_AndEveryoneReadsIt` | done |
| An id that nobody has is stored | `AViewThatDoesNotExist_IsRefused` | done |
| A server without this type stops the FieldWorks sync | #267 tests that in general. Add this type to its test, and put the order in the release notes | builder |
| Somebody's own choice is overwritten | Vitest for the view service: own choice, default, Lite, and each of them missing or deleted | builder |
| Lite flashes, or "New word" opens with the wrong fields | Vitest with slow loading in every order; Playwright with a delayed API | builder |
| Text being typed is lost because a field disappears | Playwright: the default arrives by sync while a field has unsaved text | builder |
| Picking the default stores it as a choice, or the reverse | Vitest: pick the default, change the default, reopen | builder |
| A field is hidden in the word but shown in the new word window | #135's tests, run once with a default instead of a chosen view | builder |
| FieldWorks projects ask for a default and fail | Vitest with custom views switched off; once by hand with a FieldWorks project | builder |
| Two branches take the same model version | `DataModelSnapshotTests` conflicts in the merge | known |

## 6. Build order

1. **#267 `claude/keep-unreadable-changes`** is the base for the storage. It brings the rebuild (version 3), and keeps and passes on what an app can't read. The prototype is cut from it.
2. **`claude/default-view`** on #267: this prototype, plus the app layer (`MiniLcmJsInvokable`, generated types, demo API), the activity line, and the missing entry in `diff-entity-coverage.test.ts`. No screens.
3. **`claude/default-view-screens`** on 2, with **#135 `claude/field-registry-views`** merged in. Without #135 the new word window ignores the view, and the default fails at the first new word. The two merge without conflicts today.
4. **#303 (custom fields in views)** isn't needed. It changes the same view service and picker, and existing custom views show no custom fields. Whoever merges second adapts.
5. **For #149:** a lab branch with the next free model version there, a new migration, and the verified files made again. The conflicts are only in the files that every new type touches.

## Prototype

Branch `claude/lab-default-view`, cut from #267. It has the record, the change, the table with its migration, and `GetDefaultView` and `SetDefaultView` with the manager check.

Three faults were put in on purpose, and tests failed for each: a new id for every change, reading any record instead of the one for everyone, and listing the type in version 0 instead of a new version.

Not done or not tested: every screen and the rule in part 2, which is designed and not built; the frontend tests, where `diff-entity-coverage.test.ts` will fail until `ViewAssignment` is added to its list; released older builds; a running server; the whole test suites.

## Open questions for the team

1. Take it up now? It was put off in February 2026.
2. Is "you can't pin today's default" acceptable, in exchange for a picker without an extra entry?
