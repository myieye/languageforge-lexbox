import {ProjectRole} from '$lib/gql/generated/graphql';
import {afterEach, beforeEach, describe, expect, test, vi} from 'vitest';
import {
  approvePerson,
  createProjectLink,
  declinePerson,
  getProjectLink,
  getWaitingPeople,
  joinProject,
  lastOpenedLink,
  openLink,
  turnProjectLink,
} from './project-link';

const key = 'the-key-of-a-link';
const fetchMock = vi.fn<(url: string, init: RequestInit) => Promise<Response>>();

function answerWith(body: unknown, status = 200): void {
  fetchMock.mockImplementation(() => Promise.resolve(Response.json(body, {status})));
}

beforeEach(() => vi.stubGlobal('fetch', fetchMock));
afterEach(() => {
  vi.unstubAllGlobals();
  fetchMock.mockReset();
});

describe('project links', () => {
  test('the key is only sent in a request body', async () => {
    answerWith({answer: 'CAN_JOIN'});

    await openLink(key);
    await joinProject(key, 'link-id');

    expect(fetchMock.mock.calls.map(([url, init]) => [url, init.method, init.body])).toEqual([
      ['/api/project-link/open', 'POST', JSON.stringify({key})],
      ['/api/project-link/join', 'POST', JSON.stringify({key})],
    ]);
  });

  test('joins without the key after opening the link in another browser', async () => {
    answerWith([{answer: 'CAN_JOIN', linkId: 'newest'}, {answer: 'CAN_JOIN', linkId: 'older'}]);
    expect((await lastOpenedLink()).linkId).toBe('newest');

    answerWith({answer: 'JOINED'});
    expect(await joinProject(undefined, 'newest')).toBe('JOINED');
    expect(fetchMock.mock.lastCall![0]).toBe('/api/project-link/opened/newest/join');
  });

  test('a server without project links looks like a dead link', async () => {
    answerWith({}, 404);
    expect(await openLink(key)).toEqual({answer: 'LINK_NOT_FOUND'});
    expect(await lastOpenedLink()).toEqual({answer: 'LINK_NOT_FOUND'});
    expect(await joinProject(key, 'link-id')).toBe('LINK_NOT_FOUND');
    expect(await getProjectLink('project')).toBeUndefined();
  });

  test('asks to log in when the login ended before joining', async () => {
    answerWith({}, 401);
    expect(await joinProject(key, 'link-id')).toBe('LOGIN_REQUIRED');
  });

  test('a manager approves and declines people who wait', async () => {
    answerWith([{userId: 'user', name: 'Name', login: 'a@b.test'}]);
    expect(await getWaitingPeople('project')).toHaveLength(1);

    answerWith({answer: 'FULL'});
    expect(await approvePerson('project', 'link-id', 'user')).toBe('FULL');
    await declinePerson('project', 'link-id', 'user');
    expect(fetchMock.mock.calls.map(([url, init]) => [init.method, url])).toEqual([
      ['GET', '/api/project-link/project/project/waiting'],
      ['POST', '/api/project-link/project/project/link-id/waiting/user/approve'],
      ['POST', '/api/project-link/project/project/link-id/waiting/user/decline'],
    ]);

    answerWith({}, 401);
    await expect(approvePerson('project', 'link-id', 'user')).rejects.toThrow();
    await expect(declinePerson('project', 'link-id', 'user')).rejects.toThrow();
    await expect(getWaitingPeople('project')).rejects.toThrow();
  });

  test('turning a link on or off names the link', async () => {
    answerWith({});
    await turnProjectLink('project', 'link-id', true);
    expect(fetchMock.mock.lastCall![1].body).toBe(JSON.stringify({linkId: 'link-id', on: true}));
  });

  test('says so when someone opens links too often', async () => {
    answerWith({answer: 'TOO_MANY_TRIES'});
    expect(await openLink(key)).toEqual({answer: 'TOO_MANY_TRIES'});
    expect(await joinProject(key, 'link-id')).toBe('TOO_MANY_TRIES');
    answerWith([{answer: 'TOO_MANY_TRIES'}]);
    expect(await lastOpenedLink()).toEqual({answer: 'TOO_MANY_TRIES'});
  });

  test('a manager who made too many links is no failure', async () => {
    const input = {role: ProjectRole.Observer, days: 7, maxPeople: 25, requiresApproval: false} as const;
    fetchMock.mockResolvedValueOnce(new Response(null, {status: 429}));
    expect(await createProjectLink('project', input)).toBeUndefined();
    // turning a link off has no limit, so there it is a failure like any other
    answerWith({}, 429);
    await expect(turnProjectLink('project', 'link-id', false)).rejects.toThrow();
  });

  test('a manager sees when a change fails', async () => {
    answerWith({}, 401);
    await expect(turnProjectLink('project', 'link-id', false)).rejects.toThrow();
    await expect(createProjectLink('project', {role: ProjectRole.Observer, days: 7, maxPeople: 25, requiresApproval: false})).rejects.toThrow();
  });
});
