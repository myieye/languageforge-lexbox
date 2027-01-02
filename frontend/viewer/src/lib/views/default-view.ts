import {ViewBase} from '$lib/dotnet-types';
import {FW_LITE_VIEW, type View} from './view-data';

/** What the project says: a view id, null when no default was ever set, undefined when it isn't known (not loaded, failed, or a FieldWorks project) */
export type DefaultViewId = string | null | undefined;

/** The view of somebody without a choice of their own. A default that was deleted, or that only a later version has, doesn't count */
export function projectDefaultView(views: View[], defaultViewId: DefaultViewId): View {
  return views.find(v => v.id === defaultViewId) ?? FW_LITE_VIEW;
}

export function viewAtOpening(views: View[], ownChoice: string, defaultViewId: DefaultViewId): View {
  return views.find(v => v.id === ownChoice) ?? projectDefaultView(views, defaultViewId);
}

/**
 * What to store when somebody picks a view. Empty means no own choice: they follow the default from then on.
 * @param newestDefaultViewId as it is now, which may differ from the one the project was opened with
 */
export function choiceToStore(views: View[], pickedViewId: string, newestDefaultViewId: DefaultViewId): string {
  if (newestDefaultViewId === undefined) return pickedViewId;
  return pickedViewId === projectDefaultView(views, newestDefaultViewId).id ? '' : pickedViewId;
}

/** Before there were defaults, going back to Lite stored Lite. It meant the same as no choice, so it mustn't block the first default */
export function choiceToKeepAtOpening(ownChoice: string, defaultViewId: DefaultViewId): string {
  return defaultViewId === null && ownChoice === String(ViewBase.FwLite) ? '' : ownChoice;
}
