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
};
