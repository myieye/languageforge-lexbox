import {mkdtempSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {expect, request, test, type APIRequestContext, type Browser} from '@playwright/test';
import {lexboxServer, serverUrl, testPassword} from '../e2e/config';
import {FieldWorksRepo} from '../e2e/helpers/fieldworks-repo';
import {Client, type Project} from './client';
import {changeFieldsInFieldWorks, editIn, editInFieldWorks, editLinkedIn, editMergedIn, editRelease2In, editRelease2InFieldWorks, mergeInFieldWorks, take, type Rehearsed} from './edits';
import {checksSql, copyProjectFolder, deploy, followLogs, headlessIsBack, inHeadless, killHeadlessAt, note, pageScript, projectsRoot,
  root, saveText, kube, shell, sql, stopFollowing, waitFor, type Version} from './cluster';
import {differences, entriesOf, withoutRelease2, type Content} from './compare';
import {inRelease2, Ledger} from './ledger';

// One test, because every step needs the servers as the one before left them
interface SyncResult { status: string | number, error?: string, syncResult?: {fwdataChanges: number, crdtChanges: number} }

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

/** Asks for a sync that the server has to refuse, and looks that FieldWorks' repository stays as it is */
async function refusedSync(project: Rehearsed): Promise<string> {
  await project.fieldWorks.pull();
  const before = await project.fieldWorks.everything();
  await trigger(project);
  const response = await admin.get(`/api/fw-lite/sync/await-sync-finished/${project.id}`, {timeout: 300_000});
  const result = await response.json() as SyncResult;
  expect(result.error ?? JSON.stringify(result)).toContain('Lexbox needs an update');
  await project.fieldWorks.pull();
  // Not the newest commit: Send/Receive comes first and can have something of the last sync to merge
  expect(differences(before, await project.fieldWorks.everything()), 'the FieldWorks repository').toEqual([]);
  return `"${result.error}"`;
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

// Release 2 no longer copies a domain's description into each meaning. The domains themselves still have it, and are compared.
// It also works out homograph numbers by itself. An older app shows what it had.
const otherInOldApps = /\.(semanticDomains\.\d+\.description(\.\w+)?|homographNumber): /;
// Develop loses the example sentences of meanings that FieldWorks moved when it merged words, which release 1 repaired (upstream: a known fault)
const otherInDevelop = /\.exampleSentences\./;

function differencesTo(client: Client, all: Content, content: Content, project: Rehearsed): {wrong: string[], known: string[]} {
  const expected = client.version === 'new' ? all : withoutRelease2(all);
  const found = differences(expected, client.version === 'new' ? content : withoutRelease2(content));
  const isKnown = (d: string) => project.knownDifferences.has(d) || (client.version !== 'new' && otherInOldApps.test(d)) || (client.version === 'develop' && otherInDevelop.test(d));
  return {wrong: found.filter(d => !isKnown(d)), known: found.filter(isKnown)};
}

/** Compares every object of FieldWorks' file, the server's database, a fresh download and the clients, and looks for everything that was written */
async function compareEverywhere(project: Rehearsed, fresh: Client, clients: Client[], withFieldWorks = true): Promise<string> {
  const n = ++copies;
  const wrong: string[] = [];
  const known = new Set<string>();
  await fresh.delete(project).catch(() => undefined);
  await fresh.download(project);
  let all = await fresh.content(project);
  const newFresh = fresh.version === 'new';
  wrong.push(...project.ledger.checkContent(all, newFresh).map(w => `fresh ${fresh.version} client: ${w}`));
  if (withFieldWorks) {
    const {fieldWorks, server} = await fresh.readServerCopy(project, await copyProjectFolder(folderOf(project)), n);
    for (const [name, content] of [['server', server], [`fresh ${fresh.version} client`, all]] as const) {
      const d = differencesTo(fresh, fieldWorks, content, project);
      wrong.push(...d.wrong.map(w => `FieldWorks | ${name}: ${w}`));
      d.known.forEach(k => known.add(k));
    }
    wrong.push(...project.ledger.checkContent(server, newFresh).map(w => `server: ${w}`));
    wrong.push(...project.ledger.checkContent(fieldWorks, newFresh).map(w => `FieldWorks' file: ${w}`));
    all = fieldWorks;
    // What FieldWorks users get
    await project.fieldWorks.pull();
    const entries = await project.fieldWorks.getEntries();
    wrong.push(...project.ledger.check(id => entries.get(id), true).map(w => `FieldWorks' repository: ${w}`));
    wrong.push(...project.ledger.checkReversals(await project.fieldWorks.getReversals()).map(w => `FieldWorks' repository: ${w}`));
    for (const [id, times] of await project.fieldWorks.timesOwned()) if (times > 1) wrong.push(`FieldWorks' repository: object ${id} is there ${times} times`);
  }
  for (const client of clients) {
    const content = await client.content(project);
    const d = client.version === 'new' && !newFresh
      ? {wrong: differences(withoutRelease2(all), withoutRelease2(content)).filter(x => !project.knownDifferences.has(x) && !otherInOldApps.test(x)), known: []}
      : differencesTo(client, all, content, project);
    wrong.push(...d.wrong.map(w => `${withFieldWorks ? 'FieldWorks' : 'fresh client'} | ${client.name} (${client.version}): ${w}`));
    d.known.forEach(k => known.add(k));
    wrong.push(...project.ledger.checkContent(content, client.version === 'new').filter(w => client.version !== 'develop' || !/ lacks \w+ s /.test(w)).map(w => `${client.name} (${client.version}): ${w}`));
  }
  if (known.size) saveText(`known-${n}-${project.code}.txt`, [...known]);
  if (wrong.length) {
    saveText(`differences-${n}-${project.code}.txt`, wrong);
    throw new Error(`${wrong.length} differences in ${project.code} (file ${n}), for example: ${wrong.slice(0, 6).join(' // ')}`);
  }
  return `${all.size} objects the same in ${(withFieldWorks ? 3 : 1) + clients.length} places${known.size ? `, ${known.size} known differences (file ${n})` : ''}, ${project.ledger.size}`;
}

/** Has every client the same changes, also those that an app doesn't know? */
function sameChanges(project: Project, clients: Client[]): string {
  const [first, ...others] = clients.map(c => [...c.changeTypes(project)].sort());
  for (const other of others) expect(other).toEqual(first);
  return `${first.reduce((sum, [, n]) => sum + n, 0)} changes of ${first.length} kinds in ${clients.map(c => `${c.name} (${c.version})`).join(', ')}`;
}

/** Only what was there before, because the test itself goes on writing */
function goneSince(before: Content, after: Content): string {
  const keys = new Set(before.keys());
  const gone = [...keys].filter(k => !after.has(k));
  return `${gone.length} objects of before are gone: ${gone.slice(0, 5).join(', ')}`;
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
  const {old1, old2, develop1, early, freshOld} = await test.step('Old servers and projects with a history', async () => {
    await note(`## 1. The old version`);
    followLogs('lexbox', 'old');
    followLogs('fw-headless', 'old');
    await login();
    for (const code of ['r-history', 'r-waiting', 'r-cut', 'r-early', 'r-later', 'r-lock']) {
      const response = await admin.post(`/api/Testing/copyToNewProject?newProjectCode=${code}&existingProjectCode=sena-3`, {timeout: 60_000});
      expect(response.ok(), await response.text()).toBe(true);
      const id = await response.json() as string;
      projects[code] = {code, id, ledger: new Ledger(), untouched: [], knownDifferences: new Set(), fieldWorks: undefined!, linked: [], made: []};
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
      develop1: await start('develop1', 'develop', browser),
      early: await start('early', 'new', browser),
      freshOld: await start('fresh-old', 'old', browser),
    };
    for (const project of Object.values(projects)) {
      for (const client of [clients.old1, clients.old2]) await client.download(project);
      if (project.code === 'r-history') await clients.develop1.download(project);
      if (project.code === 'r-early') await clients.early.download(project);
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
  const {'r-history': history, 'r-waiting': waiting, 'r-cut': cut, 'r-early': earlyProject, 'r-later': later, 'r-lock': lock} = projects;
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
  for (const project of working) await round('old, 1st round', project, freshOld, project === history ? [old1, old2, develop1] : [old1, old2]);

  await check('apps first: a new app writes what only it knows, and the old server refuses to sync that with FieldWorks', async () => {
    await editIn(early, earlyProject);
    await editRelease2In(early, earlyProject);
    await editRelease2In(early, earlyProject);
    await early.sync(earlyProject);
    await editIn(old1, earlyProject);
    await old1.sync(earlyProject);
    await early.sync(earlyProject);
    await editInFieldWorks(earlyProject);
    return await refusedSync(earlyProject);
  });
  await check('apps first: a fresh new app, the new one and the old one agree meanwhile', async () => {
    // What was deleted in FW Lite and what FieldWorks wrote isn't on the other side yet, so only the clients are compared
    const [shared, own] = [await old1.content(earlyProject), await early.content(earlyProject)];
    expect(differences(withoutRelease2(own), shared).filter(d => !otherInOldApps.test(d))).toEqual([]);
    return sameChanges(earlyProject, [early, old1]);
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

  await note(`## 2. The update to release 2`);
  await check('the checks of the rollout page before the update', async () => {
    for (const [name, output] of [
      ['room', await inHeadless('sh', '-c', `df -h /var/lib/fw-headless; ls -lS ${projectsRoot}/*/crdt.sqlite | head -3`)],
      ['unreadable.py', await pageScript('unreadable.py', projectsRoot)],
      ['behind.py', await pageScript('behind.py', projectsRoot)],
      ['locks.py', await pageScript('locks.py', projectsRoot)],
      ['checks.sql of release 1', await checksSql('groundwork')],
      ['checks.sql of release 2', await checksSql('release2')],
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
  function clientsOf(project: Rehearsed): Client[] {
    return project === history ? [old1, old2, develop1] : project === earlyProject ? [old1, early] : [old1, old2];
  }
  async function settled(what: string, project: Rehearsed): Promise<void> {
    await check(`${what}: ${project.code} is synced`, () => settle(project, clientsOf(project)));
    await check(`${what}: ${project.code} is the same everywhere`, () => compareEverywhere(project, freshNew, clientsOf(project)));
  }
  if (!onlyLock) {
  await check(`new: have the file of ${cut.code} rebuilt, like the page says for a sync that was cut off`, async () => {
    await inHeadless('touch', `${projectsRoot}/${folderOf(cut)}/fw/.hg/unfinished-send-receive`);
  });
  for (const project of [...working, earlyProject]) {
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
      wrong.push(...differences(before.get(project)!, withoutRelease2(await old2.content(project))).filter(d => !otherInOldApps.test(d)).map(d => `${project.code}: ${d}`));
    }
    expect(wrong).toEqual([]);
    return `${working.length} projects as before, offline edits included`;
  });
  await check('both clients come online again', async () => {
    old1.network.restore();
    old2.network.restore();
    return `logged out by the restart of Lexbox: old1 ${await old1.loginAgain()}, old2 ${await old2.loginAgain()}, develop1 ${await develop1.loginAgain()}, early ${await early.loginAgain()}`;
  });
  for (const project of working) await settled('new, the offline edits of the old and the updated client', project);
  await settled('new, what the new app wrote before the server was updated', earlyProject);
  await check('new server: an edit in the new client reaches the old one live', () => liveUpdate(history, old2, old1));
  await check('new server: an edit in the old client reaches the new one live', () => liveUpdate(history, old1, old2));
  await round('new', history, freshNew, [old1, old2, develop1]);

  for (const project of [history, waiting]) {
    await check(`new: ${project.code}, custom fields, variants and complex forms in the new client, reversal entries in FieldWorks`, async () => {
      for (let i = 0; i < 3; i++) await editRelease2In(old2, project);
      await settle(project, clientsOf(project));
      await editRelease2InFieldWorks(project);
    });
    await settled('new, after that', project);
  }
  await check('new: the apps of release 1 and develop keep every change, also those they do not know', () => Promise.resolve(sameChanges(history, [freshNew, old2, old1, develop1])));
  await check('new: what the old apps say about them in their activity', async () => {
    const said: string[] = [];
    for (const client of [old1, develop1]) {
      const activity = JSON.parse(await client.activity(history)) as {changeName?: string}[];
      const names = new Map<string, number>();
      for (const {changeName} of activity) names.set(changeName ?? '?', (names.get(changeName ?? '?') ?? 0) + 1);
      said.push(`${client.name}: ${[...names].sort((x, y) => y[1] - x[1]).slice(0, 8).map(([name, n]) => `${n} x ${name}`).join(', ')}`);
      await client.openActivity(history);
      await client.screenshot(`activity-${client.version}`);
      await client.page.goto('about:blank');
    }
    return said.join('; ');
  });
  await check('new: old apps edit and delete words with custom fields, variants and reversal entries, and FieldWorks changes those', async () => {
    await editLinkedIn(old1, history);
    await old1.sync(history);
    await develop1.sync(history);
    await editLinkedIn(develop1, history);
    await editRelease2InFieldWorks(history);
  });
  await settled('new, after that', history);
  await check('new: FieldWorks gets a custom field, renames one and deletes one', async () => {
    await changeFieldsInFieldWorks(history);
    await editRelease2In(old2, history);
    // That also wrote in the field that FieldWorks has just deleted
    history.ledger.empty(`${inRelease2}Singular`);
  });
  await settled('new, after that', history);
  for (const [client, other] of [[old1, old2], [develop1, old1], [old2, old1]]) {
    // Before the merge, or after the server has synced it
    const isLater = client === old2;
    await check(`new: FieldWorks merges a word that ${client.name} (${client.version}) edits offline${isLater ? ' afterwards' : ''}`, async () => {
      const plain = history.made.filter(id => !history.linked.some(l => [l.word, l.variant, l.complexForm].includes(id)));
      const [source, target] = plain.slice(0, 2);
      await client.page.goto('about:blank');
      client.network.cut();
      const merge = async () => {
        await mergeInFieldWorks(history, source, target);
        await syncWithFieldWorks(history);
        await other.sync(history);
      };
      let late;
      try {
        if (isLater) await merge();
        late = await editMergedIn(client, history, source, isLater ? target : source);
        if (!isLater) await merge();
      } finally {
        // Otherwise a failure here makes everything after it fail too
        client.network.restore();
      }
      await client.sync(history);
      const {fwdataChanges, crdtChanges} = await syncWithFieldWorks(history);
      await settle(history, clientsOf(history));
      late.nowIn(target);
      const inTarget = await old2.getEntry(history, target);
      const complexForm = await old2.getEntry(history, late.complexForm);
      const meaning = inTarget?.senses.find(s => s.gloss['en'] === late.texts.meaning);
      expect({
        gloss: inTarget?.senses.some(s => s.gloss['en'] === late.texts.gloss),
        example: inTarget?.senses.some(s => JSON.stringify(s.exampleSentences).includes(late.texts.example)),
        meaning: !!meaning,
        'example of the meaning': JSON.stringify(meaning?.exampleSentences ?? '').includes(late.texts['example of the meaning']),
        link: complexForm?.components.map(c => c.componentEntryId),
      }, 'what came late').toEqual({gloss: true, example: true, meaning: true, 'example of the meaning': true, link: [target]});
      return `the late gloss, example, meaning with its example, and link are in the remaining word; ${fwdataChanges} changes for FieldWorks, ${crdtChanges} for FW Lite`;
    });
    await check(`new, after that merge: ${history.code} is the same everywhere`, () => compareEverywhere(history, freshNew, clientsOf(history)));
  }
  await check('new: a fresh old client gets the same project from the new server', async () => {
    await freshOld.loginAgain();
    await freshOld.delete(history).catch(() => undefined);
    await freshOld.download(history);
    await freshNew.sync(history);
    const all = await freshNew.content(history);
    const {wrong, known} = differencesTo(freshOld, all, await freshOld.content(history), history);
    expect(wrong.slice(0, 20)).toEqual([]);
    return `${known.length} known differences; ${sameChanges(history, [freshNew, freshOld])}`;
  });
  }
  await check('new: a project that is only opened by the new server, like every day, and not synced with FieldWorks', async () => {
    const response = await admin.post(`/api/fw-lite/sync/sync-harmony/${later.id}`, {timeout: 120_000});
    return `${response.status()} ${(await response.text()).slice(0, 300)}`;
  });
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
  await check('the old FwHeadless with that project, and with one that the new one only opened', async () => {
    await deploy({lexbox: 'new', headless: 'old'});
    await login();
    const refused = async (action: Promise<unknown>) => action.then(() => 'answered', e => /Timeout|timed out/i.test(String(e)) ? 'no answer' : String(e));
    // It opens the project before it looks at the request, so the sync isn't even queued
    const answers = `starting a sync: ${await refused(trigger(lock))}; the sync status: ${await refused(admin.get(`/api/fw-lite/sync/status/${lock.id}`, {timeout: 20_000}))}`;
    await old1.loginAgain();
    await editIn(old1, later);
    await old1.sync(later);
    const other = await syncWithFieldWorks(later);
    expect(other.fwdataChanges).toBeGreaterThan(0);
    // Unlike develop, release 1 removes the lock itself
    const listed = await beforeGoingBack();
    expect(answers).not.toContain('no answer');
    expect(listed).toContain(', 0 listed');
    return `${answers}; meanwhile ${later.code}: ${JSON.stringify(other)}; ${listed}`;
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
  await check('the clients log in again, and edits under the new version that the old one has to take over', async () => {
    await Promise.all([old1, old2, develop1, early, freshOld, freshNew].map(client => client.loginAgain()));
    for (const project of working) {
      await editIn(old1, project);
      await editIn(old2, project);
      await editInFieldWorks(project);
    }
    await editRelease2InFieldWorks(history);
    await editRelease2In(old2, history);
    await old1.sync(history);
    await old2.sync(waiting);
    return await beforeGoingBack();
  });
  const merged = [...working, earlyProject, lock];
  if (!await check('deploy the old version', () => deploy({lexbox: 'old', headless: 'old'}))) throw new Error('The old version does not run');
  await login();
  await check('the clients log in again', async () => {
    await Promise.all([old1, old2, develop1, early, freshOld, freshNew].map(client => client.loginAgain()));
  });
  for (const project of merged) {
    await check(`back on old: ${project.code}, which the new server synced, is refused and FieldWorks' repository stays as it is`, () => refusedSync(project));
  }
  await check('back on old: the new client goes on writing, old ones edit and delete words with variants and reversal entries', async () => {
    await old2.sync(history);
    await editRelease2In(old2, history);
    await old2.sync(history);
    await old1.sync(history);
    await editLinkedIn(old1, history);
    await develop1.sync(history);
    await editIn(develop1, history);
    for (const client of [old1, develop1, old2, old1, develop1]) await client.sync(history);
    return await refusedSync(history);
  });
  await check('back on old: the clients agree among themselves, and a fresh new one too', async () => {
    await freshNew.delete(history).catch(() => undefined);
    await freshNew.download(history);
    const all = await freshNew.content(history);
    for (const client of [old2, old1, develop1]) expect(differencesTo(client, all, await client.content(history), history).wrong.slice(0, 20), client.name).toEqual([]);
    return sameChanges(history, [freshNew, old2, old1, develop1]);
  });
  await check(`back on old: ${later.code}, which the new server only opened, is synced`, () => settle(later, [old1, old2]));
  await round('back on old', later, freshOld, [old1, old2]);
  await check(`back on old: ${later.code}, with a variant of a new app it is refused`, async () => {
    await editRelease2In(old2, later);
    await old2.sync(later);
    return await refusedSync(later);
  });

  await note(`## 4. Forward again`);
  await check('edits under the old version that the new one has to take over', async () => {
    for (const project of [...working, later]) {
      await editIn(old1, project);
      await editIn(old2, project);
      await editInFieldWorks(project);
    }
    await old1.sync(history);
  });
  if (!await check('deploy the new version again', () => deploy({lexbox: 'new', headless: 'new'}))) throw new Error('The new version does not run');
  await login();
  await check('the clients log in again', async () => {
    await Promise.all([old1, old2, develop1, early, freshNew].map(client => client.loginAgain()));
  });
  for (const project of all) await settled('forward again', project);
  await check('forward again: live updates', () => liveUpdate(history, old2, old1));
  await settled('forward again, after that', history);
  await check('at the end no project is left unfinished or locked', beforeGoingBack);
  await check('checks.sql of release 2 after the update', async () => `\n\`\`\`\n${await checksSql('release2')}\n\`\`\``);

  await check('the apps of release 1 and develop are updated: what they kept without knowing it is shown', async () => {
    const expected = await freshNew.sync(history).then(() => freshNew.content(history));
    for (const client of [old1, develop1]) {
      client.network.cut();
      await client.switchTo('new');
      await client.open(history);
      expect(differences(expected, await client.content(history)).slice(0, 20), client.name).toEqual([]);
      client.network.restore();
      await client.loginAgain();
    }
    await editRelease2In(old1, history);
    return `${expected.size} objects, before they were online again`;
  });
  await settled('with only new apps', history);
  await check('an app goes back to release 1 (only looks what it does, not a requirement)', async () => {
    const expected = await early.content(earlyProject);
    await early.switchTo('old');
    await early.loginAgain(); // the runner has no keyring that keeps the login
    const said: string[] = [];
    const attempt = async (what: string, action: () => Promise<string | void>) => said.push(await action().then(r => `${what}: ${r ?? 'works'}`, e => `${what}: ${String(e).slice(0, 300)}`));
    await attempt('opens', async () => { await early.open(earlyProject); });
    await attempt('shows', async () => `${differences(withoutRelease2(expected), withoutRelease2(await early.content(earlyProject))).length} differences`);
    await attempt('writes and syncs', async () => { await editIn(early, earlyProject); await early.sync(earlyProject); });
    await early.switchTo('new');
    await early.loginAgain();
    await attempt('forward again', async () => { await early.sync(earlyProject); return goneSince(expected, await early.content(earlyProject)); });
    return said.join('; ');
  });
  await settled('after an app went back and forward', earlyProject);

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
