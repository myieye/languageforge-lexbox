import {request, type APIRequestContext, type Page} from '@playwright/test';
import {serverUrl, type Server} from '../config';

// `/api/crdt/{code}` is a FwLite endpoint, so target FwLite explicitly rather than the
// page's current origin (which may still be the Lexbox host mid-OAuth).
export async function deleteProject(page: Page, fwLiteBaseUrl: string, projectCode: string): Promise<void> {
  const origin = new URL(fwLiteBaseUrl).origin;
  // Best-effort cleanup; the project may not exist if the test failed early.
  await page.request.delete(`${origin}/api/crdt/${projectCode}`).catch(() => undefined);
}

// IDs match `backend/LexData/SeedingData.cs`
const SEEDED_PROJECT_IDS: Record<string, string> = {
  'sena-3': '0ebc5976-058d-4447-aaa7-297f8569f968',
  'elawa-dev-flex': '9e972940-8a8e-4b29-a609-bdc2f93b3507',
  'empty-dev-flex': '762b50e8-2e09-4ed4-a48d-775e1ada78e8',
};

const SEEDED_USER_IDS = {
  editor: '6dc9965b-4021-4606-92df-133fcce75fcb',
};

type SeededUser = keyof typeof SEEDED_USER_IDS;
type ProjectRole = 'MANAGER' | 'EDITOR' | 'OBSERVER';

function member(username: SeededUser, projectCode: string) {
  return {projectId: seededProjectId(projectCode), userId: SEEDED_USER_IDS[username]};
}

function seededProjectId(projectCode: string): string {
  const projectId = SEEDED_PROJECT_IDS[projectCode];
  if (!projectId) {
    throw new Error(`Unknown project code "${projectCode}". Add to SEEDED_PROJECT_IDS or use a project with existing CRDT commits.`);
  }
  return projectId;
}

/**
 * Ensures the specified FieldWorks project has been made available in FieldWorks Lite.
 * Triggers the initial sync if necessary, which can take some time.
 * 
 * Uses browser cookie auth — the test user must have at least Editor role
 * (satisfies `RequireScope(SendAndReceive)`).
 */
export async function ensureProjectCrdtReady(
  page: Page,
  server: Server,
  projectCode: string,
): Promise<void> {
  const projectId = seededProjectId(projectCode);
  const base = serverUrl(server);

  const trigger = await page.request.post(`${base}/api/fw-lite/sync/trigger/${projectId}`);
  if (!trigger.ok()) throw new Error(`Trigger sync for "${projectCode}" failed: ${trigger.status()} ${await trigger.text()}`);

  const finish = await page.request.get(`${base}/api/fw-lite/sync/await-sync-finished/${projectId}`, {timeout: 120_000});
  if (!finish.ok()) throw new Error(`Await sync finished for "${projectCode}" failed: ${finish.status()} ${await finish.text()}`);
}

/** Has Lexbox sync the project with FieldWorks, including the Send/Receive, and fails unless that works */
export async function syncWithFieldWorks(page: Page, server: Server, projectCode: string): Promise<{fwdataChanges: number, crdtChanges: number}> {
  const projectId = seededProjectId(projectCode);
  const base = `${serverUrl(server)}/api/fw-lite/sync`;
  const trigger = await page.request.post(`${base}/trigger/${projectId}`);
  if (!trigger.ok()) throw new Error(`Trigger sync for "${projectCode}" failed: ${trigger.status()} ${await trigger.text()}`);
  const finish = await page.request.get(`${base}/await-sync-finished/${projectId}`, {timeout: 120_000});
  const result = await finish.json() as {status: string, error?: string, syncResult?: {fwdataChanges: number, crdtChanges: number}};
  if (!result.syncResult) throw new Error(`Sync of "${projectCode}" failed: ${JSON.stringify(result)}`);
  return result.syncResult;
}

/**
 * Changes what a user may do in the project, or whether they can log in, like a manager or an admin does in Lexbox.
 * Logs in on its own, so it doesn't affect any page.
 */
export class LexboxAdmin {
  private constructor(private readonly request: APIRequestContext, private readonly server: Server) {}

  static async login(server: Server, password: string): Promise<LexboxAdmin> {
    const context = await request.newContext({baseURL: serverUrl(server), ignoreHTTPSErrors: true});
    const response = await context.post('/api/login', {data: {emailOrUsername: 'admin', password, preHashedPassword: false}});
    if (!response.ok()) throw new Error(`Admin login failed: ${response.status()} ${await response.text()}`);
    return new LexboxAdmin(context, server);
  }

  async addMember(username: SeededUser, projectCode: string, role: ProjectRole): Promise<void> {
    await this.mutate('addProjectMember', 'project { id } errors { __typename }', {...member(username, projectCode), role, canInvite: false});
  }

  async removeMember(username: SeededUser, projectCode: string): Promise<void> {
    await this.mutate('removeProjectMember', 'project { id }', member(username, projectCode));
  }

  async changeRole(username: SeededUser, projectCode: string, role: ProjectRole): Promise<void> {
    await this.mutate('changeProjectMemberRole', 'projectUsers { role } errors { __typename }', {...member(username, projectCode), role});
  }

  async setLocked(username: SeededUser, locked: boolean): Promise<void> {
    await this.mutate('setUserLocked', 'user { id } errors { __typename }', {userId: SEEDED_USER_IDS[username], locked});
  }

  async dispose(): Promise<void> {
    await this.request.dispose();
  }

  private async mutate(name: string, result: string, input: object): Promise<void> {
    const inputType = `${name[0].toUpperCase()}${name.slice(1)}Input`;
    const query = `mutation($input: ${inputType}!) { ${name}(input: $input) { ${result} } }`;
    const response = await this.request.post(`${serverUrl(this.server)}/api/graphql`, {data: {query, variables: {input}}});
    const body = await response.json() as {errors?: unknown, data?: Record<string, {errors?: unknown[] | null}>};
    if (body.errors || body.data?.[name].errors) throw new Error(`${name} failed: ${JSON.stringify(body)}`);
  }
}

/** The number of FieldWorks Lite commits on the server that aren't in the FieldWorks project yet. */
export async function getPendingCrdtChanges(page: Page, server: Server, projectCode: string): Promise<number> {
  const response = await page.request.get(`${serverUrl(server)}/api/fw-lite/sync/status/${seededProjectId(projectCode)}`);
  if (!response.ok()) throw new Error(`Sync status for "${projectCode}" failed: ${response.status()} ${await response.text()}`);
  const status = await response.json() as {pendingCrdtChanges: number};
  return status.pendingCrdtChanges;
}
