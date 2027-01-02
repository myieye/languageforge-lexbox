import {describe, expect, it} from 'vitest';

import {pickDeviceLocale} from './device-locale';

const all = {es: 1, fr: 1, id: 1, ko: 1, ms: 1, sw: 1, vi: 1};

describe('pickDeviceLocale', () => {
  it.each([
    [['fr'], 'fr'],
    [['fr-CA', 'fr', 'en'], 'fr'],
    [['es-419'], 'es'],
    [['sw-KE', 'en-US'], 'sw'],
    [['ko-Kore-KR'], 'ko'],
    [['ms-MY'], 'ms'],
    [['in-ID'], 'id'], // the code Indonesian had before 1989, still used by Java
    [['pt-BR', 'es-ES', 'en-US'], 'es'],
  ])('starts %j in %s', (device, expected) => {
    expect(pickDeviceLocale(device, all)).toBe(expected);
  });

  it.each([
    [['en-US', 'fr']], // the device's own order counts
    [['en-GB']],
    [['pt-BR', 'en-US', 'es']],
    [['zh-Hant-TW']],
    [['iw']],
    [['ms-Arab-MY']], // our Malay is in Latin script
    [['C', '']],
    [[]],
  ])('starts %j in English', (device) => {
    expect(pickDeviceLocale(device, all)).toBe('en');
  });

  it('skips a language that is not translated well enough', () => {
    expect(pickDeviceLocale(['fr-FR', 'en-US'], {fr: 0.89})).toBe('en');
    expect(pickDeviceLocale(['fr-FR', 'en-US'], {fr: 0.9})).toBe('fr');
    expect(pickDeviceLocale(['fr-FR', 'es-ES', 'en-US'], {fr: 0.89, es: 0.9})).toBe('es');
    expect(pickDeviceLocale(['fr-FR'], {})).toBe('en');
  });

  it('stays in a language when a release adds untranslated texts, until too many are missing', () => {
    expect(pickDeviceLocale(['fr-FR'], {fr: 0.5}, 'fr')).toBe('fr');
    expect(pickDeviceLocale(['fr-FR'], {fr: 0.49}, 'fr')).toBe('en');
    expect(pickDeviceLocale(['fr-FR'], {fr: 0.5}, 'es')).toBe('en');
  });

  it('follows the device to another language', () => {
    expect(pickDeviceLocale(['es-ES', 'fr-FR'], {fr: 1, es: 1}, 'fr')).toBe('es');
    expect(pickDeviceLocale(['en-US', 'fr-FR'], {fr: 1}, 'fr')).toBe('en');
  });

  it('can start in a right-to-left or regional language once there is one', () => {
    expect(pickDeviceLocale(['iw-IL'], {he: 1})).toBe('he');
    expect(pickDeviceLocale(['zh-TW'], {'zh-CN': 1, 'zh-Hant': 1})).toBe('zh-Hant');
  });
});
