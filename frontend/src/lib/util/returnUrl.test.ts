import {describe, expect, test} from 'vitest';
import {getContinueUrl, getReturnUrl, isApiUrl, parseReturnUrl, returnUrlQuery} from './returnUrl';

const origin = 'https://lexbox.test';

describe('parseReturnUrl', () => {
  test.each([
    ['/project/my-project', '/project/my-project'],
    ['/project/my-project?tab=a&b=%2F%2Fc', '/project/my-project?tab=a&b=%2F%2Fc'],
    ['/project/my-project#history', '/project/my-project'],
    [`${origin}/project/my-project`, '/project/my-project'],
    ['/login-help', '/login-help'],
    ['/project/caf%C3%A9', '/project/caf%C3%A9'],
    ['/api/oauth/open-id-auth?client_id=x&redirect_uri=http%3A%2F%2Flocalhost', '/api/oauth/open-id-auth?client_id=x&redirect_uri=http%3A%2F%2Flocalhost'],
  ])('accepts %s', (value, expected) => {
    expect(parseReturnUrl(value, origin)).toBe(expected);
  });

  test.each([
    null,
    '',
    'https://evil.test/project/my-project',
    'http://lexbox.test/project/my-project',
    'https://lexbox.test@evil.test/',
    'https://lexbox.test.evil.test/',
    'https://',
    '//evil.test',
    '///evil.test',
    '\\\\evil.test',
    '/\\evil.test',
    '/\t/evil.test',
    ' //evil.test',
    'javascript:alert(1)',
    'data:text/html,x',
    `blob:${origin}/x`,
    '/project/%zz',
  ])('rejects %j', (value) => {
    expect(parseReturnUrl(value, origin)).toBe('');
  });

  test.each([
    '/.//evil.test',
    '/project/..//evil.test',
    '/%2e//evil.test',
    '/.\\/evil.test',
    `${origin}//evil.test`,
  ])('rejects %j, which is same-origin but has a pathname starting with //', (value) => {
    expect(new URL(value, origin).origin).toBe(origin);
    expect(parseReturnUrl(value, origin)).toBe('');
  });

  test.each([
    '/login',
    '/login/',
    '/login?ReturnUrl=%2Flogin',
    '/project/../login',
    '/logout',
    '/%6cogout',
    '/register',
    '/register?ReturnUrl=%2Fregister',
  ])('rejects %s, which leads back to logging in', (value) => {
    expect(parseReturnUrl(value, origin)).toBe('');
  });
});

test('isApiUrl only matches backend api paths', () => {
  expect(isApiUrl('/api/oauth/open-id-auth?client_id=x')).toBe(true);
  expect(isApiUrl('/API/oauth/open-id-auth')).toBe(true);
  expect(isApiUrl('/%61pi/oauth/open-id-auth')).toBe(true);
  expect(isApiUrl('/api%2foauth/open-id-auth')).toBe(true);
  expect(isApiUrl(parseReturnUrl('/project/../api/oauth/open-id-auth', origin))).toBe(true);
  expect(isApiUrl('/project/api')).toBe(false);
  expect(isApiUrl('/project/x?next=/api/y')).toBe(false);
  expect(isApiUrl('')).toBe(false);
});

test.each([
  ['/register?ReturnUrl=%2Fproject%2Fx%3Fa%3D1%26b%3D2', '/project/x?a=1&b=2'],
  ['/register?email=a%40b.test&name=A&returnTo=%2Fproject%2Fx', '/project/x'],
  ['/register?ReturnUrl=%2F%2Fevil.test', ''],
  ['/register?returnTo=%2F%2Fevil.test', ''],
  ['/register', ''],
])('getReturnUrl reads %s', (page, expected) => {
  const returnUrl = getReturnUrl(new URL(page, origin));
  expect(returnUrl).toBe(expected);
  // the same address survives going back and forth between the login and register pages
  expect(getReturnUrl(new URL(`/login${returnUrlQuery(returnUrl)}`, origin))).toBe(expected);
});

test('getContinueUrl only offers pages that are worth returning to', () => {
  expect(getContinueUrl('/project/x?a=1')).toBe('/project/x?a=1');
  expect(getContinueUrl('/user-guide')).toBe('/user-guide');
  for (const url of ['', '/', '/?a=1', '/home', '/user?emailResult=verifiedEmail', '/api/oauth/open-id-auth?client_id=x', '/%61pi/x']) {
    expect(getContinueUrl(url)).toBeUndefined();
  }
});
