// The real app: FwLiteWeb with the built viewer, on a port and in a data folder of its own.
import {spawn, spawnSync} from 'node:child_process';
import {copyFileSync, cpSync, mkdirSync, openSync, readdirSync, renameSync, rmSync} from 'node:fs';
import {createRequire} from 'node:module';
import path from 'node:path';

export const repo = path.resolve(import.meta.dirname, '../..');
export const {chromium, devices} = createRequire(repo + '/frontend/viewer/package.json')('@playwright/test');
export const wait = (ms) => new Promise((r) => setTimeout(r, ms));
// Another build of the backend, e.g. one with a fault in it
const bin = process.env.ROBOT_BIN ?? repo + '/backend/FwLite/FwLiteWeb/bin/Debug/net11.0/linux-x64';

export class App {
  constructor(port, dir, kind = 'Harmony') {
    Object.assign(this, {port, dir, kind, url: `http://localhost:${port}`});
  }
  async start({fresh = false} = {}) {
    if (fresh && await fetch(this.url, {signal: AbortSignal.timeout(2000)}).then(() => true, () => false)) throw new Error('port ' + this.port + ' is in use');
    if (fresh) rmSync(this.dir, {recursive: true, force: true});
    mkdirSync(this.dir + '/projects', {recursive: true});
    mkdirSync(this.dir + '/fw', {recursive: true});
    const log = openSync(this.dir + '/web.log', 'a');
    this.child = spawn('dotnet', ['FwLiteWeb.dll', '--contentRoot', repo + '/backend/FwLite/FwLiteWeb'], {
      cwd: bin, stdio: ['ignore', log, log],
      env: {...process.env, PATH: '/root/.dotnet:' + process.env.PATH, DOTNET_ROOT: '/root/.dotnet', TZ: 'Europe/Vienna',
        ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: this.url, Analytics__Enabled: 'false', FwLite__UseDevAssets: 'false',
        LcmCrdt__ProjectPath: this.dir + '/projects', FwDataBridge__ProjectsFolder: this.dir + '/fw', FwDataBridge__TemplatesFolder: path.dirname(this.dir) + '/seed/templates', FwLiteWeb__OpenBrowser: 'false',
        FwLiteWeb__LogFileName: this.dir + '/fw-lite-web.log', Auth__CacheFileName: this.dir + '/msal.json'},
    });
    this.child.once('exit', (code, signal) => this.stopping || console.log('the backend stopped by itself', code, signal));
    this.stopping = false;
    for (let i = 0; i < 300; i++) {
      if (await fetch(this.url + '/api/localProjects', {signal: AbortSignal.timeout(3000)}).then((r) => r.ok, () => false)) return;
      await wait(150);
    }
    throw new Error('the backend does not start, see ' + this.dir + '/web.log');
  }
  /** Where the project is in the app: a copy opened in FieldWorks Lite, or a FieldWorks project itself */
  get base() { return this.kind === 'FwData' ? '/fwdata' : '/project'; }
  /** A project of its own for a history */
  addProject(template, code) {
    if (this.kind !== 'FwData') return copyFileSync(template + '.sqlite', `${this.dir}/projects/${code}.sqlite`);
    cpSync(template + '-fw', `${this.dir}/fw/${code}`, {recursive: true});
    renameSync(`${this.dir}/fw/${code}/${readdirSync(`${this.dir}/fw/${code}`).find((f) => f.endsWith('.fwdata'))}`, `${this.dir}/fw/${code}/${code}.fwdata`);
  }
  freeze() { this.child.kill('SIGSTOP'); }
  thaw() { this.child.kill('SIGCONT'); }
  async kill() {
    this.stopping = true;
    const gone = new Promise((r) => this.child.once('exit', r));
    if (this.child.exitCode === null && this.child.signalCode === null) { this.child.kill('SIGKILL'); await gone; }
  }
  /** Keeps the project's database locked, so that saving waits, and is refused after 30 s. */
  lock(code) {
    const c = spawn('python3', ['-u', '-c', `import sqlite3,sys
c=sqlite3.connect(sys.argv[1],timeout=20,isolation_level=None);c.execute('BEGIN IMMEDIATE');print('locked',flush=True);sys.stdin.read();c.execute('ROLLBACK')`,
    `${this.dir}/projects/${code}.sqlite`]);
    const gone = new Promise((r) => c.once('exit', r));
    return new Promise((r) => c.stdout.once('data', () => r(() => { c.stdin.end(); return gone; })));
  }
  /** Rows of the project's database, for what the API doesn't give (comments). */
  sql(code, query) {
    const r = spawnSync('python3', ['-c', `import sqlite3,sys,json
c=sqlite3.connect('file:'+sys.argv[1]+'?mode=ro',uri=True,timeout=20);c.row_factory=sqlite3.Row
print(json.dumps([dict(r) for r in c.execute(sys.argv[2])],default=str))`, `${this.dir}/projects/${code}.sqlite`, query], {encoding: 'utf8', maxBuffer: 1e8});
    if (r.status) throw new Error(r.stderr);
    return JSON.parse(r.stdout);
  }
  async request(method, where, body) {
    const r = await fetch(this.url + where, {method, headers: body && {'content-type': 'application/json'}, body: body && JSON.stringify(body), signal: AbortSignal.timeout(60000)});
    const text = await r.text();
    if (!r.ok) throw new Error(`${method} ${where}: ${r.status} ${text.slice(0, 300)}`);
    return text ? JSON.parse(text) : undefined;
  }
  api(code, method, where, body) {
    if (this.colleague?.robot.code === code) return this.colleague.api(method, where, body);
    return this.request(method, `/api/mini-lcm/${this.kind}/${code}/${where}`, body);
  }
}
