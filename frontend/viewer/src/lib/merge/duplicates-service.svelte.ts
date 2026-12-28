/* eslint-disable svelte/prefer-svelte-reactivity -- tens of thousands of words, which only `sets` makes visible */
import type {IEntryOutline, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import type {DuplicateCheckWritingSystems} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {useEventBus} from '$lib/services/event-bus';
import {useProjectStorage} from '$lib/storage';
import type {StoredList} from '$lib/storage/stored-list.svelte';
import {delay} from '$lib/utils/time';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {isAbout, readDecisions, toDecision, type DuplicateStatus} from './duplicate-decisions';
import {findDuplicateSets, inSlices, withoutWords, type DuplicateSet} from './duplicate-sets';
import {comparable, type ComparableWord} from './word-match';

const symbol = Symbol.for('fw-lite-duplicates');
export function useDuplicatesService(): DuplicatesService {
  const projectContext = useProjectContext();
  const writingSystemService = useWritingSystemService();
  const projectStorage = useProjectStorage();
  const eventBus = useEventBus();
  return projectContext.getOrAdd(symbol, () => {
    const service = new DuplicatesService(() => projectContext.api, writingSystemService, projectStorage.duplicateDecisions);
    $effect(() => eventBus.onProjectEntriesChanged(projectContext.projectCode,
      ({changedEntryIds, deletedEntryIds}) => service.entriesChanged([...changedEntryIds, ...deletedEntryIds])));
    return service;
  });
}

const PAGE_SIZE = 2000;
/** With more changes than this at once, reading everything again is quicker */
const MAX_SINGLE_UPDATES = 500;

/** All words of the project that look like the same one, and what the user of this device decided about them. */
export class DuplicatesService {
  #outlines = new Map<string, IEntryOutline>();
  /** What `#outlines` comes to with the current writing systems */
  #words = new Map<string, ComparableWord>();
  #changedIds = new Set<string>();
  #work?: Promise<void>;
  #complete = false;
  #open = false;
  /** The words changed since they were last compared */
  #outdated = false;
  #version = 0;

  /** Not set before the words were compared for the first time */
  sets = $state.raw<DuplicateSet[]>();
  progress = $state.raw<{done: number; total: number}>();
  /** Grows whenever words may have changed */
  revision = $state(0);
  /** Which list the user looks at, and the set they opened last, so that they come back to the same place */
  showing = $state<DuplicateStatus>('check');
  lastOpened?: {set: DuplicateSet; index: number};

  constructor(
    private readonly api: () => Pick<IMiniLcmJsInvokable, 'countEntries' | 'getEntryOutlines' | 'getEntriesByIds'>,
    private readonly writingSystems: DuplicateCheckWritingSystems,
    private readonly decisions: StoredList,
  ) {}

  #statuses = $derived.by(() => {
    const statusOf = readDecisions(this.decisions.items);
    return new Map(this.sets?.map(set => [set.key, statusOf(set)] as const));
  });

  get decisionsLoaded(): boolean {
    return this.decisions.loaded;
  }

  statusOf(set: DuplicateSet): DuplicateStatus {
    return this.#statuses.get(set.key) ?? 'check';
  }

  readonly counts = $derived.by(() => {
    const counts: Record<DuplicateStatus, number> = {check: 0, later: 0, different: 0};
    for (const status of this.#statuses.values()) counts[status]++;
    return counts;
  });

  async decide(set: DuplicateSet, status: DuplicateStatus): Promise<void> {
    const old = this.decisions.items.filter(decision => isAbout(decision, set));
    // When a set falls apart, one decision is about all of its parts, and the others keep theirs
    const others = this.sets?.filter(other => other.key !== set.key && old.some(decision => isAbout(decision, other))) ?? [];
    const wanted = [[set, status] as const, ...others.map(other => [other, this.statusOf(other)] as const)]
      .flatMap(([about, status]) => status === 'check' ? [] : [toDecision(about, status)]);
    for (const decision of wanted) await this.decisions.add(decision);
    await this.decisions.remove(old.filter(decision => !wanted.includes(decision)));
  }

  /** Call when the page opens. Reads only what is new since the last time. */
  async open(): Promise<void> {
    this.#open = true;
    // The news of the merge that the user comes back from may still be on its way
    this.lastOpened?.set.ids.forEach(id => this.#changedIds.add(id));
    if (!this.#complete || !this.sets) return this.#update();
    // Comparing everything again takes a while on a phone, so the list is there before, without the words that are gone
    if (this.#changedIds.size <= MAX_SINGLE_UPDATES) await this.#readChanged();
    // Not every change is announced
    if (await this.api().countEntries(undefined, undefined) !== this.#outlines.size) this.#complete = false;
    void this.#update();
  }

  /** Call when the page closes. Changes are then only noted, and read when it opens again. */
  close(): void {
    this.#open = false;
  }

  entriesChanged(ids: string[]): void {
    // Everything is still going to be read
    if (!this.#complete && !this.#work) return;
    ids.forEach(id => this.#changedIds.add(id));
    if (this.#open) void this.#update();
  }

  /** For when writing systems or the marks of affixes changed. */
  async compareAgain(): Promise<void> {
    this.#words.clear();
    this.#wordsChanged();
    if (this.#complete) await this.#update();
  }

  /** One at a time. What changes meanwhile is read right after. */
  #update(): Promise<void> {
    this.#work ??= (async () => {
      try {
        // A sync or a merge reports several changes in a row
        if (this.#complete) await delay(50);
        while (!this.#complete || this.#changedIds.size || this.#outdated) {
          if (!this.#complete || this.#changedIds.size > MAX_SINGLE_UPDATES) await this.#readAll();
          else if (this.#changedIds.size) await this.#readChanged();
          if (this.#outdated) await this.#compare();
        }
      } finally {
        this.#work = undefined;
        this.progress = undefined;
      }
    })();
    return this.#work;
  }

  /** Stops a comparison that is running: its result would have words that are gone. */
  #wordsChanged(): void {
    this.#outdated = true;
    this.#version++;
  }

  async #readAll(): Promise<void> {
    this.#changedIds.clear();
    const outlines = new Map<string, IEntryOutline>();
    const total = await this.api().countEntries(undefined, undefined);
    let last = '';
    for (let done = 0; ;) {
      this.progress = {done, total};
      // Each page begins with the last word of the one before
      const page = await this.api().getEntryOutlines(done, PAGE_SIZE + 1);
      // They are sorted by id. After a delete the rest moves up, so go back, or some would be skipped.
      if (done && (!page.length || page[0].id > last)) {
        done -= PAGE_SIZE;
        continue;
      }
      page.forEach(outline => outlines.set(outline.id, outline));
      if (page.length <= PAGE_SIZE) break;
      last = page[PAGE_SIZE].id;
      done += PAGE_SIZE;
    }
    this.#outlines = outlines;
    this.#words.clear();
    this.#complete = true;
    this.#wordsChanged();
  }

  async #readChanged(): Promise<void> {
    const ids = [...this.#changedIds];
    if (!ids.length) return;
    this.#changedIds.clear();
    let entries;
    try {
      entries = await this.api().getEntriesByIds(ids);
    } catch (error) {
      ids.forEach(id => this.#changedIds.add(id));
      throw error;
    }
    const read = new Map(entries.map(({id, lexemeForm, citationForm, morphType, senses}): [string, IEntryOutline] =>
      [id, {id, lexemeForm, citationForm, morphType, senses: senses.map(({gloss, partOfSpeechId}) => ({gloss, partOfSpeechId}))}]));
    // Also for changes that don't matter here, such as a new example
    this.revision++;
    if (ids.every(id => JSON.stringify(sorted(read.get(id))) === JSON.stringify(sorted(this.#outlines.get(id))))) return;
    for (const id of ids) {
      const outline = read.get(id);
      this.#words.delete(id);
      if (outline) this.#outlines.set(id, outline);
      else this.#outlines.delete(id);
    }
    this.sets = this.sets && withoutWords(this.sets, new Set(ids.filter(id => !read.has(id))));
    this.#wordsChanged();
  }

  async #compare(): Promise<void> {
    const version = this.#version;
    const isCurrent = () => version === this.#version;
    const {vernacularNoAudio, analysisNoAudio} = this.writingSystems;
    const writingSystems: DuplicateCheckWritingSystems = {vernacularNoAudio, analysisNoAudio, headword: (word, wsId) => this.writingSystems.headword(word, wsId)};
    const outlines = [...this.#outlines.values()];
    const known = this.#words;
    const likely = new Set(this.sets?.filter(set => set.likely).map(({key}) => key));
    const sets = await inSlices((function* () {
      const words: ComparableWord[] = [];
      for (const outline of outlines) {
        let word = known.get(outline.id);
        if (!word) known.set(outline.id, word = comparable(outline, writingSystems));
        words.push(word);
        yield;
      }
      return yield* findDuplicateSets(words, likely);
    })(), isCurrent);
    if (!sets || !isCurrent()) return;
    this.#outdated = false;
    this.sets = sets;
    this.revision++;
  }
}

/** One reads glosses in another order than the other */
function sorted(outline: IEntryOutline | undefined): unknown {
  const text = (values: object) => JSON.stringify(Object.entries(values).sort());
  return outline && [text(outline.lexemeForm), text(outline.citationForm), outline.morphType,
    outline.senses.map(({gloss, partOfSpeechId}) => `${text(gloss)}${partOfSpeechId ?? ''}`).sort()];
}
