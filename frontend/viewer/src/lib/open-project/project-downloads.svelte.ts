import type {ICombinedProjectsService, IProjectModel} from '$lib/dotnet-types';
import {logError} from '$lib/errors/global-errors';
import {AppNotification} from '$lib/notifications/notifications';
import {gt} from 'svelte-i18n-lingui';
import {SvelteSet} from 'svelte/reactivity';

const downloading = new SvelteSet<string>();
let homeVersion = $state(0);
let finished = $state(0);

export const projectDownloads = {
  isDownloading: (code: string): boolean => downloading.has(code),
  /** Counts the downloads that have ended, whether they worked or not */
  get finished() {
    return finished;
  },
  /** Changes when the home page has to load its projects again, because something happened outside of it */
  get homeVersion() {
    return homeVersion;
  },
  refreshHome(): void {
    homeVersion++;
  },
};

/** The words are those of CombinedProjectsService.DownloadProject */
function isSyncFailure(error: unknown): boolean {
  return String(error).includes("couldn't be downloaded");
}

/** Downloads a project once, and shows it in a toast that stays when the user moves on. It counts as downloading until `loaded` is done. */
export async function downloadProject(projectsService: ICombinedProjectsService, project: IProjectModel, open: () => void, loaded?: () => Promise<void>): Promise<void> {
  if (downloading.has(project.code)) return;
  downloading.add(project.code);
  try {
    const download = projectsService.downloadProject(project);
    AppNotification.promise(download, {
      loading: gt`Downloading ${project.name}...`,
      success: () => gt`Downloaded ${project.name}`,
      error: (error) => isSyncFailure(error)
        ? gt`Failed to download ${project.name}. Check that you are online and logged in, then try again.`
        : gt`Failed to download ${project.name}`,
      timeout: 'short',
      errorTimeout: 'long',
      action: {
        label: gt`Open`,
        onClick: open,
      },
    });
    try {
      await download;
    } catch (error) {
      if (!isSyncFailure(error)) throw error;
      logError(error); // the toast says what to do
      return;
    }
    await loaded?.();
  } finally {
    downloading.delete(project.code);
    finished++;
  }
}
