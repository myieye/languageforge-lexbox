# fieldscritic notes
## Own answer, written before opening the design (02:25)
Facts from develop: CustomView.*Fields = ViewField[]{FieldId}; Edit change replaces everything, no "unchanged". Change<T> has JsonExtensionData only since Harmony 199b4e1 (Nov 27 2026) = rc.498 = release v2026-12-01 ONLY. Custom view changes exist in releases since v2026-04-07. So Apr 7 .. Nov 26 releases drop even top-level unknown members when storing!
- Where: not nested in ViewField (lost by everyone released). Either top-level optional members on Create/Edit, or an own change type (opaque, raw JSON kept in any release that has Fallback).
- Old app saving: writes whole view, without marks -> marks must be "absent = unchanged". Marks must be independent of the field list (id kept when field removed/re-added: decide whether mark revives).
- Two managers offline: existing edit is whole-record last-wins. Marks: ideally send only when changed; per-field merge would need own type per field; per-list last-wins acceptable IF unchanged isn't sent.
- Later attributes: one independent member per attribute (absent=unchanged) beats a map with nested attributes: a v1 app that rewrites a map drops v2 attributes unless extension data goes through snapshot + TS + form.
- none vs unchanged: null/absent vs []. JSON null must equal absent. Snapshot: normalise to [].
- To verify: Apr-Nov apps store stripped commit, after upgrade permanently without marks; relay by folder/Wi-Fi.
## After reading the design (02:35) - points to test
1 camelCase via JsonPropertyName => no #267 dependency?  2 hiding a marked field sends whole list => wipes a concurrent mark (writer bug)
3 `before` = repo state, not what the form showed  4 releases Apr-Nov 26 lose members; when did Opaque land?  5 later attr: lists vs map; "fill gaps" = extra list FillableX, old app falls back to strict
## Findings (02:35)
- Variants' types menu on claude/everything checks only its own `readonly` ({#if !readonly} in extraMenuItems) => slips through view marks; design's claim wrong; the "every field" test never opens menus.
- opaque fallback exists only since 2026-11-13 release; before that an unknown type stops sync.
- worktrees: fieldscritic (branch), fc-<date> (4 releases, throwaway). Old-release logs /tmp/run/fc-old-*.log
done; pushed; worktrees removed
