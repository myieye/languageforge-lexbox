import {DotnetService, ViewBase} from '$lib/dotnet-types';
import {PreferenceKey} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {tryUseService} from '$lib/services/service-provider';
import type {View} from '$lib/views/view-data';

/** `ask` ends in the number of project openings that may still ask: ignoring the question three times is an answer too. */
type StoredStartView = `${ViewBase}` | `ask:${number}` | 'closed' | 'existing';

/**
 * Asks people who are new to the app, once per device, which view they want to start with. The answer is the view of
 * every project where they haven't chosen one.
 */
export class StartView {
  #stored = $state<StoredStartView>();
  #loaded: Promise<void> | undefined;
  #loading = $state(false);
  /** Whether the open project shows the question */
  #asked = false;

  /** The answer, if there is one. */
  get view(): ViewBase | undefined {
    return Object.values(ViewBase).find(base => base.toString() === this.#stored);
  }

  get asking(): boolean {
    return !!this.#stored?.startsWith('ask:');
  }

  get loading(): boolean {
    return this.#loading;
  }

  /** Call it when the app starts: whether somebody is new can't be told later. */
  load(): Promise<void> {
    if (this.#loaded) return this.#loaded;
    this.#loading = true;
    return this.#loaded = this.#load().finally(() => this.#loading = false);
  }

  async #load(): Promise<void> {
    try {
      const preferences = tryUseService(DotnetService.PreferencesService);
      if (!preferences) return;
      const stored = await preferences.get(PreferenceKey.StartView) as StoredStartView | undefined;
      if (stored) {
        this.#stored = stored === 'ask:0' ? 'closed' : stored;
        return;
      }
      const isNew = await this.#isNew();
      if (isNew !== undefined) this.#stored = await this.#store(isNew ? 'ask:3' : 'existing');
    } catch (error) {
      // Better not to ask somebody new than to ask somebody who has used the app for years
      console.error('Failed to find out whether to ask for a view', error);
    }
  }

  /** Undefined when the host can't tell. */
  async #isNew(): Promise<boolean | undefined> {
    const projects = tryUseService(DotnetService.CombinedProjectsService);
    if (!projects) return undefined;
    // Where the view was kept until April 2026. Before March there was no last page, and FieldWorks projects leave no other trace
    if (localStorage.getItem('currentView')) return false;
    if (await tryUseService(DotnetService.PreferencesService)?.get(PreferenceKey.AppLastUrl)) return false;
    return !(await projects.localProjects()).some(project => project.crdt);
  }

  /** For each opening of a project. The question can still be answered after the last one that asks. */
  async askOnce(): Promise<boolean> {
    const left = this.asking ? Number(this.#stored!.slice('ask:'.length)) : 0;
    this.#asked = left > 0;
    if (!this.#asked) return false;
    const stored = await this.#store(`ask:${left - 1}`);
    // Answered in this window in the meantime
    if (!this.asking) return false;
    this.#stored = stored;
    return this.asking;
  }

  /** While the question shows, any choice of a view answers it, wherever it is made. A custom view says nothing about other projects. */
  async answer(view: View): Promise<void> {
    if (!this.asking || !this.#asked) return;
    const answer = view.id === view.base.toString() ? view.base : 'closed';
    this.#stored = answer;
    this.#stored = await this.#store(answer);
  }

  async close(): Promise<void> {
    this.#stored = 'closed';
    await this.#store('closed');
  }

  /** Returns what counts from now on: another window may have ended the question, and the first answer stands. */
  async #store(value: StoredStartView): Promise<StoredStartView> {
    try {
      const preferences = tryUseService(DotnetService.PreferencesService);
      const stored = await preferences?.get(PreferenceKey.StartView) as StoredStartView | undefined;
      if (stored && !stored.startsWith('ask:')) return stored;
      await preferences?.set(PreferenceKey.StartView, value);
    } catch (error) {
      console.error('Failed to remember the view to start with', error);
    }
    return value;
  }
}

export const startView = new StartView();
