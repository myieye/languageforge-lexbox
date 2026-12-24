/**
 * Experiment, never to be merged. Fake review data over the in-browser demo project. Only the demo turns it on:
 * open /testing/project-view/browse?lab=manager (or lab=ana, lab=editor).
 */
import type {IEntry} from '$lib/dotnet-types';

export type LabRole = 'manager' | 'ana' | 'editor';
export type LabRule = 'live' | 'approval';
export type LabStatus = 'waiting' | 'approved' | 'declined' | 'reviewed';

export interface LabItem {
  id: string;
  /** 'suggestion' waits for approval; 'live' is in the dictionary already and only waits for a look */
  kind: 'suggestion' | 'live';
  entryId: string;
  /** Missing for a new word */
  before?: IEntry;
  /** Missing when the word is to be deleted */
  after?: IEntry;
  author: string;
  date: Date;
  status: LabStatus;
  note?: string;
  answer?: string;
}

export interface LabMember {
  name: string;
  rule: LabRule;
}

interface LabHost {
  entries(): IEntry[];
  put(entry: IEntry): void;
  remove(entryId: string): void;
  changed(entryId: string): void;
}

export const ME: Record<LabRole, string> = {manager: 'Marta', ana: 'Ana', editor: 'Ben'};

function copy<T>(value: T): T {
  return JSON.parse(JSON.stringify(value)) as T;
}

function same(a: unknown, b: unknown): boolean {
  return JSON.stringify(a) === JSON.stringify(b);
}

type WithId = {id: string};
function isList(value: unknown): value is WithId[] {
  return Array.isArray(value) && value.every((item: unknown) => !!item && typeof item === 'object' && 'id' in item);
}

/** What the suggestion changed, applied to the word as it is now. */
export function applyChange<T>(before: T | undefined, after: T, now: T | undefined): T {
  if (same(before, after)) return (now ?? after);
  if (isList(after) && isList(before ?? []) && isList(now ?? [])) {
    const was: WithId[] = isList(before) ? before : [];
    const is: WithId[] = isList(now) ? now : [];
    const kept = is
      .filter(item => !was.some(w => w.id === item.id) || after.some(a => a.id === item.id))
      .map(item => {
        const wanted = after.find(a => a.id === item.id);
        return wanted ? applyChange(was.find(w => w.id === item.id), wanted, item) : item;
      });
    const added = after.filter(a => !was.some(w => w.id === a.id) && !is.some(i => i.id === a.id));
    return [...kept, ...added] as unknown as T;
  }
  if (after && typeof after === 'object' && !Array.isArray(after)) {
    const [was, is] = [(before ?? {}) as Record<string, unknown>, (now ?? {}) as Record<string, unknown>];
    const result: Record<string, unknown> = {...is};
    for (const key of Object.keys({...was, ...after})) {
      const wanted = (after as Record<string, unknown>)[key];
      if (wanted === undefined) delete result[key];
      else result[key] = applyChange(was[key], wanted, is[key]);
    }
    return result as T;
  }
  return after;
}

/** Someone changed the same value since the suggestion was written. */
function clashes(before: unknown, after: unknown, now: unknown): boolean {
  if (same(before, after) || same(now, before) || same(now, after)) return false;
  if (isList(before) && isList(after) && isList(now)) {
    return before.some(item => {
      const [wanted, is] = [after.find(a => a.id === item.id), now.find(n => n.id === item.id)];
      return !same(item, wanted) && clashes(item, wanted, is);
    });
  }
  if (before && after && now && typeof before === 'object' && typeof after === 'object' && typeof now === 'object') {
    return Object.keys({...before, ...after}).some(key => clashes(
      (before as Record<string, unknown>)[key], (after as Record<string, unknown>)[key], (now as Record<string, unknown>)[key]));
  }
  return true;
}

class ReviewLab {
  on = $state(false);
  role = $state<LabRole>('manager');
  /** false: only the author and managers see suggestions */
  everyoneSees = $state(true);
  items = $state.raw<LabItem[]>([]);
  members = $state<LabMember[]>([
    {name: 'Ana', rule: 'approval'},
    {name: 'Carla', rule: 'approval'},
    {name: 'Ben', rule: 'live'},
    {name: 'Dario', rule: 'live'},
  ]);
  flexWaits = $state(false);
  apiWaits = $state(false);
  lastDecision = $state.raw<{item: LabItem; undo: () => void}>();
  /** Counts every change, so lists that aren't in the demo api can follow along. */
  version = $state(0);

  #host?: LabHost;

  me = $derived(ME[this.role]);
  isManager = $derived(this.role === 'manager');
  /** What this person saves becomes a suggestion instead of an edit. */
  needsApproval = $derived(this.on && this.members.some(m => m.name === this.me && m.rule === 'approval'));
  /** The queue: oldest first */
  waiting = $derived(this.items.filter(i => i.status === 'waiting').sort((a, b) => a.date.getTime() - b.date.getTime()));
  mine = $derived(this.items.filter(i => i.author === this.me && i.kind === 'suggestion')
    .sort((a, b) => b.date.getTime() - a.date.getTime()));

