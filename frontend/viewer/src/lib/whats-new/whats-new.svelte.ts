import {DotnetService} from '$lib/dotnet-types';
import {PreferenceKey} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {tryUseService} from '$lib/services/service-provider';
import {releasedBefore, whatsNewEntries, type WhatsNewEntry} from './entries';

export const seenKey = 'WhatsNewSeen';
const listLength = 10;

/**
 * Knows which headlines are new on this device. It remembers ids rather than a version, so skipped versions, older
 * versions and development builds need no special treatment.
 */
export class WhatsNew {
  readonly #entries: readonly WhatsNewEntry[];
  #seen: string[] = [];
  #loaded: Promise<void> | undefined;
  #new = $state.raw<readonly WhatsNewEntry[]>([]);
  #announce = $state(false);

  constructor(entries: readonly WhatsNewEntry[] = whatsNewEntries) {
    this.#entries = entries;
  }

  /** New since the user last looked. Stays the same until the app is restarted, so that looking twice shows the same. */
  get new(): readonly WhatsNewEntry[] {
    return this.#new;
  }

  get earlier(): readonly WhatsNewEntry[] {
    return this.#entries
      .filter(entry => !this.#new.includes(entry))
      .slice(0, Math.max(0, listLength - this.#new.length));
  }

  /** Whether to draw attention to what is new. */
  get announce(): boolean {
    return this.#announce;
  }

  load(): Promise<void> {
    return this.#loaded ??= this.#load();
  }

  async #load(): Promise<void> {
    // There, FW Lite is only a panel in another app
    if (location.pathname.startsWith('/paratext/')) return;
    try {
      const preferences = tryUseService(DotnetService.PreferencesService);
      if (!preferences) return;
      const [seen, lastUrl] = await Promise.all([preferences.get(seenKey), preferences.get(PreferenceKey.AppLastUrl)]);
      this.#seen = seen ? seen.split(' ') : [...releasedBefore];
      // Without a last page this is the first start ever, and to a new user everything is new
      if (!seen && !lastUrl) {
        await this.#saveSeen();
        return;
      }
      this.#new = this.#entries.filter(entry => !this.#seen.includes(entry.id));
      this.#announce = this.#new.length > 0;
    } catch (error) {
      console.error('Failed to find out what is new', error);
    }
  }

  /** The user looked at the list, or doesn't want to. */
  async markSeen(): Promise<void> {
    await this.load();
    try {
      await this.#saveSeen();
    } catch (error) {
      console.error('Failed to remember that the user saw what is new', error);
    }
  }

  stopAnnouncing(): void {
    this.#announce = false;
  }

  async #saveSeen(): Promise<void> {
    // Keeps ids that this version doesn't have, for people who go back to an older version for a while
    const added = this.#entries.map(entry => entry.id).filter(id => !this.#seen.includes(id));
    await tryUseService(DotnetService.PreferencesService)?.set(seenKey, [...this.#seen, ...added].join(' '));
  }
}

export const whatsNew = new WhatsNew();
