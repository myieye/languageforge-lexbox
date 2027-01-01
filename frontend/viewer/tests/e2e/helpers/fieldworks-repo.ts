import {execFile} from 'node:child_process';
import {existsSync} from 'node:fs';
import {mkdtemp, readdir, readFile, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join, relative} from 'node:path';
import {promisify} from 'node:util';
import {serverUrl, type Server} from '../config';

const run = promisify(execFile);

/**
 * A clone of a project's FieldWorks (Mercurial) repo, like FieldWorks Classic's Send/Receive makes.
 * FLEx Bridge keeps the dictionary in Linguistics/Lexicon/*.lexdb. Needs `hg` on the PATH.
 */
export class FieldWorksRepo {
  private constructor(private readonly dir: string, private readonly remoteArgs: string[]) {}

  static async clone(server: Server, projectCode: string, username: string, password: string, dir: string): Promise<FieldWorksRepo> {
    const url = `${serverUrl(server)}/hg/${projectCode}`;
    const repo = new FieldWorksRepo(dir, [
      '--config', `auth.e2e.prefix=${url}`,
      '--config', `auth.e2e.username=${username}`,
      '--config', `auth.e2e.password=${password}`,
      '--insecure', // the kind cluster's self-signed cert
      '--noninteractive',
    ]);
    // FLEx commits to a branch named after its data model version, so don't check out `default`
    await run('hg', ['clone', '--noupdate', ...repo.remoteArgs, url, dir]);
    await repo.hg('update', 'tip');
    return repo;
  }

  /** For a test's own copy. Not in the test results: CI uploads those, and a FieldWorks project can name people */
  static async cloneToTemp(server: Server, projectCode: string, username: string, password: string): Promise<FieldWorksRepo> {
    return this.clone(server, projectCode, username, password, join(await mkdtemp(join(tmpdir(), 'fw-lite-e2e-')), projectCode));
  }

  async pull(): Promise<void> {
    await this.hg('pull', ...this.remoteArgs);
    await this.hg('update', 'tip');
  }

  async getGloss(entryId: string, writingSystem: string): Promise<string> {
    return findGloss(await this.getEntry(entryId), writingSystem).gloss;
  }

  async changeGloss(entryId: string, writingSystem: string, newGloss: string): Promise<void> {
    await this.changeEntry(entryId, entry => {
      const {start, end} = findGloss(entry, writingSystem);
      return entry.slice(0, start) + newGloss + entry.slice(end);
    });
  }

  async hasEntry(entryId: string): Promise<boolean> {
    return await this.findEntry(entryId) !== undefined;
  }

  /** The entry's XML */
  async getEntry(entryId: string): Promise<string> {
    return (await this.requireEntry(entryId)).entry;
  }

  /** The XML of all entries */
  async getEntries(): Promise<Map<string, string>> {
    const lexicon = join(this.dir, 'Linguistics', 'Lexicon');
    const entries = new Map<string, string>();
    for (const name of await readdir(lexicon)) {
      if (!name.endsWith('.lexdb')) continue;
      const content = await readFile(join(lexicon, name), 'utf8');
      for (const [entry, id] of content.matchAll(/<LexEntry\s+guid="([^"]+)"[\s\S]*?<\/LexEntry>/g)) entries.set(id, entry);
    }
    return entries;
  }

  /** Edits the entry's XML, and sends it like FieldWorks Classic's Send/Receive would */
  async changeEntry(entryId: string, change: (entry: string) => string): Promise<void> {
    const {file, content, start, entry} = await this.requireEntry(entryId);
    const changed = change(entry);
    if (changed === entry) throw new Error(`The change does nothing to entry ${entryId}`);
    await writeFile(file, content.slice(0, start) + changed + content.slice(start + entry.length));
    await this.send();
  }

  /** Defines a text field for entries, in the first analysis writing system. Send it along with {@link changeEntry}. */
  async addCustomField(name: string): Promise<void> {
    const file = join(this.dir, 'FLExProject.CustomProperties');
    const field = `<CustomField class="LexEntry" key="LexEntry${name}" name="${name}" type="String" wsSelector="-1" />`;
    const content = await readFile(file, 'utf8');
    const changed = content.replace('<AdditionalFields>', start => start + field);
    // Send/Receive refuses a text of a field that isn't defined
    if (changed === content) throw new Error('The project has no custom fields yet');
    await writeFile(file, changed);
  }

  private async send(): Promise<void> {
    await this.hg('commit', '--user', 'e2e', '--message', 'Change an entry like FieldWorks Classic would');
    await this.hg('push', ...this.remoteArgs);
  }

  /** The files in LinkedFiles, by their path in there */
  async getLinkedFiles(): Promise<Map<string, Buffer>> {
    const linkedFiles = join(this.dir, 'LinkedFiles');
    if (!existsSync(linkedFiles)) return new Map();
    const paths = (await readdir(linkedFiles, {recursive: true, withFileTypes: true})).filter(f => f.isFile()).map(f => join(f.parentPath, f.name));
    return new Map(await Promise.all(paths.map(async path => [relative(linkedFiles, path), await readFile(path)] as const)));
  }

  private async requireEntry(entryId: string) {
    const found = await this.findEntry(entryId);
    if (!found) throw new Error(`Entry ${entryId} is not in the FieldWorks repo`);
    return found;
  }

  private async findEntry(entryId: string) {
    const lexicon = join(this.dir, 'Linguistics', 'Lexicon');
    for (const name of await readdir(lexicon)) {
      if (!name.endsWith('.lexdb')) continue;
      const file = join(lexicon, name);
      const content = await readFile(file, 'utf8');
      const entry = new RegExp(`<LexEntry\\s+guid="${entryId}"[\\s\\S]*?</LexEntry>`).exec(content);
      if (entry) return {file, content, start: entry.index, entry: entry[0]};
    }
    return undefined;
  }

  private async hg(command: string, ...args: string[]): Promise<void> {
    await run('hg', [command, ...args], {cwd: this.dir});
  }
}

/** Finds the gloss of the entry's first sense */
function findGloss(entry: string, writingSystem: string) {
  const gloss = new RegExp(`(<Gloss>(?:(?!</Gloss>)[\\s\\S])*?<AUni\\s+ws="${writingSystem}">)([^<]*)</AUni>`).exec(entry);
  if (!gloss) throw new Error(`The entry has no ${writingSystem} gloss: ${entry}`);
  const start = gloss.index + gloss[1].length;
  return {start, end: start + gloss[2].length, gloss: gloss[2]};
}
