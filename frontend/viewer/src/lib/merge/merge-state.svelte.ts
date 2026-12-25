import type {IEntry} from '$lib/dotnet-types';
import {looksLikeSameMeaning, planMerge, shouldStay, swapChoices, swapGroups, type Keep, type MergeChoices} from './merge-plan';

/** What the user has chosen so far, and what it leads to. Nothing is saved until the end. */
export class MergeState {
  #first = $state.raw() as IEntry;
  #second = $state.raw() as IEntry;
  #firstStays = $state(true);
  #choices = $state.raw<MergeChoices>({});
  #groups = $state.raw<string[][]>([]);
  #staying = $state.raw<string[]>([]);

  target = $derived(this.#firstStays ? this.#first : this.#second);
  source = $derived(this.#firstStays ? this.#second : this.#first);
  plan = $derived(planMerge(this.target, this.source, {choices: this.#choices, groups: this.#groups, staying: this.#staying}));

  /** Pairs that look like the same meaning and aren't combined, as [stays, goes] */
  alike = $derived.by(() => {
    const {target, source} = this.plan;
    const own = this.target.senses.map(({id}) => id);
    const senses = [...target.senses, ...source?.senses ?? []];
    return senses.filter(({id}) => own.includes(id)).flatMap(a =>
      senses.filter(({id}) => !own.includes(id)).filter(b => looksLikeSameMeaning(a, b)).map(b => [a.id, b.id] as const));
  });

  constructor(first: IEntry, second: IEntry, private startStaying = false) {
    this.#first = first;
    this.#second = second;
    this.#firstStays = shouldStay(first, second);
    this.reset();
  }

  get hasChanges(): boolean {
    return Object.keys(this.#choices).length > 0 || this.#groups.length > 0 || this.#staying.length !== (this.startStaying ? this.source.senses.length : 0);
  }

  reset(): void {
    this.#choices = {};
    this.#groups = [];
    this.#staying = this.startStaying ? this.source.senses.map(sense => sense.id) : [];
  }

  /** The words were changed elsewhere. Choices that no longer apply are ignored by the plan. */
  refresh(entry: IEntry): void {
    if (entry.id === this.#first.id) this.#first = entry;
    else if (entry.id === this.#second.id) this.#second = entry;
  }

  swap(): void {
    this.#firstStays = !this.#firstStays;
    this.#choices = swapChoices(this.#choices);
    this.#groups = swapGroups(this.#groups, this.target);
    this.#staying = this.startStaying ? this.source.senses.map(sense => sense.id) : [];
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
    // Meanings of both words can only be combined in the one that stays
    if (!group.every(other => this.#staying.includes(other))) this.#staying = this.#staying.filter(other => !group.includes(other));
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

  /** The first meaning of a group is the one that stays */
  putFirst(id: string): void {
    this.#groups = this.#groups.map(group => group.includes(id) ? [id, ...group.filter(other => other !== id)] : group);
  }

  /** To the other word, with all that is combined with it. Only meanings of the source can stay behind. */
  move(id: string, to: 'target' | 'source'): void {
    const group = this.groupOf(id);
    const rest = this.#staying.filter(other => !group.includes(other));
    this.#staying = to === 'target' ? rest : [...rest, ...group.filter(other => this.source.senses.some(sense => sense.id === other))];
  }

  moveAll(): void {
    this.#staying = [];
  }

  groupOf(id: string): string[] {
    return this.#groups.find(group => group.includes(id)) ?? [id];
  }
}
