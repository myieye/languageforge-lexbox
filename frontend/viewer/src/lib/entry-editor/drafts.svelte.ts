import {untrack} from 'svelte';
import {SvelteMap} from 'svelte/reactivity';

import {tryStorage} from '$lib/utils/try-storage';
import {useProjectContext} from '$project/project-context.svelte';

/**
 * What was typed but not handed in, by the id of what it is about. Only on this device: it survives a reload, but not
 * closing the tab or app.
 */
export class Drafts<T> {
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- only a cache
  readonly #byKey = new Map<string, SvelteMap<string, T>>();

  /** `user` can be known later than this is created. Each has drafts of their own, and gets those from before anybody was signed in. */
  constructor(private readonly storageKey: string, private readonly user: () => string | undefined = () => undefined) {}

  get #drafts(): SvelteMap<string, T> {
    let drafts = this.#byKey.get(this.#key);
    if (!drafts) {
      const nobodys = this.user() ? this.#read(this.#keyOf('')) : [];
      drafts = new SvelteMap([...nobodys, ...this.#read(this.#key)]);
      this.#byKey.set(this.#key, drafts);
      if (nobodys.length) {
        this.#byKey.delete(this.#keyOf(''));
        tryStorage((storage) => storage.removeItem(this.#keyOf('')));
        this.#store();
      }
    }
    return drafts;
  }

  get #key(): string {
    return this.#keyOf(this.user() ?? '');
  }

  #keyOf(user: string): string {
    return `${this.storageKey}:${user}`;
  }

  #read(key: string): [string, T][] {
    const open = this.#byKey.get(key);
    if (open) return [...open];
    return tryStorage((storage) => JSON.parse(storage.getItem(key) ?? '[]') as [string, T][]) ?? [];
  }

  get(id: string): T | undefined {
    return this.#drafts.get(id);
  }

  get newestFirst(): T[] {
    return [...this.#drafts.values()].reverse();
  }

  set(id: string, draft: T): void {
    this.#drafts.delete(id);
    this.#drafts.set(id, draft);
    this.#store();
  }

  delete(id: string): void {
    if (this.#drafts.delete(id)) this.#store();
  }

  #store(): void {
    const drafts = untrack(() => JSON.stringify([...this.#drafts]));
    tryStorage((storage) => storage.setItem(this.#key, drafts));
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
