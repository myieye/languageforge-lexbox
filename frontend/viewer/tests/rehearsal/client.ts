import {cpSync, mkdirSync} from 'node:fs';
import {join} from 'node:path';
import {DatabaseSync} from 'node:sqlite';
import {expect, type Browser, type BrowserContext, type Page} from '@playwright/test';
import {lexboxServer, serverUrl, testPassword, type Server} from '../e2e/config';
import {CuttableProxy} from '../e2e/helpers/cuttable-proxy';
import {FwLiteLauncher} from '../e2e/helpers/fw-lite-launcher';
import {HomePage} from '../pages/home.page';
import {ProjectPage} from '../pages/project.page';
import {binary, note, outputDir, sql, waitFor, type Version} from './cluster';
import {readContent, type Content} from './compare';
import type {IEntry} from '../../src/lib/dotnet-types';

export interface Project {
  code: string;
  id: string;
}

/** FW Lite on somebody's computer: one of the two versions, with its own data folder, browser and network */
export class Client {
  private launcher = new FwLiteLauncher();
  private launches = 0;
  readonly dataDir: string;

  private constructor(
    readonly name: string,
    public version: Version,
    readonly page: Page,
    readonly network: CuttableProxy,
    private readonly lexbox: Server,
    private readonly context: BrowserContext,
    folder: string,
  ) {
    this.dataDir = join(folder, name);
    mkdirSync(join(this.dataDir, 'fw'), {recursive: true});
  }

  static async start(name: string, version: Version, browser: Browser, folder: string, login = true): Promise<Client> {
    const network = new CuttableProxy(serverUrl(lexboxServer));
    await network.start();
    const context = await browser.newContext({ignoreHTTPSErrors: true});
    const client = new Client(name, version, await context.newPage(), network, {...lexboxServer, port: network.port}, context, folder);
    await client.launch();
    if (login) await client.login();
    return client;
  }

  async launch(): Promise<void> {
    await this.launcher.launch({
      binaryPath: binary(this.version),
      serverUrl: serverUrl(this.lexbox),
      dataDir: this.dataDir,
      logFile: join(outputDir, `client-${this.name}-${++this.launches}-${this.version}.log`),
      extraArgs: ['--FwDataBridge:ProjectsFolder', join(this.dataDir, 'fw'), '--Analytics:Enabled', 'false'],
      timeout: 60_000,
    });
    await this.page.goto(this.launcher.getBaseUrl());
    await new HomePage(this.page).waitFor();
  }

  /** Installs the other version over this one: same folder, other program */
  async switchTo(version: Version): Promise<void> {
    await this.quit();
    this.version = version;
    await this.launch();
  }

  async quit(): Promise<void> {
    await this.page.goto('about:blank');
    await this.launcher.shutdown();
  }

  async login(): Promise<void> {
    await this.page.goto(this.launcher.getBaseUrl());
    await new HomePage(this.page).ensureLoggedIn(this.lexbox, 'admin', testPassword);
  }

  /** The kind cluster's Lexbox makes new keys for its logins with every start, unlike the real one. True if that logged this one out. */
  async loginAgain(): Promise<boolean> {
    await this.page.goto(this.launcher.getBaseUrl());
    const home = new HomePage(this.page);
    await home.waitFor();
    await this.page.waitForTimeout(2000);
    const loggedOut = !await home.userIndicator(this.lexbox).isVisible();
    // Logged in can also mean a token that the new Lexbox refuses, so always start with a new one
    await home.ensureLoggedOut(this.lexbox);
    await this.context.clearCookies();
    await this.login();
    return loggedOut;
  }

  async download(project: Project): Promise<void> {
    const response = await this.page.request.post(`${this.launcher.getBaseUrl()}/api/download/crdt/${this.lexbox.hostname}:${this.lexbox.port}/${project.code}`, {timeout: 180_000});
    expect(response.status(), await response.text()).toBe(200);
  }

  async delete(project: Project): Promise<void> {
    await this.page.goto('about:blank');
    const response = await this.page.request.delete(`${this.launcher.getBaseUrl()}/api/crdt/${project.code}`);
    expect(response.ok(), await response.text()).toBe(true);
  }

  /** Opens it on the screen, which also syncs */
  async open(project: Project): Promise<void> {
    await this.page.goto(`${this.launcher.getBaseUrl()}/project/${project.code}/browse`);
    await new ProjectPage(this.page).waitFor();
  }

  /** Opens the project until this client and Lexbox have the same number of commits */
  async sync(project: Project): Promise<void> {
    let state = '';
    for (let attempt = 1; attempt <= 6; attempt++) {
      await this.open(project);
      try {
        await waitFor(async () => {
          const [local, remote] = [this.commits(project), Number(await sql(`SELECT count(*) FROM "CrdtCommits" WHERE "ProjectId" = '${project.id}'`))];
          state = `${local} commits here, ${remote} on Lexbox`;
          return local === remote;
        }, 15_000, 'the sync');
        return;
      } catch (e) {
        await note(`  - ${this.name} (${this.version}) hasn't synced ${project.code} after attempt ${attempt}: ${state}`);
        if (attempt === 6) throw e;
      }
    }
  }

