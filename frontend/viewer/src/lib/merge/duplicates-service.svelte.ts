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
import {findDuplicateSets, inSlices, type DuplicateSet} from './duplicate-sets';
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
  #changedIds = new Set<string>();
  #work?: Promise<void>;
  #complete = false;
  #open = false;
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
    await this.decisions.remove(this.decisions.items.filter(decision => isAbout(decision, set)));
    if (status !== 'check') await this.decisions.add(toDecision(set, status));
  }

  /** Call when the page opens. Reads only what is new since the last time. */
  async open(): Promise<void> {
    this.#open = true;
    // The news of the merge that the user comes back from may still be on its way
    this.lastOpened?.set.ids.forEach(id => this.#changedIds.add(id));
    if (this.#complete && await this.api().countEntries(undefined, undefined) !== this.#outlines.size) this.#complete = false;
    if (!this.#complete || this.#changedIds.size) await this.#update();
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
    if (!this.#complete) return;
    await this.#compare();
  }

  /** One at a time. What changes meanwhile is read right after. */
  #update(): Promise<void> {
    this.#work ??= (async () => {
      try {
        // A sync or a merge reports several changes in a row
        if (this.#complete) await delay(50);
        while (!this.#complete || this.#changedIds.size) {
          if (this.#complete && this.#changedIds.size <= MAX_SINGLE_UPDATES) await this.#readChanged();
          else await this.#readAll();
          await this.#compare();
        }
      } finally {
        this.#work = undefined;
        this.progress = undefined;
      }
    })();
    return this.#work;
  }

  async #readAll(): Promise<void> {
    this.#changedIds.clear();
    const outlines = new Map<string, IEntryOutline>();
    const total = await this.api().countEntries(undefined, undefined);
    let page: IEntryOutline[];
    let done = 0;
    do {
      this.progress = {done, total};
      page = await this.api().getEntryOutlines(done, PAGE_SIZE);
      page.forEach(outline => outlines.set(outline.id, outline));
      done += page.length;
    } while (page.length === PAGE_SIZE);
    this.#outlines = outlines;
    this.#complete = true;
  }

  async #readChanged(): Promise<void> {
    const ids = [...this.#changedIds];
    this.#changedIds.clear();
    try {
      const entries = await this.api().getEntriesByIds(ids);
      ids.forEach(id => this.#outlines.delete(id));
      entries.forEach(({id, lexemeForm, citationForm, morphType, senses}) => this.#outlines.set(id, {id, lexemeForm, citationForm, morphType, senses}));
    } catch (error) {
      ids.forEach(id => this.#changedIds.add(id));
      throw error;
    }
  }

  async #compare(): Promise<void> {
    const version = ++this.#version;
    const isCurrent = () => version === this.#version;
    const {vernacularNoAudio, analysisNoAudio} = this.writingSystems;
    const writingSystems: DuplicateCheckWritingSystems = {vernacularNoAudio, analysisNoAudio, headword: (word, wsId) => this.writingSystems.headword(word, wsId)};
    const outlines = [...this.#outlines.values()];
    const sets = await inSlices((function* () {
      const words: ComparableWord[] = [];
      for (const outline of outlines) {
        words.push(comparable(outline, writingSystems));
        yield;
      }
      return yield* findDuplicateSets(words);
    })(), isCurrent);
    if (!sets || !isCurrent()) return;
    this.sets = sets;
    this.revision++;
  }
}
