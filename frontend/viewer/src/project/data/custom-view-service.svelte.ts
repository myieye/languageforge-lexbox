import {type ICustomView} from '$lib/dotnet-types';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import type {DetachedResourceReturn} from '$project/detached-resource';
import type {DefaultViewId} from '$lib/views/default-view';

const symbol = Symbol.for('fw-lite-custom-view-service');

export function useCustomViewService(): CustomViewService {
  const projectContext = useProjectContext();
  return projectContext.getOrAdd(symbol, () => new CustomViewService(projectContext));
}

export class CustomViewService {
  #projectContext: ProjectContext;
  #customViewsResource: DetachedResourceReturn<ICustomView[]>;
  #defaultViewResource: DetachedResourceReturn<DefaultViewId>;

  constructor(projectContext: ProjectContext) {
    this.#projectContext = projectContext;
    this.#customViewsResource = projectContext.apiResource([], async (api) => {
      if (!this.#supported) return [];
      return api.getCustomViews();
    });
    this.#defaultViewResource = projectContext.apiResource<DefaultViewId>(undefined, async (api) => {
      if (!this.#supported) return undefined;
      return (await api.getDefaultView()) ?? null;
    });
  }

  /** Undefined until it is known. The type of project tells before the features arrive, and the word list waits for the views */
  get #supported(): boolean | undefined {
    const context = this.#projectContext;
    if (context.projectType) return context.projectType === 'crdt';
    return context.featuresSettled ? !!context.features.customViews : undefined;
  }

  current: ICustomView[] = $derived.by(() => {
    if (!this.#supported) return [];
    return this.#customViewsResource.current
      .toSorted((a, b) => a.name.localeCompare(b.name));
  });

  /** The view for people who haven't chosen one. Undefined when it isn't known, see {@link DefaultViewId} */
  defaultViewId: DefaultViewId = $derived.by(() => {
    if (!this.#supported) return undefined;
    return this.#defaultViewResource.current;
  });

  defaultViewFailed: boolean = $derived.by(() => !!this.#defaultViewResource.error);

  /** Whether the views and the default have arrived, failed, or don't exist in this project */
  settled: boolean = $derived.by(() => {
    if (this.#supported === undefined) return false;
    if (!this.#supported) return true;
    // Reading them starts loading both at once
    void this.#customViewsResource.current;
    void this.#defaultViewResource.current;
    return [this.#customViewsResource, this.#defaultViewResource].every((r) => r.loaded || !!r.error);
  });

  async refresh(): Promise<void> {
    if (!this.#supported) return;
    await Promise.all([this.#customViewsResource.refetch(), this.#defaultViewResource.refetch()]);
  }

  /**
   * What the project says at this moment. Leaves {@link current} alone, so that no field moves in an open word.
   * The default is undefined when it couldn't be read.
   */
  async newest(): Promise<{customViews: ICustomView[]; defaultViewId: DefaultViewId}> {
    if (!this.#supported) return {customViews: [], defaultViewId: undefined};
    try {
      const api = this.#projectContext.api;
      const [customViews, defaultViewId] = await Promise.all([api.getCustomViews(), api.getDefaultView()]);
      this.#defaultViewResource.mutate(defaultViewId ?? null);
      return {customViews, defaultViewId: defaultViewId ?? null};
    } catch (error) {
      console.warn('Could not read the default view', error);
      return {customViews: [], defaultViewId: undefined};
    }
  }

  async setDefaultView(viewId: string): Promise<void> {
    await this.#projectContext.api.setDefaultView(viewId);
    this.#defaultViewResource.mutate(viewId);
  }

  async add(customView: ICustomView): Promise<ICustomView> {
    const created = await this.#projectContext.api.createCustomView(customView);
    await this.#customViewsResource.refetch();
    return created;
  }

  /** @param before what the user started from, so that marks they left alone don't undo those that arrived meanwhile */
  async update(customView: ICustomView, before?: ICustomView): Promise<ICustomView> {
    const updated = await this.#projectContext.api.updateCustomView(customView, before);
    await this.#customViewsResource.refetch();
    return updated;
  }

  async delete(viewId: string): Promise<void> {
    await this.#projectContext.api.deleteCustomView(viewId);
    await this.#customViewsResource.refetch();
  }
}