  setup(host: LabHost): void {
    this.#host = host;
    const asked = new URLSearchParams(location.search).get('lab');
    if (!asked) return;
    this.on = true;
    this.role = asked === 'ana' || asked === 'editor' ? asked : 'manager';
    this.items = seed(host);
  }

  canSee(item: LabItem): boolean {
    return item.kind === 'live' ? this.isManager : this.everyoneSees || this.isManager || item.author === this.me;
  }

  /** The waiting items on a word that the current person may see. */
  waitingOn(entryId: string): LabItem[] {
    return this.waiting.filter(i => i.entryId === entryId && this.canSee(i));
  }

  live(entryId: string): IEntry | undefined {
    const found = this.#host?.entries().find(e => e.id === entryId);
    return found && copy(found);
  }

  /** Suggested words that aren't live, for the word list. */
  suggestedWords(): IEntry[] {
    return this.waiting.filter(i => i.after && !i.before && i.kind === 'suggestion' && this.canSee(i)).map(i => copy(i.after!));
  }

  /** The word as the current person sees it: their own waiting work in place. */
  view(entryId: string): IEntry | undefined {
    const own = this.waiting.find(i => i.entryId === entryId && i.author === this.me && i.kind === 'suggestion');
    const now = this.live(entryId);
    if (own?.after) return copy(applyChange(own.before, own.after, now));
    return now ?? this.suggestedWords().find(e => e.id === entryId);
  }

  needsFirst(item: LabItem): LabItem | undefined {
    if (!item.before || this.live(item.entryId)) return undefined;
    return this.waiting.find(i => i.entryId === item.entryId && !i.before);
  }

  isDeleted(item: LabItem): boolean {
    return !!item.before && !this.live(item.entryId) && !this.needsFirst(item);
  }

  hasClash(item: LabItem): boolean {
    const now = this.live(item.entryId);
    return item.kind === 'suggestion' && !!item.before && !!now && clashes(item.before, item.after, now);
  }

  /** What the reviewer compares: the word now, and as it would be. */
  comparison(item: LabItem): {before?: IEntry; after?: IEntry} {
    if (item.kind === 'live' || item.status !== 'waiting') return {before: item.before, after: item.after};
    const now = this.live(item.entryId) ?? item.before;
    return {before: now, after: item.after && applyChange(item.before, item.after, now)};
  }

  /** Saves the current person's version of a word as their suggestion. */
  suggest(entryId: string, after: IEntry | undefined, note?: string): void {
    const own = this.waiting.find(i => i.entryId === entryId && i.author === this.me && i.kind === 'suggestion');
    if (own) this.#replace(own.id, {after: after && copy(after), date: new Date(), note: note ?? own.note});
    else {
      this.items = [...this.items, {
        id: crypto.randomUUID(), kind: 'suggestion', entryId, before: this.live(entryId) ?? this.view(entryId),
        after: after && copy(after), author: this.me, date: new Date(), status: 'waiting', note,
      }];
    }
    this.#changed(entryId);
  }

  /** A manager improves a suggestion before approving it. */
  revise(itemId: string, after: IEntry): void {
    this.#replace(itemId, {after: copy(after)});
    this.version++;
  }

  withdraw(item: LabItem): void {
    this.items = this.items.filter(i => i.id !== item.id);
    this.#changed(item.entryId);
  }

  /** Approve a suggestion, or mark a live edit as reviewed. */
  accept(item: LabItem): void {
    const before = this.live(item.entryId);
    if (item.kind === 'suggestion') {
      const {after} = this.comparison(item);
      if (after) this.#host?.put(copy(after));
      else this.#host?.remove(item.entryId);
    }
    this.#decide(item, item.kind === 'suggestion' ? 'approved' : 'reviewed', undefined, () => {
      if (item.kind === 'live') return;
      if (before) this.#host?.put(before);
      else this.#host?.remove(item.entryId);
    });
  }

  decline(item: LabItem, answer?: string): void {
    this.#decide(item, 'declined', answer, () => undefined);
  }

  #decide(item: LabItem, status: LabStatus, answer: string | undefined, revert: () => void): void {
    this.#replace(item.id, {status, answer: answer?.trim() ? answer.trim() : undefined});
    this.lastDecision = {
      item: this.items.find(i => i.id === item.id)!,
      undo: () => {
        revert();
        this.#replace(item.id, {status: 'waiting', answer: undefined});
        this.lastDecision = undefined;
        this.#changed(item.entryId);
      },
    };
    this.#changed(item.entryId);
  }

  #replace(id: string, change: Partial<LabItem>): void {
    this.items = this.items.map(i => i.id === id ? {...i, ...change} : i);
  }

  #changed(entryId: string): void {
    this.version++;
    this.#host?.changed(entryId);
  }
}

