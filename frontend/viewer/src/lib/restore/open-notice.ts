import {onDestroy} from 'svelte';
import {useProjectEventBus} from '$lib/services/event-bus';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';

/** The one notice about a deleted entry that a project can have on the screen */
class OpenNotice {
  #current?: {entryId: string, dismiss: () => void};
  #projectClosed = false;

  constructor(private projectContext: ProjectContext) {}

  /** Replaces the notice about an earlier deletion */
  show(entryId: string, display: () => () => void) {
    if (this.#projectClosed) return;
    this.#current?.dismiss();
    this.#current = {entryId, dismiss: display()};
  }

  dismiss(entryId: string) {
    if (this.#current?.entryId !== entryId) return;
    this.#current.dismiss();
    this.#current = undefined;
  }

  async dismissIfBack() {
    const checked = this.#current;
    if (!checked) return;
    const entry = await this.projectContext.api.getEntry(checked.entryId);
    // Meanwhile it can have been deleted again, with a new notice
    if (entry && !entry.deletedAt && checked === this.#current) this.dismiss(checked.entryId);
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
