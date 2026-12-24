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

  /** The one that was changed last. */
  get newest(): T | undefined {
    return [...this.#drafts.values()].at(-1);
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

export function useDrafts<T>(kind: 'task' | 'new-entry' | 'new-object' | 'comment'): Drafts<T> {
  const project = useProjectContext();
  return project.getOrAdd(
    Symbol.for(`fw-lite-drafts-${kind}`),
    // The type too: a FieldWorks project and its copy share their code and ids.
    () => new Drafts<T>(`draft-${kind}:${project.projectType}:${project.projectCode}`),
  );
}
