# viewcritic notes
## My own answer, written BEFORE opening the design
- Record, not property on CustomView: built-in views have no CustomView row, "one default" must be one register (booleans on N views can give two), and an older app's whole-view edit must not touch it.
- `ViewAssignment` { Id (fixed for "everyone"), View (reference as STRING/tagged: built-in key or custom guid; built-ins must be a stored vocabulary independent of the UI label) , nullable = none }.
- One upserting change `SetViewAssignment` (NewEntity + ApplyChange both write all). No delete change; null clears, so set/null/set works in every order, last commit wins. DeletedAt never used.
- Target: id from target, but an id by hash isn't readable: a later role/person write needs an explicit target in the change. Readers must select by the everyone-id ONLY, never "the first row". Today's app then ignores later targets. Later target field = optional top-level value; absent = everyone / id decides.
- No GetReferences/FK to CustomView: a delete would null it and a restore wouldn't bring it back; dangling id = fallback, computed on read.
- Filter: belongs to the view (CustomView extras), not here. Lock: on the assignment; concern = a set-view from an older app must not wipe a lock -> own change type or absent=unchanged.
- Offline: local, shows after sync. Old app: unknown change kept as opaque; new model version -> replays. Server: needs new FwHeadless first (#267).
- Who gets it: explicit own choice > default (if view exists here) > Lite. Choosing explicitly = pinned, even when same as default; separate visible "use project default" to un-pin. Worry: legacy stored value from long ago; only a *different from Lite* legacy choice proves intent. No flash: wait for the default before first render, or cache last resolved.
## Findings (00:32)
- Format matches my own answer. Throwaway v5 experiment (Role member + lock change; test kept at /tmp/run/viewcritic-LabLaterVersionTests.cs, patch /tmp/run/viewcritic-exp.patch.py): through today's app (camelCase role kept, lock opaque), then update -> Role+Locked right, equal to full replay; today's default change doesn't remove the lock. But if v5 adds the member WITHOUT listing SetViewAssignmentChange again: Role null after update, "editor" after RegenerateSnapshots => devices differ. Rule for spec.
- absent viewId reads as null => can't mean "unchanged"; viewId number/object => opaque + server stops.
- FwData project + Lexbox project share the stored choice: clear-on-pick in FwData project would wipe the other's choice. -> undefined default: never clear.
- pick must compare with NEWEST default, not the one read at opening. Load failure must not clear. Legacy stored Lite vs new rule inconsistent.
- select that shows Lite when stored is null/gone can't be used to store Lite.
Done: pushed; CI 52647591258 started on 5898cb370; permanent spec in lab-notes/default-view.md
