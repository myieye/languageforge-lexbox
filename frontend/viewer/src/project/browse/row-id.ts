/**
 * Identifies a row of the word list: an entry, or in the order by gloss one sense of an entry.
 * Also the `entryId` in the URL, so a reload, Back and a copied address lead to the same row.
 */
export function rowIdOf(entryId: string, senseId?: string): string {
  return senseId ? `${entryId}.${senseId}` : entryId;
}

export function parseRowId(rowId: string): {entryId: string, senseId?: string} {
  const [entryId, senseId] = rowId.split('.');
  return {entryId, senseId};
}
