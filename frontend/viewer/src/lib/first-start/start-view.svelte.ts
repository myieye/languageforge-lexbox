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
      if (isNew !== undefined) await this.#store(isNew ? 'ask:3' : 'existing');
    } catch (error) {
      // Better not to ask somebody new than to ask somebody who has used the app for years
      console.error('Failed to find out whether to ask for a view', error);
    }
  }

  /** Undefined when the host can't tell. */
  async #isNew(): Promise<boolean | undefined> {
    const projects = tryUseService(DotnetService.CombinedProjectsService);
    if (!projects) return undefined;
    if (await tryUseService(DotnetService.PreferencesService)?.get(PreferenceKey.AppLastUrl)) return false;
    return !(await projects.localProjects()).some(project => project.crdt);
  }

  /** For each opening of a project. The question can still be answered after the last one that asks. */
  askOnce(): boolean {
    const left = this.asking ? Number(this.#stored!.slice('ask:'.length)) : 0;
    if (left <= 0) return false;
    void this.#store(`ask:${left - 1}`);
    return true;
  }

  /** Any choice of a view answers the question, wherever it is made. A custom view says nothing about other projects. */
  answer(view: View): Promise<void> {
    if (!this.asking) return Promise.resolve();
    return this.#store(view.id === view.base.toString() ? view.base : 'closed');
  }

  close(): Promise<void> {
    return this.#store('closed');
  }

  async #store(value: StoredStartView): Promise<void> {
    this.#stored = value;
    try {
      await tryUseService(DotnetService.PreferencesService)?.set(PreferenceKey.StartView, value);
    } catch (error) {
      console.error('Failed to remember the view to start with', error);
    }
  }
}

export const startView = new StartView();
