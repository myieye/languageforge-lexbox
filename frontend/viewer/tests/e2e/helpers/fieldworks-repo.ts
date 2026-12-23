import {execFile} from 'node:child_process';
import {readdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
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

  async pull(): Promise<void> {
    await this.hg('pull', ...this.remoteArgs);
    await this.hg('update', 'tip');
  }

  async getGloss(entryId: string, writingSystem: string): Promise<string> {
    return (await this.findGloss(entryId, writingSystem)).gloss;
  }

  async changeGloss(entryId: string, writingSystem: string, newGloss: string): Promise<void> {
    const {file, content, start, end} = await this.findGloss(entryId, writingSystem);
    await writeFile(file, content.slice(0, start) + newGloss + content.slice(end));
    await this.hg('commit', '--user', 'e2e', '--message', 'Change a gloss like FieldWorks Classic would');
    await this.hg('push', ...this.remoteArgs);
  }

  /** Finds the gloss of the entry's first sense */
  private async findGloss(entryId: string, writingSystem: string) {
    const lexicon = join(this.dir, 'Linguistics', 'Lexicon');
    for (const name of await readdir(lexicon)) {
      if (!name.endsWith('.lexdb')) continue;
      const file = join(lexicon, name);
      const content = await readFile(file, 'utf8');
      const entry = new RegExp(`<LexEntry\\s+guid="${entryId}"[\\s\\S]*?</LexEntry>`).exec(content);
      if (!entry) continue;
      const gloss = new RegExp(`(<Gloss>(?:(?!</Gloss>)[\\s\\S])*?<AUni\\s+ws="${writingSystem}">)([^<]*)</AUni>`).exec(entry[0]);
      if (!gloss) throw new Error(`Entry ${entryId} has no ${writingSystem} gloss in ${name}`);
      const start = entry.index + gloss.index + gloss[1].length;
      return {file, content, start, end: start + gloss[2].length, gloss: gloss[2]};
    }
    throw new Error(`Entry ${entryId} is not in the FieldWorks repo`);
  }

  private async hg(command: string, ...args: string[]): Promise<void> {
    await run('hg', [command, ...args], {cwd: this.dir});
  }
}
