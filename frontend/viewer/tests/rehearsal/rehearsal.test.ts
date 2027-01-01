import {mkdtempSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {expect, request, test, type APIRequestContext, type Browser} from '@playwright/test';
import {lexboxServer, serverUrl, testPassword} from '../e2e/config';
import {FieldWorksRepo} from '../e2e/helpers/fieldworks-repo';
import {Client, type Project} from './client';
import {editIn, editInFieldWorks, take, type Rehearsed} from './edits';
import {checksSql, copyProjectFolder, deploy, followLogs, headlessIsBack, inHeadless, killHeadlessAt, note, pageScript, projectsRoot, readHeadlessLog,
  root, saveText, kube, shell, sql, stopFollowing, waitFor, type Version} from './cluster';
import {differences, entriesOf, type Content} from './compare';
import {Ledger} from './ledger';

// One test, because every step needs the servers as the one before left them
interface SyncResult { status: string, error?: string, syncResult?: {fwdataChanges: number, crdtChanges: number} }

const folder = mkdtempSync(join(tmpdir(), 'rehearsal-'));
const failures: string[] = [];
const running: Client[] = [];
let admin: APIRequestContext;
let copies = 0;

/** Goes on after a failure, so that one run shows everything that is wrong */
async function check(name: string, action: () => Promise<string | void>): Promise<boolean> {
  const start = Date.now();
  const seconds = () => `${Math.round((Date.now() - start) / 1000)} s`;
  try {
    const result = await test.step(name, action);
    await note(`- ok: ${name} (${seconds()})${result ? `: ${result}` : ''}`);
    return true;
  } catch (e) {
    const message = e instanceof Error ? e.message : String(e);
    failures.push(name);
    await note(`- **FAILED**: ${name} (${seconds()}): ${message.slice(0, 1500)}`);
    for (const client of running) await client.screenshot(`failure-${failures.length}`);
    return false;
  }
}

async function start(name: string, version: Version, browser: Browser): Promise<Client> {
  const client = await Client.start(name, version, browser, folder);
  running.push(client);
  return client;
}

async function login(): Promise<void> {
  await admin?.dispose();
  admin = await request.newContext({baseURL: serverUrl(lexboxServer), ignoreHTTPSErrors: true});
  const response = await admin.post('/api/login', {data: {emailOrUsername: 'admin', password: testPassword, preHashedPassword: false}});
  expect(response.ok(), await response.text()).toBe(true);
}

async function trigger(project: Project): Promise<void> {
  const response = await admin.post(`/api/fw-lite/sync/trigger/${project.id}`, {timeout: 60_000});
  expect(response.ok(), `${response.status()} ${await response.text()}`).toBe(true);
}

async function awaitSync(project: Project, timeout = 300_000): Promise<{fwdataChanges: number, crdtChanges: number}> {
  const response = await admin.get(`/api/fw-lite/sync/await-sync-finished/${project.id}`, {timeout});
  const result = await response.json() as SyncResult;
  if (!result.syncResult) throw new Error(`Sync of ${project.code}: ${JSON.stringify(result).slice(0, 1000)}`);
  return result.syncResult;
}

async function syncWithFieldWorks(project: Project): Promise<{fwdataChanges: number, crdtChanges: number}> {
  await trigger(project);
  return await awaitSync(project);
}

function folderOf(project: Project): string {
  return `${project.code}-${project.id}`;
}

/** Everybody syncs until nothing is left to do */
async function settle(project: Rehearsed, clients: Client[]): Promise<string> {
  await Promise.all(clients.map(client => client.sync(project)));
  const first = await syncWithFieldWorks(project);
  await Promise.all(clients.map(client => client.sync(project)));
  const second = await syncWithFieldWorks(project);
  expect(second, 'the second sync should find nothing').toMatchObject({fwdataChanges: 0, crdtChanges: 0});
  return `${first.fwdataChanges} changes for FieldWorks, ${first.crdtChanges} for FW Lite`;
}

/** Compares every object of FieldWorks' file, the server's database, a fresh download and the clients, and looks for everything that was written */
async function compareEverywhere(project: Rehearsed, fresh: Client, clients: Client[]): Promise<string> {
  const n = ++copies;
  const {fieldWorks, server} = await fresh.readServerCopy(project, await copyProjectFolder(folderOf(project)), n);
  await fresh.delete(project).catch(() => undefined);
  await fresh.download(project);
  const sides: [string, Content][] = [['server', server], [`fresh ${fresh.version} client`, await fresh.content(project)]];
  for (const client of clients) sides.push([`${client.name} (${client.version})`, await client.content(project)]);

  const wrong: string[] = [];
  let known = 0;
  for (const [name, content] of sides) {
    for (const difference of differences(fieldWorks, content)) {
      if (project.knownDifferences.has(difference)) known++;
      else wrong.push(`FieldWorks | ${name}: ${difference}`);
    }
    wrong.push(...project.ledger.checkContent(content).map(w => `${name}: ${w}`));
  }
  wrong.push(...project.ledger.checkContent(fieldWorks).map(w => `FieldWorks' file: ${w}`));
  // What FieldWorks users get
  await project.fieldWorks.pull();
  const entries = await project.fieldWorks.getEntries();
  wrong.push(...project.ledger.check(id => entries.get(id)).map(w => `FieldWorks' repository: ${w}`));
  if (wrong.length) {
    saveText(`differences-${n}-${project.code}.txt`, wrong);
    throw new Error(`${wrong.length} differences in ${project.code}, for example: ${wrong.slice(0, 5).join(' // ')}`);
  }
  return `${fieldWorks.size} objects the same in ${sides.length + 1} places${known ? `, ${known} known differences` : ''}, ${project.ledger.size}`;
}

/** An edit typed in one client shows up in another that has the project open */
async function liveUpdate(project: Rehearsed, from: Client, to: Client, timeout = 30_000): Promise<string> {
  const id = take(project);
  await to.open(project);
  await to.page.waitForTimeout(3000);
  const gloss = project.ledger.text(`${project.code}-live-${from.name}`);
  const start = Date.now();
  await from.typeGloss(project, id, gloss);
  project.ledger.write(id, 'gloss en', gloss);
  await waitFor(async () => (await to.getEntry(project, id))?.senses[0].gloss['en'] === gloss, timeout, `the edit to reach ${to.name} by itself`);
  return `after ${((Date.now() - start) / 1000).toFixed(1)} s`;
}

test('A server with projects is updated, goes back, and is updated again', async ({browser}) => {
  const projects: Record<string, Rehearsed> = {};
  const {old1, old2, freshOld} = await test.step('Old servers and projects with a history', async () => {
    await note(`## 1. The old version`);
    followLogs('lexbox', 'old');
    followLogs('fw-headless', 'old');
    await login();
    for (const code of ['r-history', 'r-waiting', 'r-cut', 'r-lock']) {
      const response = await admin.post(`/api/Testing/copyToNewProject?newProjectCode=${code}&existingProjectCode=sena-3`, {timeout: 60_000});
      expect(response.ok(), await response.text()).toBe(true);
      const id = await response.json() as string;
      projects[code] = {code, id, ledger: new Ledger(), untouched: [], knownDifferences: new Set(), fieldWorks: undefined!};
    }
    await new Promise(r => setTimeout(r, 6000)); // until hgweb knows the new repositories
    const began = Date.now();
    for (const project of Object.values(projects)) await trigger(project);
    await login();
    for (const project of Object.values(projects)) await awaitSync(project);
    await note(`- ${Object.keys(projects).length} projects imported in ${Math.round((Date.now() - began) / 1000)} s`);

    const clients = {
      old1: await start('old1', 'old', browser),
      old2: await start('old2', 'old', browser),
      freshOld: await start('fresh-old', 'old', browser),
    };
    for (const project of Object.values(projects)) {
      for (const client of [clients.old1, clients.old2]) await client.download(project);
      const {fieldWorks, server} = await clients.freshOld.readServerCopy(project, await copyProjectFolder(folderOf(project)), ++copies);
      project.knownDifferences = new Set(differences(fieldWorks, server));
      await note(`- ${project.code}: ${fieldWorks.size} objects, ${project.knownDifferences.size} differ after the import: ${[...project.knownDifferences].slice(0, 2).join(' // ')}`);
      project.untouched = entriesOf(server)
        .filter(e => e.senses.length === 1 && e.senses[0].gloss['en'] && e.senses[0].gloss['pt'] && !e.components.length && !e.complexForms.length && !e.homographNumber)
        .map(e => e.id);
      project.fieldWorks = await FieldWorksRepo.cloneToTemp(lexboxServer, project.code, 'admin', testPassword);
    }
    return clients;
  });
  const all = Object.values(projects);
  const {'r-history': history, 'r-waiting': waiting, 'r-cut': cut, 'r-lock': lock} = projects;
  const working = [history, waiting, cut];

  /** A round of edits from everybody, all synced and compared */
  async function round(what: string, project: Rehearsed, fresh: Client, clients: Client[]): Promise<void> {
    await check(`${what}: ${project.code}, edits from ${clients.map(c => `${c.name} (${c.version})`).join(', ')} and FieldWorks are synced`, async () => {
      await Promise.all(clients.map(client => client.sync(project)));
      const shared = take(project);
      for (const client of clients) await editIn(client, project);
      const gloss = project.ledger.text(`${project.code}-${clients[0].name}-shared`);
      await clients[0].changeEntry(project, shared, e => { e.senses[0].gloss['en'] = gloss; });
      project.ledger.write(shared, 'gloss en', gloss);
      await editInFieldWorks(project, shared);
      return await settle(project, clients);
    });
    await check(`${what}: ${project.code} is the same everywhere`, () => compareEverywhere(project, fresh, clients));
  }

  // Only the stuck migration, to look at that without the rest
  const onlyLock = process.env.ONLY_LOCK === 'true';
  if (!onlyLock) {
  for (const project of working) await round('old, 1st round', project, freshOld, [old1, old2]);
  await round('old, 2nd round', history, freshOld, [old1, old2]);

  await check('old: no live updates yet, a known fault that release 1 repairs', async () => {
    await expect(liveUpdate(history, old1, old2, 10_000)).rejects.toThrow('by itself');
  });

  await check('old: edits that wait for a sync with FieldWorks, and edits of FieldWorks', async () => {
    await editIn(old1, waiting);
    await old1.sync(waiting);
    await editInFieldWorks(waiting);
    await editIn(old2, waiting);
    await old2.sync(waiting);
    return (await sql(`SELECT count(*) FROM "CrdtCommits" WHERE "ProjectId" = '${waiting.id}'`)) + ' commits on Lexbox';
  });
  await check(`old: FwHeadless is killed in a sync of ${cut.code}, between its merge and sending it`, async () => {
    await editIn(old1, cut);
    await old1.sync(cut);
    await editInFieldWorks(cut);
    const killed = killHeadlessAt(/Sync result, CrdtChanges: \d+, FwdataChanges: \d+/);
    await new Promise(r => setTimeout(r, 2000));
    await trigger(cut);
    const at = await killed;
    await headlessIsBack('old-after-kill');
    return `at "${at}"`;
  });
  await check('old: both clients edit offline', async () => {
    for (const client of [old1, old2]) {
      client.network.cut();
      for (const project of working) await editIn(client, project);
    }
  });

  await note(`## 2. The update to release 1`);
  await check('the checks of the rollout page before the update', async () => {
    for (const [name, output] of [
      ['room', await inHeadless('sh', '-c', `df -h /var/lib/fw-headless; ls -lS ${projectsRoot}/*/crdt.sqlite | head -3`)],
      ['unreadable.py', await pageScript('unreadable.py', projectsRoot)],
      ['behind.py', await pageScript('behind.py', projectsRoot)],
      ['locks.py', await pageScript('locks.py', projectsRoot)],
      ['checks.sql', await checksSql()],
      ['backup.py', await shell(`kubectl --context kind-lexbox -n languagedepot exec -i deploy/fw-headless -c fw-headless -- python3.12 - < '${join(root, 'lab-notes/groundwork/backup.py')}' | gzip > /tmp/backup.tar.gz; gunzip -c /tmp/backup.tar.gz | tar t | tail -1`)],
    ]) await note(`  - ${name}:\n\`\`\`\n${output}\n\`\`\``);
  });
  }
  // Also how the clients look just before, to compare after the update of the app
  const before = new Map<Rehearsed, Content>();
  for (const project of working) before.set(project, await old2.content(project));
  if (!await check('deploy the new version', () => deploy({lexbox: 'new', headless: 'new'}))) throw new Error('The new version does not run');
  await login();

  const freshNew = await start('fresh-new', 'new', browser);
  if (!onlyLock) {
  await check(`new: have the file of ${cut.code} rebuilt, like the page says for a sync that was cut off`, async () => {
    await inHeadless('touch', `${projectsRoot}/${folderOf(cut)}/fw/.hg/unfinished-send-receive`);
  });
  for (const project of working) {
    await check(`new: ${project.code} syncs with FieldWorks`, async () => {
      const {fwdataChanges, crdtChanges} = await syncWithFieldWorks(project);
      return `${fwdataChanges} changes for FieldWorks, ${crdtChanges} for FW Lite`;
    });
  }
  await check('the new client opens the folder of an old one, offline', async () => {
    await old2.switchTo('new');
    const wrong: string[] = [];
    for (const project of working) {
      await old2.open(project);
      wrong.push(...differences(before.get(project)!, await old2.content(project)).map(d => `${project.code}: ${d}`));
    }
    expect(wrong).toEqual([]);
    return `${working.length} projects as before, offline edits included`;
  });
  await check('both clients come online again', async () => {
    old1.network.restore();
    old2.network.restore();
    return `logged out by the restart of Lexbox: old1 ${await old1.loginAgain()}, old2 ${await old2.loginAgain()}`;
  });
  for (const project of working) {
    await check(`new: ${project.code}, the offline edits of the old and the updated client are synced`, () => settle(project, [old1, old2]));
    await check(`new: ${project.code} is the same everywhere`, () => compareEverywhere(project, freshNew, [old1, old2]));
  }
  await check('new server: an edit in the new client reaches the old one live', () => liveUpdate(history, old2, old1));
  await check('new server: an edit in the old client reaches the new one live', () => liveUpdate(history, old1, old2));
  await round('new', history, freshNew, [old1, old2]);
  await check('new: a fresh old client gets the same project from the new server', async () => {
    await freshOld.loginAgain();
    return await compareEverywhere(history, freshOld, [old1, old2]);
  });
  }
  if (onlyLock) await old1.loginAgain();

  await note(`## 3. Back to the old version`);
  async function beforeGoingBack(): Promise<string> {
    const unfinished = await inHeadless('find', projectsRoot, '-mindepth', '3', '-maxdepth', '4', '(', '-path', '*/pending_merge/state.json', '-o', '-path', '*/fw/.hg/unfinished-send-receive', ')');
    return `unfinished: ${unfinished.trim() || 'none'}; ${await pageScript('locks.py', projectsRoot)}`;
  }
  await check('the new FwHeadless is killed while it migrates a project', async () => {
    const watcher = shell(`sudo python3 '${join(import.meta.dirname, 'lock-watcher.py')}' '${folderOf(lock)}'`);
    watcher.catch(() => undefined); // it is awaited below
    await new Promise(r => setTimeout(r, 2000));
    await trigger(lock);
    const result = await watcher;
    await headlessIsBack('new-after-kill-in-migration');
    const listed = await beforeGoingBack();
    expect(listed).toContain(`${folderOf(lock)}: LOCKED`);
    return `${result}; ${listed}`;
  });
  await check('the old FwHeadless never answers for that project, and goes on syncing the others', async () => {
    await deploy({lexbox: 'new', headless: 'old'});
    await login();
    const refused = async (action: Promise<unknown>) => action.then(() => 'answered', e => /Timeout|timed out/i.test(String(e)) ? 'no answer' : String(e));
    // It opens the project before it looks at the request, so the sync isn't even queued
    expect(await refused(trigger(lock)), 'starting a sync').toBe('no answer');
    expect(await refused(admin.get(`/api/fw-lite/sync/status/${lock.id}`, {timeout: 20_000})), 'the sync status').toBe('no answer');
    await editIn(old1, history);
    await old1.sync(history);
    const other = await syncWithFieldWorks(history);
    expect(other.fwdataChanges).toBeGreaterThan(0);
    const listed = await beforeGoingBack();
    expect(listed).toContain(`${folderOf(lock)}: LOCKED`);
    return `no answer in 60 s; meanwhile ${history.code}: ${JSON.stringify(other)}; ${listed}`;
  });
  await check("the page's way out: the new version syncs the project and removes the lock", async () => {
    await deploy({lexbox: 'new', headless: 'new'});
    await login();
    const result = await syncWithFieldWorks(lock);
    const listed = await beforeGoingBack();
    expect(listed).toContain(', 0 listed');
    return `${JSON.stringify(result)}; ${listed}`;
  });
  if (!onlyLock) {
  await check('edits under the new version that the old one has to take over', async () => {
    for (const project of working) {
      await editIn(old1, project);
      await editIn(old2, project);
      await editInFieldWorks(project);
    }
    await old1.sync(history);
    await old2.sync(waiting);
    return await beforeGoingBack();
  });
  if (!await check('deploy the old version', () => deploy({lexbox: 'old', headless: 'old'}))) throw new Error('The old version does not run');
  await login();
  await check('the clients log in again', async () => {
    await Promise.all([old1, old2, freshOld, freshNew].map(client => client.loginAgain()));
  });
  for (const project of all) {
    await check(`back on old: ${project.code} is synced`, () => settle(project, [old1, old2]));
    await check(`back on old: ${project.code} is the same everywhere`, () => compareEverywhere(project, freshOld, [old1, old2]));
  }
  await round('back on old', lock, freshOld, [old1, old2]);
  await check('back on old: a fresh new client gets the same project from the old server', () => compareEverywhere(history, freshNew, [old1, old2]));

  await note(`## 4. Forward again`);
  await check('edits under the old version that the new one has to take over', async () => {
    for (const project of all) {
      await editIn(old1, project);
      await editIn(old2, project);
      await editInFieldWorks(project);
    }
    await old1.sync(history);
  });
  if (!await check('deploy the new version again', () => deploy({lexbox: 'new', headless: 'new'}))) throw new Error('The new version does not run');
  await login();
  await check('the clients log in again', async () => {
    await Promise.all([old1, old2, freshNew].map(client => client.loginAgain()));
  });
  for (const project of all) {
    await check(`forward again: ${project.code} is synced`, () => settle(project, [old1, old2]));
    await check(`forward again: ${project.code} is the same everywhere`, () => compareEverywhere(project, freshNew, [old1, old2]));
  }
  await check('forward again: live updates', () => liveUpdate(history, old2, old1));
  await check('at the end no project is left unfinished or locked', beforeGoingBack);

  await check('a project folder from the backup is put back (only looks what it does, not a requirement)', async () => {
    const name = folderOf(waiting);
    await inHeadless('mv', `${projectsRoot}/${name}`, `${projectsRoot}/${name}.replaced`);
    await shell(`gunzip -c /tmp/backup.tar.gz | kubectl --context kind-lexbox -n languagedepot exec -i deploy/fw-headless -c fw-headless -- tar x -C /var/lib/fw-headless 'projects/${name}'`);
    await kube('rollout', 'restart', 'deploy/fw-headless');
    await kube('rollout', 'status', 'deploy/fw-headless', '--timeout=300s');
    followLogs('fw-headless', 'new-with-backup');
    const synced = await settle(waiting, [old1, old2]);
    return `${synced}; ${await compareEverywhere(waiting, freshNew, [old1, old2]).catch(e => String(e))}`;
  });
  }

  await note(`\n${failures.length ? `${failures.length} checks failed` : 'Everything passed'}`);
  for (const client of running) await client.stop();
  stopFollowing();
  await kube('get', 'pods');
  expect(failures).toEqual([]);
});
