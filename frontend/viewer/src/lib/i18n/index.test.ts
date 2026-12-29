import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {get} from 'svelte/store';
import {locale} from 'svelte-i18n-lingui';
import {DotnetService} from '$lib/dotnet-types';
import {setLanguage, startLanguage} from '.';

const preferences = {get: vi.fn(), set: vi.fn(), remove: vi.fn()};
vi.mock('$lib/services/service-provider', () => ({
  tryUseService: (key: DotnetService) => key === DotnetService.PreferencesService ? preferences : undefined,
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
    locale.set('en', {});
  });

  it('is the language of the device if nobody chose one', async () => {
    await startLanguage(['fr']);
    expect(get(locale)).toBe('fr');
  });

  it('is not remembered as a choice', async () => {
    await startLanguage(['fr']);
    expect(localStorage.getItem('locale')).toBeNull();
    expect(preferences.set).not.toHaveBeenCalled();
    await startLanguage([]);
    expect(get(locale)).toBe('en');
  });

  it.each(['en', 'es'])('is the chosen %s, whatever the device or the translations say', async (chosen) => {
    localStorage.setItem('locale', chosen);
    await startLanguage(['fr']);
    expect(get(locale)).toBe(chosen);
  });

  it('is the chosen one when only the host still knows it', async () => {
    await setLanguage('en');
    expect(localStorage.getItem('locale')).toBe('en');
    expect(preferences.set).toHaveBeenCalledWith('locale', 'en');

    localStorage.clear();
    preferences.get.mockResolvedValue('en');
    await startLanguage(['fr']);
    expect(get(locale)).toBe('en');
  });

  it('does not depend on the host answering', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    preferences.get.mockRejectedValue(new Error('no connection'));
    await startLanguage(['fr']);
    expect(get(locale)).toBe('fr');
  });

  it('ignores a stored language that the app does not have', async () => {
    localStorage.setItem('locale', 'xx');
    await startLanguage(['fr']);
    expect(get(locale)).toBe('fr');
  });
});
