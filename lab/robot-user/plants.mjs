// Faults put into the built viewer on its way to the browser, to see that the robot notices them.
export const plants = {
  /** An edit is sent 0.8 s late, and not at all if another word was opened meanwhile. */
  late: {
    find: 'autosave.save(before, after);\n\t\t\tkeepOpenWordSaving(after);\n\t\t}\n\t}\n\t/** A mark waits',
    replace: 'setTimeout(() => { if (get(entry)?.id === after.id) { autosave.save(before, after); keepOpenWordSaving(after); } }, 800);\n\t\t}\n\t}\n\t/** A mark waits',
  },
  /** A new meaning is added twice. */
  twice: {
    find: 'entry(entry().senses = [...entry().senses, sense], true);',
    replace: 'entry(entry().senses = [...entry().senses, sense, {...sense, id: crypto.randomUUID()}], true);',
  },
  /** An unfinished new word isn't kept. */
  draft: {
    find: 'this.#drafts.delete(id);\n\t\tthis.#drafts.set(id, draft);',
    replace: 'this.#drafts.delete(id);\n\t\tif (!this.storageKey.startsWith("draft-new-entry")) this.#drafts.set(id, draft);',
  },
  /** The caption of a new picture isn't sent. */
  picture: {find: 'const created = await send(() => createPicture({\n\t\t\t\t...after,', replace: 'const created = await send(() => createPicture({\n\t\t\t\t...after, caption: {},'},
  /** A changed caption is only shown. */
  caption: {find: 'const newPicture = await send(() => api.updatePicture($$props.entryId, $$props.senseId, before, after));', replace: 'const newPicture = after;'},
  /** A recording is shown and not saved. */
  recording: {find: 'value(value()[wsId] = audioId, true);\n\t\t\tget$4(onchange)?.(wsId, audioId, value());', replace: 'value(value()[wsId] = audioId, true);'},
  /** A part of speech is saved one second late, and not at all if the word was left. */
  pos: {find: 'onFieldChanged("partOfSpeechId");', replace: '{ const s = sense(), at = location.href; setTimeout(() => location.href === at && s === sense() && onFieldChanged("partOfSpeechId"), 1000); }'},
  /** Of several domains only the first is kept. */
  domains: {find: 'get$4(onchange)?.(values());\n\t\t}\n\t}\n\tuseIdleService().onLeaving(commitAnyChanges);', replace: 'values(values().slice(0, 1)); get$4(onchange)?.(values());\n\t\t}\n\t}\n\tuseIdleService().onLeaving(commitAnyChanges);'},
  /** The word is linked instead of the meaning. */
  link: {find: 'componentSenseId: selection.sense?.id,', replace: 'componentSenseId: undefined,'},
  /** A link that is taken away is still there after a reload. */
  unlink: {find: 'items(items().filter((_item) => _item !== item));\n\t\t$$props.onchange?.(items());', replace: 'items(items().filter((_item) => _item !== item));'},
  /** Kept, but not shown again */
  hiddenMeaning: {find: 'takeDraft(entry().id, entry().senses) ??', replace: ''},
  hiddenWord: {find: 'if (wanted) continueDraft(wanted);\n\t\t\telse startNew(unfinished[0]);', replace: 'startNew();'},
  hiddenCaption: {find: 'const draft = drafts.get($$props.draftId);\n\t\tconst { merged', replace: 'const draft = undefined;\n\t\tconst { merged'},
  /** The second try writes the whole meaning, over what somebody else changed since the first. */
  overwrite: {find: 'if (sameMeaning(sense, after)) return {', replace: 'if (!sameMeaning(stored, after)) { await this.getApi().updateSense(entry.id, { ...stored, entryId: entry.id }, after); return { entry: await this.#entryWith(sense.id, entry.id), sense: after }; } if (sameMeaning(sense, after)) return {'},
};