  commits(project: Project): number {
    const database = new DatabaseSync(join(this.dataDir, `${project.code}.sqlite`), {readOnly: true, timeout: 5000});
    try {
      return Number(database.prepare('SELECT count(*) AS n FROM Commits').get()!.n);
    } finally {
      database.close();
    }
  }

  private api(code: string, type = 'Harmony'): string {
    return `${this.launcher.getBaseUrl()}/api/mini-lcm/${type}/${code}`;
  }

  async content(project: Project): Promise<Content> {
    return await readContent(this.api(project.code), this.version === 'new');
  }

  /** Reads a copy of FwHeadless's project folder with this version: FieldWorks' file and the server's database */
  async readServerCopy(project: Project, folder: string, n: number): Promise<{fieldWorks: Content, server: Content}> {
    const name = `${project.code}-copy-${n}`;
    cpSync(join(folder, 'fw'), join(this.dataDir, 'fw', name), {recursive: true, filter: path => !path.includes('/.hg')});
    cpSync(join(this.dataDir, 'fw', name, 'fw.fwdata'), join(this.dataDir, 'fw', name, `${name}.fwdata`));
    cpSync(join(folder, 'crdt.sqlite'), join(this.dataDir, `${name}.sqlite`));
    return {
      fieldWorks: await readContent(this.api(name, 'FwData'), this.version === 'new'),
      server: await readContent(this.api(name), this.version === 'new'),
    };
  }

  async getEntry(project: Project, id: string): Promise<IEntry | undefined> {
    const response = await this.page.request.get(`${this.api(project.code)}/entry/${id}`);
    if (response.status() === 404) return undefined;
    expect(response.ok(), await response.text()).toBe(true);
    return await response.json() as IEntry;
  }

  async createEntry(project: Project, entry: object): Promise<IEntry> {
    const response = await this.page.request.post(`${this.api(project.code)}/entry`, {data: entry});
    expect(response.ok(), await response.text()).toBe(true);
    return await response.json() as IEntry;
  }

  async changeEntry(project: Project, id: string, change: (entry: IEntry) => void): Promise<void> {
    const before = await this.getEntry(project, id);
    if (!before) throw new Error(`${this.name} has no entry ${id}`);
    const after = structuredClone(before);
    change(after);
    const response = await this.page.request.put(`${this.api(project.code)}/entry/${id}`, {data: {before, after}});
    expect(response.ok(), await response.text()).toBe(true);
  }

  async deleteEntry(project: Project, id: string): Promise<void> {
    const response = await this.page.request.delete(`${this.api(project.code)}/entry/${id}`);
    expect(response.ok(), await response.text()).toBe(true);
  }

  async openActivity(project: Project): Promise<void> {
    await this.page.goto(`${this.launcher.getBaseUrl()}/project/${project.code}/activity`);
    await this.page.waitForTimeout(4000);
  }

  /** What the "Activity" view says about the newest changes */
  async activity(project: Project): Promise<string> {
    const response = await this.page.request.get(`${this.launcher.getBaseUrl()}/api/activity/${project.code}?take=200`);
    expect(response.ok(), (await response.text()).slice(0, 500)).toBe(true);
    return await response.text();
  }

  /** The kinds of changes that it has, and how many of each */
  changeTypes(project: Project): Map<string, number> {
    const database = new DatabaseSync(join(this.dataDir, `${project.code}.sqlite`), {readOnly: true, timeout: 5000});
    try {
      const rows = database.prepare(`SELECT json_extract(Change, '$."$type"') AS type, count(*) AS n FROM ChangeEntities GROUP BY 1`).all();
      return new Map(rows.map(r => [String(r.type), Number(r.n)]));
    } finally {
      database.close();
    }
  }

  /** Changes a gloss on the screen, which also sends it */
  async typeGloss(project: Project, id: string, gloss: string): Promise<void> {
    await this.page.goto(`${this.launcher.getBaseUrl()}/project/${project.code}/browse?entryId=${id}&entryOpen=true`);
    const projectPage = new ProjectPage(this.page);
    await projectPage.waitFor();
    await projectPage.entryView.waitForEntryLoaded();
    await projectPage.entryView.editGloss(gloss, 0, 'Eng');
  }

  async screenshot(name: string): Promise<void> {
    await this.page.screenshot({path: join(outputDir, `${name}-${this.name}.png`)}).catch(() => undefined);
  }

  async stop(): Promise<void> {
    await this.context.close();
    await this.launcher.shutdown();
    await this.network.stop();
  }
}
