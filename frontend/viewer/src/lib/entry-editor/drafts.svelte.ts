import {untrack} from 'svelte';
import {SvelteMap} from 'svelte/reactivity';

import {tryStorage} from '$lib/utils/try-storage';
import {useProjectContext} from '$project/project-context.svelte';

/**
 * What was typed but not handed in, by the id of what it is about. Only on this device: it survives a reload, but not
 * closing the tab or app.
 */
export class Drafts<T> {
  readonly #drafts: SvelteMap<string, T>;

  constructor(private readonly storageKey: string) {
    const stored = tryStorage((storage) => JSON.parse(storage.getItem(storageKey) ?? '[]') as [string, T][]);
    this.#drafts = new SvelteMap(stored);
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
    tryStorage((storage) => storage.setItem(this.storageKey, drafts));
  }
}

export function useDrafts<T>(kind: 'task' | 'new-entry' | 'new-object' | 'allomorph' | 'picture' | 'sent-picture' | 'comment', userId = ''): Drafts<T> {
  const project = useProjectContext();
  return project.getOrAdd(
    Symbol.for(`fw-lite-drafts-${kind}:${userId}`),
    // The type too: a FieldWorks project and its copy share their code and ids.
    () => new Drafts<T>(`draft-${kind}:${project.projectType}:${project.projectCode}:${userId}`),
  );
}
