import {onDestroy} from 'svelte';
import {useProjectEventBus} from '$lib/services/event-bus';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';

type Notice = {id: string, entryId: string, isOnlyWay: boolean, dismiss: () => void};

/**
 * The notices about something deleted that a project has on the screen. A newer one replaces the one before it,
 * except one that is the only way to get its entry back.
 */
class OpenNotice {
  #open: Notice[] = [];
  #projectClosed = false;

  constructor(private projectContext: ProjectContext) {}

  /** @param options.partId what was deleted from the entry, if not the entry itself */
  show(entryId: string, display: () => () => void, {partId, isOnlyWay = false}: {partId?: string, isOnlyWay?: boolean} = {}) {
    if (this.#projectClosed) return;
    const id = partId ?? entryId;
    this.#dismiss(notice => notice.id === id || !notice.isOnlyWay);
    this.#open.push({id, entryId, isOnlyWay, dismiss: display()});
  }

  dismiss(id: string) {
    this.#dismiss(notice => notice.id === id);
  }

  #dismiss(isOver: (notice: Notice) => boolean) {
    const over = this.#open.filter(isOver);
    this.#open = this.#open.filter(notice => !over.includes(notice));
    over.forEach(notice => notice.dismiss());
  }

  async dismissIfBack() {
    await Promise.all(this.#open.map(async checked => {
      const {id, entryId} = checked;
      const entry = await this.projectContext.api.getEntry(entryId);
      const isBack = entry && !entry.deletedAt
        && (id === entryId || entry.senses.some(s => s.id === id || s.exampleSentences.some(e => e.id === id)));
      // Meanwhile it can have been deleted again, with a new notice
      if (isBack) this.#dismiss(notice => notice === checked);
    }));
  }

  closeProject() {
    this.#projectClosed = true;
    this.#dismiss(() => true);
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
