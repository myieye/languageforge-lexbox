import {untrack} from 'svelte';
import {SvelteMap} from 'svelte/reactivity';

import {keepDrafts} from './kept-drafts';
import {tryStorage} from '$lib/utils/try-storage';
import {useProjectContext} from '$project/project-context.svelte';

type Stored<T> = [id: string, draft: T, keptAt: number];

/**
 * What was typed but not handed in, by the id of what it is about. Only on this device, where it survives a reload and,
 * by `bringBackDrafts`, closing the tab or app.
 */
export class Drafts<T> {
  readonly #changed = new SvelteMap<string, Stored<T>[]>();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- what was stored; can be read in a $derived, where nothing reactive may be written
  readonly #stored = new Map<string, Stored<T>[]>();

  /** `user` can be known later than this is created. Each has drafts of their own, and gets those from before anybody was signed in. */
  constructor(private readonly storageKey: string, private readonly user: () => string | undefined = () => undefined) {}

  /** Oldest first */
  get #drafts(): Stored<T>[] {
    const user = this.user();
    return [...(user ? this.#draftsOf('') : []), ...this.#draftsOf(user)];
  }

  #draftsOf(user: string | undefined): Stored<T>[] {
    const key = this.#keyOf(user);
    return this.#changed.get(key) ?? this.#read(key);
  }

  #keyOf(user = ''): string {
    return `${this.storageKey}:${user}`;
  }

  #read(key: string): Stored<T>[] {
    let drafts = this.#stored.get(key);
    if (!drafts) {
      drafts = tryStorage((storage) => JSON.parse(storage.getItem(key) ?? '[]') as Stored<T>[]) ?? [];
      this.#stored.set(key, drafts);
    }
    return drafts;
  }

  get(id: string): T | undefined {
    return this.#drafts.findLast(([key]) => key === id)?.[1];
  }

  get ids(): string[] {
    return this.#drafts.map(([id]) => id);
  }

  get newestFirst(): T[] {
    return this.#drafts.map(([, draft]) => draft).reverse();
  }

  set(id: string, draft: T): void {
    this.#store([...this.#without(id), [id, draft, Date.now()]]);
  }

  delete(id: string): void {
    const others = this.#without(id);
    if (others.length < untrack(() => this.#drafts.length)) this.#store(others);
  }

  #without(id: string): Stored<T>[] {
    return untrack(() => this.#drafts.filter(([key]) => key !== id));
  }

  /** From now on they belong to this user. */
  #store(drafts: Stored<T>[]): void {
    const user = untrack(this.user);
    this.#changed.set(this.#keyOf(user), drafts);
    if (user) this.#changed.set(this.#keyOf(), []);
    const json = JSON.stringify(drafts);
    keepDrafts({[this.#keyOf()]: '[]', [this.#keyOf(user)]: json});
    tryStorage((storage) => {
      storage.setItem(this.#keyOf(user), json);
      if (user) storage.removeItem(this.#keyOf());
    });
  }
}

export function useDrafts<T>(kind: 'task' | 'new-entry' | 'new-object' | 'allomorph' | 'picture' | 'sent-picture' | 'comment'): Drafts<T> {
  const project = useProjectContext();
  return project.getOrAdd(
    Symbol.for(`fw-lite-drafts-${kind}`),
    // The type too: a FieldWorks project and its copy share their code and ids.
    () => new Drafts<T>(`draft-${kind}:${project.projectType}:${project.projectCode}`, () => project.projectData?.lastUserId),
  );
}
