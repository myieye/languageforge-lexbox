import {describe, expect, test} from 'vitest';
import {androidAppUrl, getDevice, openProjectUrl, playStoreUrl} from './fw-lite-app';

const id = '0f8fad5b-d9cb-469f-a165-70867728950e';

describe('links into the app', () => {
  test('the app button names the app and falls back to Google Play', () => {
    const url = androidAppUrl('lexbox.org', id);
    expect(url).toMatch(new RegExp(`^intent://lexbox\\.org/open/${id}#Intent;scheme=https;package=org\\.sil\\.FwLiteMaui;S\\.browser_fallback_url=[^;]+;end$`));
    const fallback = /browser_fallback_url=([^;]+)/.exec(url)![1];
    expect(decodeURIComponent(fallback)).toBe(playStoreUrl('lexbox.org', id));
  });

  test('Google Play carries the project through', () => {
    const referrer = new URL(playStoreUrl('lexbox.org', id)).searchParams.get('referrer');
    expect(referrer).toBe(`open=https%3A%2F%2Flexbox.org%2Fopen%2F${id}`);
    expect(new URLSearchParams(referrer!).get('open')).toBe(openProjectUrl('lexbox.org', id));
  });

  test('an id can not add anything to a link', () => {
    expect(androidAppUrl('lexbox.org', 'x;package=other;end')).not.toContain(';package=other');
  });
});

test.each([
  ['Mozilla/5.0 (Linux; Android 15; Pixel 8) AppleWebKit/537.36 Chrome/140.0 Mobile Safari/537.36', 5, 'android'],
  ['Mozilla/5.0 (Android 14; Mobile; rv:140.0) Gecko/140.0 Firefox/140.0', 5, 'android'],
  ['Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148', 5, 'ios'],
  ['Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 Version/18.0 Safari/605.1.15', 5, 'ios'],
  ['Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 Version/18.0 Safari/605.1.15', 0, 'computer'],
  ['Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/140.0 Safari/537.36', 10, 'computer'],
])('%s', (userAgent, maxTouchPoints, device) => {
  expect(getDevice({userAgent, maxTouchPoints})).toBe(device);
});
