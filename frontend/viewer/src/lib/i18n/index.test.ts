import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {get} from 'svelte/store';
import {locale} from 'svelte-i18n-lingui';
import {DotnetService} from '$lib/dotnet-types';
import {setLanguage, startLanguage} from '.';

const preferences = {get: vi.fn(), set: vi.fn(), remove: vi.fn()};
const config: {uiLanguage?: string} = {};
vi.mock('$lib/services/service-provider', () => ({
  tryUseService: (key: DotnetService) => (
    {[DotnetService.PreferencesService]: preferences, [DotnetService.FwLiteConfig]: config}[key as string]
  ),
}));

describe('the language the app starts in', () => {
  beforeEach(() => {
    vi.spyOn(navigator, 'languages', 'get').mockReturnValue(['fr-CA', 'en-US']);
    preferences.get.mockResolvedValue(undefined);
    preferences.set.mockResolvedValue(undefined);
  });

  afterEach(() => {
    localStorage.clear();
    vi.restoreAllMocks();
    vi.resetAllMocks();
    vi.useRealTimers();
    delete config.uiLanguage;
    locale.set('en', {});
  });

  it('is the language of the device if nobody chose one', async () => {
    await startLanguage({fr: 1});
    expect(get(locale)).toBe('fr');
  });

  it('is not remembered as a choice', async () => {
    await startLanguage({fr: 1});
    expect(localStorage.getItem('locale')).toBeNull();
    expect(preferences.set).not.toHaveBeenCalledWith('locale', expect.anything());
    await startLanguage({});
    expect(get(locale)).toBe('en');
  });

  it.each(['en', 'es'])('is the chosen %s, whatever the device or the translations say', async (chosen) => {
    localStorage.setItem('locale', chosen);
    await startLanguage({fr: 1});
    expect(get(locale)).toBe(chosen);
  });

  it('is the chosen one when only the host still knows it', async () => {
    await setLanguage('en');
    expect(localStorage.getItem('locale')).toBe('en');
    expect(preferences.set).toHaveBeenCalledWith('locale', 'en');

    localStorage.clear();
    preferences.get.mockResolvedValue('en');
    await startLanguage({fr: 1});
    expect(get(locale)).toBe('en');
  });

  it('does not depend on the host answering', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    preferences.get.mockRejectedValue(new Error('no connection'));
    await startLanguage({fr: 1});
    expect(get(locale)).toBe('fr');
  });

  it('does not wait for a host that never answers', async () => {
    vi.useFakeTimers();
    vi.spyOn(console, 'error').mockImplementation(() => {});
    preferences.get.mockReturnValue(new Promise(() => {}));
    const started = startLanguage({fr: 1});
    await vi.runAllTimersAsync();
    await started;
    expect(get(locale)).toBe('fr');
  });

  it('is the display language of the host, if it says one, before those of the browser', async () => {
    config.uiLanguage = 'es-MX';
    await startLanguage({fr: 1, es: 1});
    expect(get(locale)).toBe('es');
    config.uiLanguage = 'de-DE';
    await startLanguage({fr: 1, es: 1});
    expect(get(locale)).toBe('fr');
  });

  it('stays the same when a release adds untranslated texts', async () => {
    await startLanguage({fr: 0.9});
    expect(preferences.set).toHaveBeenCalledWith('locale-started', 'fr');
    preferences.get.mockImplementation((key: string) => Promise.resolve(key === 'locale-started' ? 'fr' : undefined));
    await startLanguage({fr: 0.7});
    expect(get(locale)).toBe('fr');
    await startLanguage({fr: 0.4});
    expect(get(locale)).toBe('en');
    expect(preferences.set).toHaveBeenLastCalledWith('locale-started', 'en');
  });

  it('works when the browser blocks storage', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    vi.stubGlobal('localStorage', {
      getItem: () => { throw new Error('blocked'); },
      setItem: () => { throw new Error('blocked'); },
    });
    try {
      await setLanguage('es');
      expect(preferences.set).toHaveBeenCalledWith('locale', 'es');
      await startLanguage({fr: 1});
      expect(get(locale)).toBe('fr');
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('is still switched when the host cannot save the choice', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    preferences.set.mockRejectedValue(new Error('no connection'));
    await setLanguage('es');
    expect(get(locale)).toBe('es');
    expect(localStorage.getItem('locale')).toBe('es');
  });

  it('is the choice the host knows when this browser stored one the app does not have', async () => {
    localStorage.setItem('locale', 'xx');
    preferences.get.mockImplementation((key: string) => Promise.resolve(key === 'locale' ? 'es' : undefined));
    await startLanguage({fr: 1});
    expect(get(locale)).toBe('es');
  });

  it('ignores a stored language that the app does not have', async () => {
    localStorage.setItem('locale', 'xx');
    await startLanguage({fr: 1});
    expect(get(locale)).toBe('fr');
  });
});
