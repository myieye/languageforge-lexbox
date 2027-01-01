import {execFile, spawn, type ChildProcess} from 'node:child_process';
import {createWriteStream, mkdirSync, openSync, readFileSync} from 'node:fs';
import {appendFile, mkdtemp} from 'node:fs/promises';
import {homedir, tmpdir} from 'node:os';
import {join, resolve} from 'node:path';
import {promisify} from 'node:util';

const run = promisify(execFile);
/** develop is only ever a client */
export type Version = 'develop' | 'old' | 'new';
export type ServerVersion = Exclude<Version, 'develop'>;
export const versions: Record<Version, string> = {develop: 'develop', old: required('OLD_VERSION'), new: required('NEW_VERSION')};
export const outputDir = required('REHEARSAL_OUTPUT');
export const root = resolve(import.meta.dirname, '../../../..');
export const projectsRoot = '/var/lib/fw-headless/projects';
const notes = join(root, 'lab-notes/groundwork');
mkdirSync(outputDir, {recursive: true});

function required(name: string): string {
  const value = process.env[name];
  if (!value) throw new Error(`${name} isn't set`);
  return value;
}

export function binary(version: Version): string {
  return join(homedir(), 'rehearsal', version, 'FwLiteWeb', 'FwLiteWeb');
}

/** Only ever the throwaway cluster on the runner. Like `K` on the rollout page. */
const k8s = ['--context', 'kind-lexbox', '-n', 'languagedepot'];
export async function kube(...args: string[]): Promise<string> {
  const {stdout} = await run('kubectl', [...k8s, ...args], {maxBuffer: 1 << 30});
  return stdout;
}

const headless = ['deploy/fw-headless', '-c', 'fw-headless'];
export async function inHeadless(...command: string[]): Promise<string> {
  return await kube('exec', ...headless, '--', ...command);
}

/** Runs one of the rollout page's scripts like the page says. Returns the output and the exit code. */
export async function pageScript(script: string, ...args: string[]): Promise<string> {
  return await shell(`kubectl ${k8s.join(' ')} exec -i ${headless.join(' ')} -- python3.12 - ${args.join(' ')} < '${join(notes, script)}'`);
}

export async function shell(command: string): Promise<string> {
  const {stdout} = await run('bash', ['-c', `set -euo pipefail; ${command}`], {maxBuffer: 1 << 30});
  return stdout.trim();
}

export async function checksSql(release: 'groundwork' | 'release2'): Promise<string> {
  return await shell(`kubectl ${k8s.join(' ')} exec -i deploy/db -- sh -c 'psql -U postgres -d "$POSTGRES_DB"' < '${join(root, 'lab-notes', release, 'checks.sql')}'`);
}

