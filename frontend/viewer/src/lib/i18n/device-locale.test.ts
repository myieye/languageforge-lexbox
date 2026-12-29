import {describe, expect, it} from 'vitest';

import {pickDeviceLocale} from './device-locale';

const all = ['es', 'fr', 'id', 'ko', 'ms', 'sw', 'vi'];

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
    expect(pickDeviceLocale(['fr-FR', 'en-US'], ['es'])).toBe('en');
    expect(pickDeviceLocale(['fr-FR', 'es-ES', 'en-US'], ['es'])).toBe('es');
    expect(pickDeviceLocale(['fr-FR'], [])).toBe('en');
  });

  it('can start in a right-to-left or regional language once there is one', () => {
    expect(pickDeviceLocale(['iw-IL'], ['he'])).toBe('he');
    expect(pickDeviceLocale(['zh-TW'], ['zh-CN', 'zh-Hant'])).toBe('zh-Hant');
  });
});
