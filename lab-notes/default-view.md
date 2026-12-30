# A manager sets the default view of a project

Design with a prototype of the storage. Status: read by a critic, see [Critic](#critic). To build it, follow the [final specification](#final-specification), which wins over the rest. No screens are built.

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

- **A role or person:** the same record with another id, and a new member that says for whom. Needs its own model version, which must list `SetViewAssignmentChange` again (see Critic). Tested here: this version keeps such a change with its unknown member, and doesn't treat it as the default.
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
| The default changes while the project is open | Nothing moves until the project is opened again. Fields must not disappear under somebody who is typing, and edits to a custom view arrive the same way today. The same goes for the manager who sets it |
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
- When nothing is set, the select shows "Not set (FieldWorks Lite)", which can't be chosen. It must not show Lite as chosen, because then Lite can't be picked. Choosing Lite stores Lite.
- If the stored view isn't found, the select shows "Not available (FieldWorks Lite)", also not to be chosen. The view was deleted, or comes with a later version, and this app can't tell which.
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
2. **`claude/default-view`** on #267: this prototype, plus the app layer (`MiniLcmJsInvokable`, generated types, demo API), the activity line and preview, until `diff-entity-coverage.test.ts` and `change-summary.test.ts` pass. No screens.
3. **`claude/default-view-screens`** on 2, with **#135 `claude/field-registry-views`** merged in. Without #135 the new word window ignores the view, and the default fails at the first new word. The two merge without conflicts today.
4. **#303 (custom fields in views)** isn't needed. It changes the same view service and picker, and existing custom views show no custom fields. Whoever merges second adapts.
5. **For #149:** a lab branch with the next free model version there, a new migration, and the verified files made again. The conflicts are only in the files that every new type touches.

## Prototype

Branch `claude/lab-default-view`, cut from #267. It has the record, the change, the table with its migration, and `GetDefaultView` and `SetDefaultView` with the manager check.

Three faults were put in on purpose, and tests failed for each: a new id for every change, reading any record instead of the one for everyone, and listing the type in version 0 instead of a new version.

Not done or not tested: every screen and the rule in part 2, which is designed and not built; the activity, so two frontend tests fail: `diff-entity-coverage.test.ts` and `change-summary.test.ts`; released older builds; a running server; the whole test suites.

## Open questions for the team

1. Take it up now? It was put off in February 2026.
2. Is "you can't pin today's default" acceptable, in exchange for a picker without an extra entry?

## Critic

By a second reader, who wrote down an answer of their own before reading this design: a record of its own, one change that creates or edits, a fixed id for everyone, the view as text, null for none, no reference to the view. That is the same format. **Nothing stored was changed.** Two rules for later versions were missing, and four details of who gets the view were wrong.

| Question | Verdict | Why |
| --- | --- | --- |
| Fixed id for everyone, `{ ViewId }` | Keep | See the test with a later version below |
| Room for a role, a person, a lock | Keep, **with two rules added** | A later member needs its type listed again; a lock is a change type of its own |
| Two devices create the record, null then set, any order, full replay | Keep | The tests in part 5 cover it. One change creates and edits, so there is no "already exists" case |
| View deleted, set by another, restored | Keep | No reference, so nothing is cleared, and a view that comes back would be the default again (read, not run: the app can't bring back a view) |
| Built-in views by name | Keep, **with a rule added** | A name is stored for ever. New test: a name that only a later version has is kept, passed on, and can be replaced here |
| Foreign key, dynamic change (#109) | Keep: none | Nothing is copied from the view |
| Model version | Keep | Harmony refuses gaps, so the number is taken when merging |
| `ViewId` left out | **Rule added** | It reads as null, so "left out" can never mean "unchanged" for it |
| `ViewId` as a number or an object | **Rule added** | The app stores the change unread, and the server stops the FieldWorks sync |
| Server without the type (#267) | Keep | Server first. This is needed again for a later lock type, but not for a later member, which the server reads past (read in the code, no server was run) |

**A later version, tried in throwaway code** (not on the branch). Model version 5 got a member `Role` and a lock change. Its changes went through today's app: that keeps `role` as the server sends it and the lock unread, knows nothing of either, and picks another default for everyone. After the update:

- The role, the lock and the new default are all right, and the same after a full replay. This holds too when the lock came before the record existed.
- **When version 5 adds the member without listing `SetViewAssignmentChange` again, the role is missing after the update and there after a full replay.** So devices would differ for good. Nothing would warn the developer, so the rule now stands beside the change type.

**Would something more general be better?** Counted at the third setting that a project shares:

| | A record per setting | One record `{ Key, Value }` | Members on `CustomView` |
| --- | --- | --- | --- |
| Change types and tables | 3 and 3 | 1 and 1 | 0 and 0 |
| Model versions | 3 | 1, and one more whenever the meaning of a key changes | 3 |
| Server first | 3 times | once | 0 times |
| Who may set it, if the server checks by type | by type | must read the key | by type |
| Checked when written | yes | text that every reader must check | yes |
| Built-in view as default | yes | yes | **no** |
| An older manager app edits the view | nothing happens | nothing happens | **wipes the default** |

The general record is cheaper from the second setting on. But no second one is wanted yet, a role, a person and a lock don't fit a key and a value, and it can be added later without touching this one. A generic record was tried for the reviewed mark (#205) and dropped for the same reason. Nothing in #149 or an open branch can be shared: the reviewed mark, plugins and comments have other keys and other rules. So: keep the record of its own.

**Who gets it.** "Your own choice, else the default, else Lite" and "picking the view you'd get anyway clears your choice" stay. For a hesitant person it is right: they try something, go back, and still follow the manager. The alternative, an extra entry "Follow the project", asks them to understand the difference. The price is known: somebody who likes today's default can lose it once when it changes, and picks it again. Four details change, as tested functions in `default-view.ts`:

1. **A pick is compared with the newest default,** not with the one the project was opened with. Otherwise: opened with Classic, the manager changes the default to X, the person picks Classic, it is stored as "no choice", and the next opening shows X.
2. **When the default isn't known, a pick is stored as it is.** That is so while loading, after an error, and in a FieldWorks project. A FieldWorks project shares the stored choice with the Lexbox project of the same code, so clearing there would lose a choice made in the other.
3. **An old stored Lite is forgotten while no default was ever set.** Before this feature, trying Classic and going back stored Lite, and by the new rule it means "no choice". Without this, exactly the people who went back to Lite would never see the first default. Whoever updates after the manager has set one keeps the old Lite: the two can't be told apart then.
4. **The manager who sets the default isn't an exception.** Their own view would change under them while they set it for others. They get it at the next opening, like everyone.

People who chose another view long ago and forgot keep it. That is right, because nobody can tell them from people who mean it. "Project default" in the picker shows the way.

**Found in passing:** the activity must look at the id. A later role's assignment must not read "Set the default view".

**CI run 52643845686** on the design: the viewer unit tests failed in two tests, `diff-entity-coverage` and `change-summary`, because the activity doesn't know the new type. The note named only the first. They stay red here on purpose, because raw JSON would be shown in the activity until it is built. One browser test failed as well, in WebKit, twice: `entries-list.test.ts`, line 457, which compares the words visible before and after a word is added at the end. This branch changes nothing on that screen; it wasn't run again to be sure. The .NET job hadn't started when this was written.

## Final specification

### Permanent once a release has written it

```json
{"$type":"SetViewAssignmentChange","ViewId":"FieldWorks","EntityId":"7a82333b-75cd-41cc-ace5-1a9652551cb8"}
```

1. The type name `SetViewAssignmentChange` and the members `ViewId` and `EntityId`. The server and older apps hold the same with a small first letter.
2. `7a82333b-75cd-41cc-ace5-1a9652551cb8` means everyone in the project. No other id ever means that.
3. `ViewId` is always written, and is text or null: a custom view's id in lower case with dashes, or the name of a view that comes with the app, now `FwLite` and `FieldWorks`. Such a name is never changed, never used for another view, and never looks like an id. If a view is taken out of the app, its name gets a successor in code or falls under rule 5.
4. The change sets `ViewId`, and creates the record if there is none. The later one wins. The record is never deleted and has no reference to the view.
5. Null, a deleted view and a view that this version doesn't have all mean: this record says nothing. Use what comes next, for now Lite.

The record type `ViewAssignment` is in the snapshots too. They can be rebuilt, but its name is then fixed as well.

### Rules for later versions

6. A later version that adds a member lists `SetViewAssignmentChange` again in its model version. A missing member means "unchanged". `ViewId` is still written.
7. A record for a role or a person has an id of its own, the same on every device, and the change says in a member for whom it is. How the id is made is decided then.
8. A lock is a change type of its own on the same record. A filter belongs to the view.
9. A person's own choice is never a `ViewAssignment`. Those are made by managers.

### Not permanent

Everything else: the table, the API, the rule who gets the view, where a person's choice is stored, the texts, who may set it.

### To build

10. **Storage:** as on this branch. Take the next free model version when merging, and list the one type in it. Look the record up by its id, never by listing.
11. **Release:** Lexbox with FwHeadless first, then the apps.
12. **Opening a project:** load the stored choice, the custom views and the default. Until all three are there, show no fields and hold back "New word". If one fails, go on without it; a default that failed is `undefined`. Then store `choiceToKeepAtOpening` if it differs, and show `viewAtOpening`. The view stays until the person picks another or opens the project again, also when the default arrives or changes.
13. **Picking a view:** show it, and store `choiceToStore` with the newest default. An empty text removes the stored choice.
14. **FieldWorks project:** the default is `undefined`. Don't ask for it.
15. **Setting it:** managers only. It never touches the manager's own stored choice or the view on their screen.
16. **Activity:** "Set the default view: ‹name›" or "Removed the default view", only for the id of rule 2. Any other id gets the general text. The preview shows no raw JSON.
17. **Screens:** part 4.

**Ready to be built?** The format is. Whether to take the feature up now is the team's decision (question 1).

Not tested by the critic either: a released older build, a running server, screens.
