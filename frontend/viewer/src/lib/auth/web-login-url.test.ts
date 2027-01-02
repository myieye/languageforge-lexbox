import {afterEach, describe, expect, it} from 'vitest';
import {webLoginUrl} from './web-login-url';

const server = {id: 'lexbox.org', authority: 'https://lexbox.org', displayName: 'Lexbox'};

describe('webLoginUrl', () => {
  afterEach(() => history.replaceState(null, '', '/'));

  it.each(['/', '/project/abc/browse?entryId=1&search=a%26b%20%C3%A9', '/project/abc/tasks?syncDialogOpen=true'])(
    'asks to come back to %s',
    (page) => {
      history.replaceState(null, '', page);
      const url = new URL(webLoginUrl(server), location.origin);
      expect(url.pathname).toBe('/api/auth/login/lexbox.org');
      expect(url.searchParams.get('returnUrl')).toBe(page);
    },
  );
});
