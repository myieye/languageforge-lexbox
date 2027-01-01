import type {Page} from '@playwright/test';

interface FakeServer {id: string; displayName: string; authority: string}

export interface FakeProject {
  name: string;
  code: string;
  id: string;
  crdt: boolean;
  fwdata: boolean;
  lexbox: boolean;
  role: string;
  server?: FakeServer;
}

export interface FakeHome {
  local: FakeProject[];
  servers: {server: FakeServer; displayName: string; loggedIn: boolean; loggedInAs?: string}[];
  /** Projects per server id */
  remote: Record<string, FakeProject[]>;
  canDownloadByCode: boolean;
  /** Ids of servers that can't be reached */
  unreachable: string[];
  /** Calls that don't answer for as long as they are listed: 'downloadProject', or 'serverProjects:other' for one server */
  hold: string[];
  /** Calls that throw */
  fail: string[];
  calls: string[];
}

declare global {
  interface Window {
    fakeHome: FakeHome;
  }
}

export const lexbox: FakeServer = {id: 'lexbox', displayName: 'Lexbox', authority: 'https://lexbox.example'};
export const otherServer: FakeServer = {id: 'other', displayName: 'Other', authority: 'https://other.example'};

export function fakeProject(name: string, options: Partial<FakeProject> = {}): FakeProject {
  const code = name.toLowerCase().replaceAll(' ', '-');
  return {name, code, id: `${code}-id`, crdt: true, fwdata: false, lexbox: true, role: 'Editor', server: lexbox, ...options};
}

export const loggedIn = {server: lexbox, displayName: 'Lexbox', loggedIn: true, loggedInAs: 'pat@example.com'};
export const loggedOut = {server: lexbox, displayName: 'Lexbox', loggedIn: false};

/** Opens the home page on top of fake project and login services, whose answers can be held back or made to fail. */
export async function openHome(page: Page, options: Partial<FakeHome> = {}): Promise<void> {
  const initial: FakeHome = {
    local: [], servers: [loggedIn], remote: {}, canDownloadByCode: false, unreachable: [], hold: [], fail: [], calls: [],
    ...options,
  };
  await page.addInitScript((state) => {
    const fake = window.fakeHome = state;
    // the real services answer with new objects too
    const copy = <T>(value: T): T => value === undefined ? value : JSON.parse(JSON.stringify(value)) as T;

    async function answer<T>(call: string, value: () => T): Promise<T> {
      fake.calls.push(call);
      const applies = (list: string[]) => list.includes(call) || list.includes(call.split(':')[0]);
      do await new Promise(resolve => setTimeout(resolve, 10));
      while (applies(fake.hold));
      if (applies(fake.fail)) throw new Error(`${call} failed`);
      return copy(value());
    }
    function serverProjects(id: string) {
      const status = fake.servers.find(s => s.server.id === id)!;
      const unreachable = fake.unreachable.includes(id);
      return {
        server: status.server,
        projects: status.loggedIn && !unreachable ? fake.remote[id] ?? [] : [],
        canDownloadByCode: status.loggedIn && !unreachable && fake.canDownloadByCode,
        unreachable: status.loggedIn && unreachable,
      };
    }
    const services: Record<string, object> = {
      /* eslint-disable @typescript-eslint/naming-convention */
      CombinedProjectsService: {
        supportsFwData: () => answer('supportsFwData', () => true),
        localProjects: () => answer('localProjects', () => fake.local),
        remoteProjects: () => answer('remoteProjects', () => fake.servers.map(s => serverProjects(s.server.id))),
        serverProjects: (id: string, forceRefresh: boolean) => {
          if (forceRefresh) fake.calls.push(`forceRefresh:${id}`);
          return answer(`serverProjects:${id}`, () => serverProjects(id));
        },
        downloadProject: (project: FakeProject) => answer(`downloadProject:${project.code}`, () => { fake.local.push(project); }),
        createDemoProject: (name: string) => answer('createDemoProject', () => {
          fake.local.push({name, code: name, id: name, crdt: true, fwdata: false, lexbox: false, role: 'Manager'});
        }),
        deleteProject: (code: string) => answer(`deleteProject:${code}`, () => { fake.local = fake.local.filter(p => p.code !== code); }),
        knownLexboxAccount: () => answer('knownLexboxAccount', () => null),
      },
      AuthService: {
        servers: () => answer('servers', () => fake.servers),
        useSystemWebView: () => answer('useSystemWebView', () => true),
        signInWebView: () => answer('signInWebView', () => {
          for (const status of fake.servers) Object.assign(status, {loggedIn: true, loggedInAs: 'pat@example.com'});
          return 'Success';
        }),
        logout: () => answer('logout', () => { for (const status of fake.servers) Object.assign(status, {loggedIn: false, loggedInAs: undefined}); }),
      },
      ImportFwdataService: {
        import: (code: string) => answer(`import:${code}`, () => { fake.local.find(p => p.code === code)!.crdt = true; }),
      },
      FwLiteConfig: {appVersion: 'test', feedbackUrl: 'https://feedback.example', os: 'Web'},
      UpdateService: {},
      /* eslint-enable @typescript-eslint/naming-convention */
    };
    // the app's own setup keeps a DotNetServiceProvider that is already there
    Object.assign(window, {lexbox: {DotNetServiceProvider: {getService: (key: string) => services[key]}}}); // eslint-disable-line @typescript-eslint/naming-convention
  }, initial);
  // index.html sends '/' to the demo project, and the app sends unknown paths to its home page
  await page.goto('/home');
}
