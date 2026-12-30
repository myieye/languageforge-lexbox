# Reader of the three stored formats

## My own list, before reading tests

Mark: (1) unreadable mark over a readable one: does the outcome depend on arrival or rebuild; (2) unreadable then an older readable one; (3) removal then unreadable; (4) remove and mark offline, both orders; (5) Removed with Seen; Removed:false; (6) removal stored by an app that didn't know it (camelCase) must count as touch; (7) batch 24 removal Seen:null read here, and Removed read there.
Definition: (8) null against missing after HTTP + jsonb + opaque camelCase; (9) nulls dropped by any serializer on the way; (10) edit before creation; (11) edit of a deleted field; (12) old label-less change on batch 24: NOT NULL; (13) the writer sends six always, so two writers undo each other; (14) six members with nulls from older server.
Parent: (15) null ParentId dropped = top level; (16) old name stays opaque for ever, who heals it; (17) old database opens? version list changed in place; (18) SQL or text that names the type; (19) a clash of ids with SetParentChange:ReversalEntry on a sense.

## Marks: rule for a mark this app can't read (table over all histories of up to 7 steps, two devices, /tmp/run/rfx/marks.py)

| later app says | keep an older readable mark | simple rule | histories |
| reviewed | reviewed | changed since | 965 |
| reviewed | reviewed | reviewed | 5349 |
| reviewed | changed since | changed since | 7291 |
| changed since | changed since | changed since | 41450 |
| none | none | none | 37003 |
Never "reviewed" where the later app says otherwise, and in 10,590 histories a shorter list of changes to look at. It needs no extra code: it is the subset rule. Keep it.

## Old name: only in free pages and an audit note; no row, text, query or fixture uses it.

## Two builds over HTTP and a Postgres jsonb column (/tmp/run/rfx/scen.sh, output scen.out): ed81b7891 = old, 498dd7c28 = new

| written by | what | the other shows |
| old | mark | new: reviewed |
| old | mark taken away ("seen":null) | new: STILL REVIEWED, history "Mark as reviewed"; never taken away there (the subset rule keeps the older mark) |
| old | subsense | new: ordinary meaning, history "Unknown"; stays so for ever |
| old | help text removed | new: same |
| new | mark, mark taken away | old: same |
| new | subsense | old: ordinary meaning, "Unknown" |
| new | definition edit from today's sync (six members) | old: same |
| new | definition edit without Label (no code writes it yet) | old: sync stops for good, NOT NULL CustomFieldDefinition.Label |
Old project opened by new: logs "Model version 8 (Subsenses) was modified", opens, keeps what it shows, syncs, skips the upgrade each time. A replay would lose old subsenses and bring back taken away marks.
Fresh device of the new build on the old server project: as "new" above.

## Planted (11, by a switch; patch in /tmp/run/rfx/planted.patch)

JSON options: nulls left out when storing (4 tests fail), nulls of the definition left out on the wire (5), missing written as null (13). Null read as missing (7). Missing list read as none (9). Clearing the help text not sent (1). Removed ignored when Seen is there (1). Removal stored by an older app in camelCase not counted (4). Unreadable mark takes the mark away (3). Null parent ignored (2).
NOT noticed: History names an unreadable mark "Remove reviewed mark". Now tested.

## Other real runs

Removed with Seen:[] takes away; Removed:false with Seen null is an unreadable mark; two offline edits of a definition (Help null, WsSelector) both stay, also after a replay. An edit that comes without its creation refuses that sync and is applied once the creation is there (as every edit). "Removed":null can't be read and would stop a sync if an app of this version wrote it; nothing does.

## For #149's description

"This build and the one of batch twenty-four don't understand each other's subsenses: they show as ordinary meanings, with 'Unknown' in History. A reviewed mark that the older build took away counts as reviewed again here. A project opened with the older build opens, but its upgrade is skipped with an error in the log, and the next replay loses its subsenses. Start with a new data folder, new test projects and an empty test server."
END: claude/lab-reader-formats f2cef4176, review records of #304, #309, #308, #202, #314 updated. No product code changed.
