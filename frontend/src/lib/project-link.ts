import type {ProjectRole} from '$lib/gql/types';

export type ProjectLinkAnswer =
  | 'LINK_NOT_FOUND'
  | 'LOGIN_REQUIRED'
  | 'CAN_JOIN'
  | 'JOINED'
  | 'ALREADY_MEMBER'
  | 'WAITING'
  | 'DECLINED'
  | 'EMAIL_NOT_VERIFIED'
  | 'TURNED_OFF'
  | 'EXPIRED'
  | 'MAKER_IS_NO_MANAGER'
  | 'REMOVED_BY_MANAGER'
  | 'FULL'
  | 'TOO_MANY_TRIES';

export type ProjectLinkView = {
  answer: ProjectLinkAnswer;
  linkId?: string | null;
  projectId?: string | null;
  projectName?: string | null;
  projectCode?: string | null;
  invitedBy?: string | null;
  role?: ProjectRole | null;
  requiresApproval?: boolean;
};

export type ManagedProjectLink = {
  id: string;
  key: string;
  role: ProjectRole;
  expiresAt: string;
  maxPeople: number;
  joined: number;
  waiting: number;
  requiresApproval: boolean;
  turnedOff: boolean;
  makerIsNoManager: boolean;
};

/** Someone who waits for a manager's approval. */
export type WaitingPerson = {
  userId: string;
  name: string;
  /** Their verified email address or their username. */
  login?: string | null;
};

export type CreateProjectLinkInput = {
  role: ProjectRole.EditorLite | ProjectRole.Observer;
  days: number;
  maxPeople: number;
  requiresApproval: boolean;
};

const API = '/api/project-link';

// The key of a link belongs in a request body, never in an address
async function request(method: 'GET' | 'POST' | 'PUT', path: string, body?: unknown): Promise<Response> {
  return await fetch(`${API}/${path}`, {
    method,
    headers: {'content-type': 'application/json'},
    body: body === undefined ? undefined : JSON.stringify(body),
    lexboxResponseHandlingConfig: {disableRedirectOnAuthError: true},
  });
}

/** Shows what a link offers, and lets the server remember that this person opened it. Doesn't join. */
export async function openLink(key: string): Promise<ProjectLinkView> {
  const response = await request('POST', 'open', {key});
  return response.ok ? await response.json() as ProjectLinkView : {answer: 'LINK_NOT_FOUND'};
}

/** The link that this person opened last, perhaps in another browser, and can still join with. */
export async function lastOpenedLink(): Promise<ProjectLinkView> {
  const response = await request('GET', 'opened');
  const links = response.ok ? await response.json() as ProjectLinkView[] : [];
  return links[0] ?? {answer: 'LINK_NOT_FOUND'};
}

export async function joinProject(key: string | undefined, linkId: string): Promise<ProjectLinkAnswer> {
  const response = key ? await request('POST', 'join', {key}) : await request('POST', `opened/${linkId}/join`);
  if (response.status === 401) return 'LOGIN_REQUIRED';
  return response.ok ? (await response.json() as {answer: ProjectLinkAnswer}).answer : 'LINK_NOT_FOUND';
}

/** Undefined when this server has no project links. */
export async function getProjectLink(projectId: string): Promise<ManagedProjectLink | null | undefined> {
  const response = await request('GET', `project/${projectId}`);
  return response.ok ? await response.json() as ManagedProjectLink | null : undefined;
}

/** Undefined when too many links were made in the last 24 hours. */
export async function createProjectLink(projectId: string, input: CreateProjectLinkInput): Promise<ManagedProjectLink | undefined> {
  const response = await request('POST', `project/${projectId}`, input);
  return response.status === 429 ? undefined : await managedLink(response);
}

export async function turnProjectLink(projectId: string, linkId: string, on: boolean): Promise<ManagedProjectLink> {
  return await managedLink(await request('PUT', `project/${projectId}/on`, {linkId, on}));
}

export async function getWaitingPeople(projectId: string): Promise<WaitingPerson[]> {
  const response = await request('GET', `project/${projectId}/waiting`);
  if (!response.ok) throw new Error(`Failed to load who is waiting: ${response.status}`);
  return await response.json() as WaitingPerson[];
}

/** Lets someone in who waits. Answers why not, if they can't join any more. */
export async function approvePerson(projectId: string, linkId: string, userId: string): Promise<ProjectLinkAnswer> {
  const response = await request('POST', `project/${projectId}/${linkId}/waiting/${userId}/approve`);
  if (!response.ok) throw new Error(`Failed to approve: ${response.status}`);
  return (await response.json() as {answer: ProjectLinkAnswer}).answer;
}

export async function declinePerson(projectId: string, linkId: string, userId: string): Promise<void> {
  const response = await request('POST', `project/${projectId}/${linkId}/waiting/${userId}/decline`);
  if (!response.ok) throw new Error(`Failed to decline: ${response.status}`);
}

async function managedLink(response: Response): Promise<ManagedProjectLink> {
  if (!response.ok) throw new Error(`Failed to change the project link: ${response.status}`);
  return await response.json() as ManagedProjectLink;
}

const STORAGE_KEY = 'project-link-key';

/** Keeps the key in this tab while someone logs in or registers. */
export const pendingKey = {
  get: () => sessionStorage.getItem(STORAGE_KEY) ?? undefined,
  set: (key: string) => sessionStorage.setItem(STORAGE_KEY, key),
  clear: () => sessionStorage.removeItem(STORAGE_KEY),
};
