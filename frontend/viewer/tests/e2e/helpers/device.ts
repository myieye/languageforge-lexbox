import {mkdtemp, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {expect, test as base, type Browser, type BrowserContext, type Page, type TestInfo} from '@playwright/test';
import {fwLiteBinaryPath, lexboxServer, projectCode, serverUrl, testPassword, type Server} from '../config';
import {CuttableProxy} from './cuttable-proxy';
import {FwLiteLauncher} from './fw-lite-launcher';
import {ensureProjectCrdtReady} from './project-operations';
import {HomePage} from '../../pages/home.page';
import {ProjectPage} from '../../pages/project.page';
import type {IEntry} from '../../../src/lib/dotnet-types';

/**
 * Somebody's computer: FW Lite with its own data folder, its own browser and its own connection to Lexbox.
 * Not logged in and without projects at first.
 */
export class Device {
  readonly homePage: HomePage;
  readonly projectPage: ProjectPage;
  private launcher = new FwLiteLauncher();
  private launches = 0;

  private constructor(
    readonly name: string,
    readonly page: Page,
    /** Cut it to take the device offline */
    readonly network: CuttableProxy,
    /** Lexbox as this device knows it: through its network */
    readonly lexbox: Server,
    private readonly context: BrowserContext,
    private readonly dataDir: string,
    private readonly testInfo: TestInfo,
  ) {
    this.homePage = new HomePage(page);
    this.projectPage = new ProjectPage(page);
  }

  static async start(name: string, browser: Browser, testInfo: TestInfo): Promise<Device> {
    const network = new CuttableProxy(serverUrl(lexboxServer));
    await network.start();
    const context = await browser.newContext();
    const dataDir = await mkdtemp(join(tmpdir(), `fw-lite-${name}-`));
    const device = new Device(name, await context.newPage(), network, {...lexboxServer, port: network.port}, context, dataDir, testInfo);
    await device.launch();
    return device;
  }

  /** Starts FW Lite and opens its home page, also after a {@link quit} */
  async launch(): Promise<void> {
    await this.launcher.launch({
      binaryPath: fwLiteBinaryPath,
      serverUrl: serverUrl(this.lexbox),
      dataDir: this.dataDir,
      logFile: this.testInfo.outputPath(`${this.name}-${++this.launches}.log`),
    });
    await this.page.goto(this.launcher.getBaseUrl());
    await this.homePage.waitFor();
  }

  async quit(): Promise<void> {
    await this.page.goto('about:blank');
    await this.launcher.shutdown();
  }

  async login(username: string): Promise<void> {
    await this.homePage.ensureLoggedIn(this.lexbox, username, testPassword);
  }

  async openProject(): Promise<void> {
    await this.gotoProject();
    await this.projectPage.waitFor();
  }

  /** Somebody new is asked for a view above the list, which leaves room for only a few words */
  async openFirstProject(): Promise<void> {
    await this.gotoProject();
    const question = this.page.getByRole('region', {name: 'How should your dictionary look?'});
    await question.getByRole('button', {name: 'Close'}).click();
    await expect(question).toBeHidden();
    await this.projectPage.waitFor();
  }

  private async gotoProject(): Promise<void> {
    await this.page.goto(`${this.launcher.getBaseUrl()}/project/${projectCode}/browse`);
  }

  async openEntry(id: string): Promise<void> {
    await this.page.goto(`${this.launcher.getBaseUrl()}/project/${projectCode}/browse?entryId=${id}&entryOpen=true`);
    await expect(this.projectPage.entryView.lexemeFormField).toBeVisible();
  }

  /** What is saved on this device. Undefined if the word isn't there. */
  async getEntry(id: string): Promise<IEntry | undefined> {
    const response = await this.page.request.get(`${this.api}/entry/${id}`);
    if (response.status() === 404) return undefined;
    expect(response.ok()).toBe(true);
    return await response.json() as IEntry;
  }

  /** Adds a word without the screen, for tests about what happens to it later */
  async createEntry(entry: Partial<IEntry>): Promise<IEntry> {
    const response = await this.page.request.post(`${this.api}/entry`, {data: entry});
    expect(response.ok(), await response.text()).toBe(true);
    return await response.json() as IEntry;
  }

  async stop(): Promise<void> {
    await this.context.close();
    await this.launcher.shutdown();
    await this.network.stop();
    await rm(this.dataDir, {recursive: true, force: true});
  }

  private get api(): string {
    return `${this.launcher.getBaseUrl()}/api/mini-lcm/Harmony/${projectCode}`;
  }
}

/** Two people with a device each, both with the project open: `manager` and `editor`, named after their roles. */
export const test = base.extend<{manager: Device, editor: Device}>({
  manager: async ({browser}, use, testInfo) => {
    await useDevice('manager', browser, testInfo, use);
  },
  // Depends on the other one, because the first to come makes the project available
  editor: async ({browser, manager: _manager}, use, testInfo) => {
    await useDevice('editor', browser, testInfo, use);
  },
});

async function useDevice(username: string, browser: Browser, testInfo: TestInfo, use: (device: Device) => Promise<void>): Promise<void> {
  const device = await Device.start(username, browser, testInfo);
  try {
    await device.login(username);
    await ensureProjectCrdtReady(device.page, device.lexbox, projectCode);
    await device.homePage.downloadProject(device.lexbox, projectCode);
    await device.openFirstProject();
    await use(device);
  } finally {
    await device.stop();
  }
}

/** Waits until both devices have the same word, and returns it */
export async function expectSameEntry(id: string, one: Device, other: Device): Promise<IEntry> {
  let entry: IEntry | undefined;
  await expect.poll(async () => {
    entry = await one.getEntry(id);
    return JSON.stringify(entry) === JSON.stringify(await other.getEntry(id));
  }).toBe(true);
  if (!entry) throw new Error(`Neither device has entry ${id}`);
  return entry;
}

export {expect};
