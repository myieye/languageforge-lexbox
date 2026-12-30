import type {IEntry, ISense} from '$lib/dotnet-types';
import {newEntryFieldIds, type FieldId} from '$lib/views/entity-config';
import {showsField, type View} from '$lib/views/view-data';

/** The fields the new word dialog shows. A prefilled field shows even if the view hides it, so nothing is saved unseen. */
export function newEntryFields(view: View, entry: Partial<IEntry> = {}, sense: Partial<ISense> = {}): FieldId[] {
  const fields = new Set(newEntryFieldIds().filter(id => showsField(view, id)));
  if (Object.keys(entry.lexemeForm ?? {}).length) fields.add('lexemeForm');
  if (entry.publishIn?.length) fields.add('publishIn');
  if (sense.partOfSpeech) fields.add('partOfSpeechId');
  if (sense.semanticDomains?.length) fields.add('semanticDomains');
  // A word can't be created without a headword
  if (!fields.has('lexemeForm') && !fields.has('citationForm')) fields.add('lexemeForm');
  return [...fields];
}
