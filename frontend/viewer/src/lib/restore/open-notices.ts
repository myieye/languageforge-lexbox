/** How to close each notice about a deleted entry that is on the screen */
const notices = new Map<string, () => void>();

export function keepDeletedNotice(entryId: string, dismiss: () => void) {
  dismissDeletedNotice(entryId);
  notices.set(entryId, dismiss);
}

/** Without an id: all of them, because they can't restore anything once their project is closed */
export function dismissDeletedNotice(entryId?: string) {
  for (const id of entryId ? [entryId] : [...notices.keys()]) {
    notices.get(id)?.();
    notices.delete(id);
  }
}
