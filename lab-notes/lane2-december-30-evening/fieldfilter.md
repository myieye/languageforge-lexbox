# fieldfilter
Base for both: #321 claude/custom-field-search ("Is empty" and the groups of fields only exist there; it contains #162, #127, #125).
Branches: claude/filter-by-more-fields (part 1), claude/search-notes (part 2), claude/lab-field-filter (from claude/everything 0937bfb64).

## Risks, written before coding
1. "Is empty" with several languages: one clause per language joined by "or" lists nearly every word (a definition only in English lacks French). Must look at one meaning in all chosen languages at once.
2. Repeated fields: one meaning/example is enough (as Missing..., custom fields) -> must be in the label. FLEx's "Blanks" needs all empty.
3. The two backends differ: null and "", several spans, two translations of one example, unknown language.
4. A match across two texts ("dog"+"chien").
5. Existing filters change (gloss, word, citation form, saved filters, sense rows in the combined branch).
6. Wrong languages: note and definition analysis, example vernacular, translation analysis; switching field with a chosen language.
7. View hides the field: not offered, but a filter that is on must stay named and removable.
8. Special characters in the text; demo splits at commas.
9. Speed at 20,000 words with examples.
10. Notes in the index: upgrade loses/never fills the table, filled twice, stale after edits of a note, older apps, migration order, ranking changes, reason line missing, FwData search differs.
## Result
#397 (claude/filter-by-more-fields, 35dbe72cf) on #321; #398 (claude/search-notes, a82a5dc0f) on #397; claude/lab-field-filter also has claude/lab-help-and-text 9b2968e89.
In the combined branch SearchSenseRows needs notes too, the migration was recreated, and #192's test took the note as an unsearched text.
