import {entriesOf, reversalsOf, type Content} from './compare';

/** Fields that start like this can only be seen in release 2 and in FieldWorks */
export const inRelease2 = 'r2 ';

/** What everybody wrote, so what every copy of the project must have in the end. Each text is unique. */
export class Ledger {
  private n = 0;
  private readonly texts = new Map<string, Map<string, string>>();
  private readonly replaced = new Map<string, string[]>();
  private readonly deleted = new Set<string>();
  /** Words that were made here, by their text: a word that is there twice has another id */
  private readonly made = new Set<string>();
  private readonly reversals = new Map<string, string>();
  private readonly goneReversals = new Set<string>();

  text(by: string): string {
    return `${by}-${++this.n}x`;
  }

  write(entryId: string, field: string, text: string): void {
    const fields = this.texts.get(entryId) ?? new Map<string, string>();
    this.texts.set(entryId, fields);
    const old = fields.get(field);
    if (old) this.replaced.set(entryId, [...this.replaced.get(entryId) ?? [], old]);
    fields.set(field, text);
  }

  /** The text was taken out on purpose, by emptying it or with its custom field */
  empty(field: string, entryId?: string): void {
    for (const [id, fields] of this.texts) {
      const old = fields.get(field);
      if (!old || (entryId && entryId !== id)) continue;
      fields.delete(field);
      this.replaced.set(id, [...this.replaced.get(id) ?? [], old]);
    }
  }

  /** It went with its link, and nothing says whether FieldWorks keeps it */
  forget(entryId: string, field: string): void {
    this.texts.get(entryId)?.delete(field);
  }

  get(entryId: string, field: string): string {
    const text = this.texts.get(entryId)?.get(field);
    if (!text) throw new Error(`Nobody wrote ${field} of ${entryId}`);
    return text;
  }

  /** What FieldWorks does with a word that it merges into another: its meanings go there, the rest goes */
  merge(source: string, target: string, kept: string[]): void {
    for (const field of kept) this.write(target, `${source.slice(0, 8)} ${field}`, this.get(source, field));
    this.delete(source);
  }

  make(text: string): string {
    this.made.add(text);
    return text;
  }

  writeReversal(id: string, text: string): void {
    this.reversals.set(id, text);
  }

  getReversal(id: string): string {
    return this.reversals.get(id)!;
  }

  deleteReversal(id: string): void {
    this.goneReversals.add(this.reversals.get(id)!);
    this.reversals.delete(id);
  }

  delete(entryId: string): void {
    this.texts.delete(entryId);
    this.replaced.delete(entryId);
    this.deleted.add(entryId);
  }

  get size(): string {
    return `${[...this.texts.values()].reduce((sum, fields) => sum + fields.size, 0)} texts in ${this.texts.size} words, ${this.deleted.size} deleted words, ${this.reversals.size} reversal entries`;
  }

  /** What is wrong in a copy. `find` gives an entry as text, or undefined if it isn't there. */
  check(find: (entryId: string) => string | undefined, withRelease2: boolean): string[] {
    const wrong: string[] = [];
    for (const [id, fields] of this.texts) {
      const entry = find(id);
      if (!entry) {
        wrong.push(`entry ${id} is missing (${[...fields.values()].join(', ')})`);
        continue;
      }
      for (const [field, text] of fields) if ((withRelease2 || !field.startsWith(inRelease2)) && !entry.includes(text)) wrong.push(`entry ${id} lacks ${field} ${text}`);
      for (const text of this.replaced.get(id) ?? []) if (entry.includes(text)) wrong.push(`entry ${id} still has ${text}`);
    }
    for (const id of this.deleted) if (find(id)) wrong.push(`entry ${id} should be deleted`);
    return wrong;
  }

  checkReversals(all: string): string[] {
    return [
      ...[...this.reversals].filter(([id, text]) => all.split(text).length !== 2 || !all.includes(id)).map(([id, text]) => `reversal entry ${id} ${text} is there ${all.split(text).length - 1} times`),
      ...[...this.goneReversals].filter(text => all.includes(text)).map(text => `reversal entry ${text} should be gone`),
    ];
  }

  checkContent(content: Content, withRelease2: boolean): string[] {
    const all = entriesOf(content);
    const entries = new Map(all.map(e => [e.id, JSON.stringify(e)]));
    const times = new Map<string, number>();
    for (const e of all) times.set(e.lexemeForm['seh'], (times.get(e.lexemeForm['seh']) ?? 0) + 1);
    return [
      ...this.check(id => entries.get(id), withRelease2),
      ...[...this.made].filter(text => (times.get(text) ?? 0) > 1).map(text => `${text} is there ${times.get(text)} times`),
      ...withRelease2 ? this.checkReversals(JSON.stringify(reversalsOf(content))) : [],
    ];
  }
}
