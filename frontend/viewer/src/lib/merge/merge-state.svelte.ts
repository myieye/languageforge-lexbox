import type {ICustomFieldDefinition, IEntry} from '$lib/dotnet-types';
import {looksLikeSameMeaning, planMerge, shouldStay, swapChoices, swapGroups, type Keep, type MergeChoices} from './merge-plan';

/** What the user has chosen so far, and what it leads to. Nothing is saved before the user presses Merge. */
export class MergeState {
  #first = $state.raw() as IEntry;
  #second = $state.raw() as IEntry;
  #firstStays = $state(true);
  #choices = $state.raw<MergeChoices>({});
  #groups = $state.raw<string[][]>([]);
  #customFields = $state.raw<readonly ICustomFieldDefinition[]>([]);
  #headwordWsId = $state.raw<string>();

  target = $derived(this.#firstStays ? this.#first : this.#second);
  source = $derived(this.#firstStays ? this.#second : this.#first);
  plan = $derived(planMerge(this.target, this.source, {choices: this.#choices, groups: this.#groups, customFields: this.#customFields, headwordWsId: this.#headwordWsId}));

  /** Pairs that look like the same meaning and aren't combined, as [stays, goes] */
  alike = $derived.by(() => {
    const own = this.target.senses.map(({id}) => id);
    const {senses} = this.plan.result;
    return senses.filter(({id}) => own.includes(id)).flatMap(a =>
      senses.filter(({id}) => !own.includes(id)).filter(b => looksLikeSameMeaning(a, b)).map(b => [a.id, b.id] as const));
  });

  constructor(first: IEntry, second: IEntry, customFields: readonly ICustomFieldDefinition[] = [], headwordWsId?: string) {
    this.#customFields = customFields;
    this.#headwordWsId = headwordWsId;
    this.#first = first;
    this.#second = second;
    this.#firstStays = shouldStay(first, second);
  }

  /**
   * Takes the two words as they are now. What the user chose stays, as far as it still applies.
   * @returns whether anything differs from what the user saw
   */
  refresh(entries: readonly IEntry[]): boolean {
    const find = (shown: IEntry) => entries.find(({id}) => id === shown.id) ?? shown;
    const [first, second] = [find(this.#first), find(this.#second)];
    if (JSON.stringify([first, second]) === JSON.stringify([this.#first, this.#second])) return false;
    this.#first = first;
    this.#second = second;
    return true;
  }

  swap(): void {
    this.#firstStays = !this.#firstStays;
    const groups = swapGroups(this.#groups, this.target);
    this.#choices = swapChoices(this.#choices, this.#groups, groups);
    this.#groups = groups;
  }

  choose(key: string, keep: Keep): void {
    this.#choices = {...this.#choices, [key]: keep};
  }

  /** `id` and all that is combined with it goes into the meaning `into` */
  combine(id: string, into: string): void {
    const from = this.groupOf(id);
    const to = this.groupOf(into);
    if (from === to || to.includes(id)) return;
    const group = [...to, ...from];
    this.#groups = [...this.#groups.filter(other => !other.includes(id) && !other.includes(into)), group];
  }

  /** For when the user only says that two are the same. A meaning of the word that stays is kept, or else the one that is listed first. */
  combinePair(a: string, b: string): void {
    const inTarget = (id: string) => this.target.senses.some(sense => sense.id === id);
    const ids = [...this.target.senses, ...this.source.senses].map(sense => sense.id);
    const aStays = inTarget(a) === inTarget(b) ? ids.indexOf(a) < ids.indexOf(b) : inTarget(a);
    if (aStays) this.combine(b, a);
    else this.combine(a, b);
  }

  separate(id: string): void {
    this.#groups = this.#groups.map(group => group.filter(other => other !== id)).filter(group => group.length > 1);
  }

  groupOf(id: string): string[] {
    return this.#groups.find(group => group.includes(id)) ?? [id];
  }
}
