import {entriesOf, type Content} from './compare';

/** What everybody wrote, so what every copy of the project must have in the end. Each text is unique. */
export class Ledger {
  private n = 0;
  private readonly texts = new Map<string, Map<string, string>>();
  private readonly replaced = new Map<string, string[]>();
  private readonly deleted = new Set<string>();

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

  delete(entryId: string): void {
    this.texts.delete(entryId);
    this.replaced.delete(entryId);
    this.deleted.add(entryId);
  }

  get size(): string {
    return `${[...this.texts.values()].reduce((sum, fields) => sum + fields.size, 0)} texts in ${this.texts.size} words, ${this.deleted.size} deleted words`;
  }

  /** What is wrong in a copy. `find` gives an entry as text, or undefined if it isn't there. */
  check(find: (entryId: string) => string | undefined): string[] {
    const wrong: string[] = [];
    for (const [id, fields] of this.texts) {
      const entry = find(id);
      if (!entry) {
        wrong.push(`entry ${id} is missing (${[...fields.values()].join(', ')})`);
        continue;
      }
      for (const [field, text] of fields) if (!entry.includes(text)) wrong.push(`entry ${id} lacks ${field} ${text}`);
      for (const text of this.replaced.get(id) ?? []) if (entry.includes(text)) wrong.push(`entry ${id} still has ${text}`);
    }
    for (const id of this.deleted) if (find(id)) wrong.push(`entry ${id} should be deleted`);
    return wrong;
  }

  checkContent(content: Content): string[] {
    const entries = new Map(entriesOf(content).map(e => [e.id, JSON.stringify(e)]));
    return this.check(id => entries.get(id));
  }
}
