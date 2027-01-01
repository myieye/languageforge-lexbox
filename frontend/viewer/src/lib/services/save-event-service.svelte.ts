import {useProjectContext} from '$project/project-context.svelte';

export type SaveEvent = { saving: true } | { saved: true } | { status: 'saved-to-disk' | 'failed-to-save' };

const symbol = Symbol.for('fw-lite-save-event-service');
export function useSaveHandler(): SaveHandler {
  const projectContext = useProjectContext();
  return projectContext.getOrAdd(symbol, () => new SaveHandler());
}

export class SaveHandler {
  currentEvent: SaveEvent = $state({ status: 'saved-to-disk'});
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- nothing shows it
  #running = new Set<Promise<unknown>>();

  /** When every save that was started is done, whether it worked or not */
  async settled(): Promise<void> {
    while (this.#running.size) await Promise.allSettled(this.#running);
  }

  handleSave<T>(saveAction: () => Promise<T> ): Promise<T> {
    const save = this.#save(saveAction).finally(() => this.#running.delete(save));
    this.#running.add(save);
    return save;
  }

  async #save<T>(saveAction: () => Promise<T> ): Promise<T> {
    this.currentEvent = { saving: true };
    let threw = false;
    try {
      return await saveAction();
    } catch (e) {
      this.currentEvent = { status: 'failed-to-save' };
      threw = true;
      throw e;
    } finally {
      if (!threw)
        this.currentEvent = { saved: true };
    }
  }
}
