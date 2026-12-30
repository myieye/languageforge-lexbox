import type {IViewField} from '$lib/dotnet-types';
import type {CustomField} from '../custom-fields';

/** The fields in the given order, then the others by label */
export function rowsInOrder(fields: CustomField[], order: string[]): CustomField[] {
  const position = new Map(order.map((fieldId, i) => [fieldId, i]));
  return fields.toSorted((a, b) => (position.get(a.fieldId) ?? order.length) - (position.get(b.fieldId) ?? order.length));
}

/** The view's fields with the ticked rows in their order. Ids that aren't rows are kept: a newer app may know them, or a deleted field may come back. */
export function tickedInOrder(items: IViewField[], rows: CustomField[], isTicked: (row: CustomField) => boolean): IViewField[] {
  return [
    ...items.filter(({fieldId}) => !rows.some((row) => row.fieldId === fieldId)),
    ...rows.filter(isTicked).map(({fieldId}) => items.find((item) => item.fieldId === fieldId) ?? {fieldId}),
  ];
}

/** Puts the ticked rows into a new order. The others stay where they are. */
export function moveTicked(rows: CustomField[], newTicked: string[]): CustomField[] {
  const next = newTicked.values();
  return rows.map((row) => {
    if (!newTicked.includes(row.fieldId)) return row;
    const fieldId = next.next().value;
    return rows.find((other) => other.fieldId === fieldId) ?? row;
  });
}
