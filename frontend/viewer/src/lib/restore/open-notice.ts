import {onDestroy} from 'svelte';
import {useProjectEventBus} from '$lib/services/event-bus';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';

/**
 * The one notice that offers to take back a deletion, a merge or an added meaning that a project can have on the screen: a newer one replaces it.
 * It goes after a while if the same can still be done elsewhere, as in the history, and stays if it is the only way.
 */
export class OpenNotice {
  #current?: {id: string, entryId?: string, dismiss: () => void};
  #projectClosed = false;

  constructor(private projectContext: ProjectContext) {}

  /**
   * Replaces the earlier notice
   * @param entryId what was deleted or merged away
   * @param partId what was deleted from the entry, if not the entry itself
   */
  show(entryId: string, display: () => () => void, partId?: string) {
    this.#replace({id: partId ?? entryId, entryId}, display);
  }

  /** The same for something that was added. That it exists doesn't end the notice. */
  showForAdded(id: string, display: () => () => void) {
    this.#replace({id}, display);
  }

  #replace(shown: {id: string, entryId?: string}, display: () => () => void) {
    if (this.#projectClosed) return;
    this.#current?.dismiss();
    this.#current = {...shown, dismiss: display()};
  }

  dismiss(id: string) {
    if (this.#current?.id !== id) return;
    this.#current.dismiss();
    this.#current = undefined;
  }

  async dismissIfBack() {
    const checked = this.#current;
    if (!checked?.entryId) return;
    const {id, entryId} = checked;
    const entry = await this.projectContext.api.getEntry(entryId);
    // Meanwhile it can have been deleted again, with a new notice
    const isBack = entry && !entry.deletedAt
      && (id === entryId || entry.senses.some(s => s.id === id || s.exampleSentences.some(e => e.id === id)));
    if (isBack && checked === this.#current) this.dismiss(id);
  }

  closeProject() {
    this.#projectClosed = true;
    this.#current?.dismiss();
  }
}

const openNoticeSymbol = Symbol.for('fw-lite-deleted-notice');
export function useOpenNotice(): OpenNotice {
  const projectContext = useProjectContext();
  return projectContext.getOrAdd(openNoticeSymbol, () => new OpenNotice(projectContext));
}

/** For the component that is there as long as the project is open */
export function watchOpenNotice() {
  const openNotice = useOpenNotice();
  // Also covers other windows and syncs. Any change counts: a sync that deletes and restores an entry only reports the deletion.
  useProjectEventBus().onEntriesChanged(() => void openNotice.dismissIfBack());
  onDestroy(() => openNotice.closeProject());
}