export const reviewLab = new ReviewLab();

export function glossOf(entry: IEntry | undefined): string {
  return entry?.senses[0]?.gloss.en ?? '';
}

export function wordOf(entry: IEntry | undefined): string {
  return entry?.citationForm.seh || entry?.lexemeForm.seh || '(no word)';
}

export function itemWord(item: LabItem): string {
  return wordOf(item.after ?? item.before);
}

export function itemLabel(item: LabItem): string {
  if (item.kind === 'live') return item.before ? 'Edited' : 'New word';
  if (!item.before) return 'Suggested word';
  return item.after ? 'Suggested change' : 'Suggested deletion';
}

function seed(host: LabHost): LabItem[] {
  const day = 24 * 60 * 60 * 1000;
  let age = 12;
  const plain = host.entries().filter(e => e.senses.length === 1 && /^[a-z ]{4,20}$/.test(e.senses[0].gloss.en ?? '') && ['Verb', 'Noun'].includes(e.senses[0].partOfSpeech?.name.en ?? ''));
  const pick = (n: number) => copy(plain[n * 7 + 3]);
  const rich = (text: string, ws = 'en') => ({spans: [{text, ws}]});

  function item(author: string, before: IEntry | undefined, after: IEntry | undefined, note?: string, kind: LabItem['kind'] = 'suggestion'): LabItem {
    return {id: `lab-${age}`, kind, entryId: (after ?? before)!.id, before, after, author, note, status: 'waiting', date: new Date(Date.now() - (age--) * day / 2)};
  }
  function changed(entry: IEntry, change: (entry: IEntry) => void): IEntry {
    const result = copy(entry);
    change(result);
    return result;
  }
  function meaning(entryId: string, n: number, gloss: string, definition: string): IEntry['senses'][number] {
    return {id: `00000000-1ab0-0000-0000-0000000001${n}`, entryId, gloss: {en: gloss}, definition: {en: rich(definition)},
      semanticDomains: [], exampleSentences: [], pictures: []};
  }
  function word(n: number, form: string, ...senses: IEntry['senses']): IEntry {
    return {...copy(plain[0]), id: `00000000-1ab0-0000-0000-0000000000${n}`, lexemeForm: {seh: form}, citationForm: {}, note: {}, literalMeaning: {}, senses};
  }

  const gloss = pick(0);
  const newWord = word(11, 'nkhungu', meaning('00000000-1ab0-0000-0000-000000000011', 11, 'fog', 'thick mist over the river in the morning'),
    meaning('00000000-1ab0-0000-0000-000000000011', 12, 'haze', 'smoke or dust that makes it hard to see'));
  newWord.senses[0].exampleSentences = [{id: '00000000-1ab0-0000-0000-000000000201', senseId: newWord.senses[0].id,
    sentence: {seh: rich('Nkhungu yafika pa nsambo', 'seh')}, translations: [{id: '00000000-1ab0-0000-0000-000000000202', text: {en: rich('Fog has come to the river')}}]}];
  const extra = pick(1);
  const clash = pick(2);
  const removed = pick(3);
  const benEdit = pick(4);
  const benWord = word(12, 'telefoni', meaning('00000000-1ab0-0000-0000-000000000012', 13, 'telephone', 'phone, also a mobile phone'));

  const items = [
    item('Ana', gloss, changed(gloss, e => { e.senses[0].gloss.en = `${e.senses[0].gloss.en}, for a short time`; }), 'My grandmother says this is only for a short time.'),
    item('Ana', undefined, newWord),
    item('Carla', newWord, changed(newWord, e => { e.senses.push(meaning(e.id, 14, 'confusion', 'when nobody knows what is true')); }), 'Also used for people.'),
    item('Ben', benEdit, changed(benEdit, e => { e.senses[0].definition = {...e.senses[0].definition, en: rich('used every day, in the village and in town')}; }), undefined, 'live'),
    item('Ana', extra, changed(extra, e => { e.senses.push(meaning(e.id, 15, 'to be proud', 'said of someone who talks too much')); })),
    item('Carla', clash, changed(clash, e => { e.senses[0].gloss.en = 'what the elders say'; })),
    item('Ben', undefined, benWord, undefined, 'live'),
    item('Carla', removed, undefined, 'I think this is the same word as the one before it.'),
  ];
  // Ben's work is live, and someone changed the word that Carla's suggestion is about
  host.put(copy(items[3].after!));
  host.put(copy(benWord));
  host.put(changed(clash, e => { e.senses[0].gloss.en = 'a saying'; }));
  items.push({...item('Ana', removed, changed(removed, e => { e.senses[0].gloss.en = 'something else'; }), 'Not sure about this one.'),
    id: 'lab-old', status: 'declined', answer: 'This is a different word. Please add it as a new one.'});
  return items;
}