export async function sql(query: string): Promise<string> {
  return (await kube('exec', 'deploy/db', '--', 'sh', '-c', `psql -U postgres -d "$POSTGRES_DB" -Atc '${query.replaceAll("'", `'"'"'`)}'`)).trim();
}

/** A copy of a project's folder in FwHeadless, made with the page's backup.py */
export async function copyProjectFolder(folder: string): Promise<string> {
  const target = await mkdtemp(join(tmpdir(), 'server-copy-'));
  await shell(`kubectl ${k8s.join(' ')} exec -i ${headless.join(' ')} -- python3.12 - ${projectsRoot}/${folder} < '${join(notes, 'backup.py')}' | tar x -C '${target}'`);
  return join(target, folder);
}

// The logs of every pod, because a replaced pod takes its log along
const followers = new Map<string, ChildProcess>();
let logNumber = 0;
export function followLogs(app: 'fw-headless' | 'lexbox', label: string): string {
  followers.get(app)?.kill();
  const file = join(outputDir, `${app}-${++logNumber}-${label}.log`);
  const out = openSync(file, 'a');
  const container = app === 'lexbox' ? 'lexbox-api' : 'fw-headless';
  followers.set(app, spawn('kubectl', [...k8s, 'logs', '-f', '--tail=-1', `deploy/${app}`, '-c', container], {stdio: ['ignore', out, out]}));
  if (app === 'fw-headless') headlessLog = file;
  return file;
}
let headlessLog = '';
export function readHeadlessLog(): string {
  return headlessLog ? readFileSync(headlessLog, 'utf8') : '';
}
export function stopFollowing(): void {
  followers.forEach(f => f.kill());
}

/** Changes the images like a deployment does, waits for it, and checks which versions run */
export async function deploy(images: {lexbox: ServerVersion, headless: ServerVersion}): Promise<string> {
  const start = Date.now();
  const kustomization = join(root, 'deployment/gha/kustomization.yaml');
  for (const [image, version] of [['lexbox-api', images.lexbox], ['lexbox-fw-headless', images.headless]] as const) {
    await run('yq', ['-i', `(.images[] | select(.name == "ghcr.io/sillsdev/${image}").newTag) = "${versions[version]}"`, kustomization]);
  }
  await shell(`kubectl --context kind-lexbox apply -k '${join(root, 'deployment/gha')}'`);
  for (const app of ['lexbox', 'fw-headless']) await kube('rollout', 'status', `deploy/${app}`, '--timeout=300s');
  // `deploy/…` in kubectl logs can still pick a pod that is going away
  for (const app of ['lexbox', 'fw-headless']) {
    await waitFor(async () => (await kube('get', 'pods', '-l', `app=${app}`, '-o', 'name')).trim().split('\n').length === 1, 90_000, `the old ${app} pod to go`);
  }
  followLogs('lexbox', images.lexbox);
  followLogs('fw-headless', images.headless);
  await waitFor(() => Promise.resolve(readHeadlessLog().includes('FwHeadless version:')), 60_000, 'the version in the log of FwHeadless');
  const version = /FwHeadless version: (\S+)/.exec(readHeadlessLog())?.[1];
  if (version !== versions[images.headless]) throw new Error(`FwHeadless is ${version}`);
  const image = await kube('get', 'pods', '-l', 'app=lexbox', '-o', 'jsonpath={.items[*].spec.containers[?(@.name=="lexbox-api")].image}');
  if (!image.endsWith(`:${versions[images.lexbox]}`)) throw new Error(`Lexbox is ${image}`);
  return `${Math.round((Date.now() - start) / 1000)} s`;
}

/** Kills FwHeadless the moment its log has a line, like a crash would. Kubernetes starts it again. */
export function killHeadlessAt(line: RegExp): Promise<string> {
  const child = spawn('kubectl', [...k8s, 'logs', '-f', '--tail=0', ...headless], {stdio: ['ignore', 'pipe', 'inherit']});
  return new Promise((resolvePromise, reject) => {
    const timer = setTimeout(() => { child.kill(); reject(new Error(`FwHeadless never logged ${line}`)); }, 180_000);
    let seen = '';
    child.stdout.on('data', (data: Buffer) => {
      seen += data.toString();
      const match = line.exec(seen);
      if (!match) return;
      child.stdout.removeAllListeners('data');
      // The brackets keep it from finding its own sudo
      run('sudo', ['pkill', '-9', '-f', '[F]wHeadless.dll']).then(() => resolvePromise(match[0]), reject);
      clearTimeout(timer);
      child.kill();
    });
  });
}

export async function headlessIsBack(label: string): Promise<void> {
  await new Promise(r => setTimeout(r, 3000));
  await kube('wait', '--for=condition=Ready', '--timeout=180s', 'pod', '-l', 'app=fw-headless');
  followLogs('fw-headless', label);
}

export async function waitFor(condition: () => Promise<boolean>, timeout: number, what: string): Promise<void> {
  const end = Date.now() + timeout;
  while (!await condition()) {
    if (Date.now() > end) throw new Error(`Waited ${timeout / 1000} s for ${what}`);
    await new Promise(r => setTimeout(r, 500));
  }
}

const results = join(outputDir, 'results.md');
export async function note(line: string): Promise<void> {
  console.log(line);
  await appendFile(results, `${line}\n`);
}

export function saveText(name: string, lines: string[]): void {
  createWriteStream(join(outputDir, name)).end(lines.join('\n'));
}
