// Pictures and recordings: small files made here, each different.
import {createHash} from 'node:crypto';
import {crc32, deflateSync} from 'node:zlib';
import {existsSync, readdirSync, readFileSync} from 'node:fs';
import path from 'node:path';
import {wait} from './app.mjs';
import {RECORDING} from './model.mjs';

const pick = (list, r) => list[Math.floor(r * list.length)];
const AUDIO = 'seh-Zxxx-x-audio';
const hash = (bytes) => createHash('sha1').update(bytes).digest('hex');

function png(n) {
  const size = 40, chunk = (type, data) => {
    const body = Buffer.concat([Buffer.from(type), data]), length = Buffer.alloc(4), crc = Buffer.alloc(4);
    length.writeUInt32BE(data.length); crc.writeUInt32BE(crc32(body));
    return Buffer.concat([length, body, crc]);
  };
  const head = Buffer.alloc(13); head.writeUInt32BE(size, 0); head.writeUInt32BE(size, 4); head[8] = 8; head[9] = 2;
  const row = Buffer.concat([Buffer.alloc(1), Buffer.alloc(size * 3, Buffer.from([n * 53 % 256, n * 97 % 256, n * 31 % 256]))]);
  return Buffer.concat([Buffer.from('\x89PNG\r\n\x1a\n', 'latin1'), chunk('IHDR', head), chunk('IDAT', deflateSync(Buffer.concat(Array(size).fill(row)))), chunk('IEND', Buffer.alloc(0))]);
}
function wav(n) {
  const count = 4000, b = Buffer.alloc(44 + count, 128);
  b.write('RIFF', 0); b.writeUInt32LE(36 + count, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22);
  b.writeUInt32LE(8000, 24); b.writeUInt32LE(8000, 28); b.writeUInt16LE(1, 32); b.writeUInt16LE(8, 34); b.write('data', 36); b.writeUInt32LE(count, 40);
  for (let i = 0; i < count; i++) b[44 + i] = 128 + Math.round(60 * Math.sin(i / (3 + n % 17)));
  return b;
}

export const media = {
  // ---- pictures
  async chooseFile(s, file) {
    // Playwright hands a file over even where nobody could press the button, because another word is just opening (93005)
    if (await this.spot(s).evaluate((e) => !!e.closest('[inert]'), undefined, {timeout: 500}).catch(() => true)) return;
    // A person has to press the button for it, which closes an open list (96000)
    if (await this.p.locator('[role=option]:visible').count()) { await this.p.keyboard.press('Escape'); await wait(250); }
    await this.spot(s).locator('xpath=ancestor::*[@data-field-id="pictures"]//input[@type="file"]').setInputFiles({name: file.name, mimeType: 'image/png', buffer: png(file.n)}, {timeout: 2000});
    await wait(300);
  },
  async picture([which, how, send, speed]) {
    if (await this.dialogTitle()) return 'nowhere';
    const s = pick((await this.spots('[data-field-id="pictures"] button')).filter((s) => s.id && s.text === 'Add picture'), which);
    if (!s) return 'nowhere';
    if (!this.model.places.has(s.id + '/@in')) await this.learnIds();
    const again = how < 0.5 && this.model.items.find((i) => i.kind === 'picture' && i.status === 'kept' && i.parent === s.id && i.page === this.p);
    const file = again ? again.file : {name: `photo-${this.token()}.png`, n: this.n};
    this.left();
    await this.chooseFile(s, file);
    await this.sync();
    const {item} = this.p.robot;
    if (item?.kind !== 'picture') return 'no dialog';
    if (again && item !== again) this.problems.push({kind: 'the draft is not shown', place: 'picture ' + file.name, expected: [...again.values.values()].join(), found: ''});
    Object.assign(item, {file, parent: s.id});
    const done = `${s.id} ${file.name}: ` + await this.type([0, 1, 0, speed]);
    if (send > 0.7) return done;
    await this.submit();
    return done + ', submitted';
  },
  /** Something in the menu of a picture */
  async pictureMenu(which, name) {
    if (await this.dialogTitle()) return undefined;
    const s = pick((await this.spots('[data-field-id="pictures"] figure')).filter((s) => s.id), which);
    if (!s) return undefined;
    const nth = await this.spot(s).evaluate((e) => [...e.closest('[data-field-id]').querySelectorAll('figure')].indexOf(e));
    const ids = await this.shownIds(), id = ids?.json.senses.find((x) => x.id === s.id)?.pictures[nth]?.id;
    if (!id || !(await this.click(this.spot(s).locator('button[aria-haspopup]').last()))) return undefined;
    await wait(300);
    if (await this.click(this.p.getByRole('menuitem', {name, exact: true}).or(this.p.locator('[role=dialog] button').filter({hasText: new RegExp(`^\\s*${name}\\s*$`)})).last())) return id;
    await this.p.keyboard.press('Escape');
    return undefined;
  },
  async caption([which, , send, speed]) {
    const id = await this.pictureMenu(which, 'Edit');
    if (!id) return 'nowhere';
    await wait(350);
    if (!this.model.places.has(id + '/@in')) await this.learnIds();
    await this.sync();
    const {item} = this.p.robot;
    if (item?.kind !== 'caption') return 'no dialog';
    if (item.target && item.target !== id) this.problems.push({kind: 'the draft of another picture', place: id, expected: '', found: [...item.values.values()].join()});
    item.target = id;
    const done = id + ' ' + await this.type([0, 1, 0, speed]);
    if (send > 0.7) return done;
    await this.submit();
    return done + ', submitted';
  },
  async deletePicture([which]) {
    const id = await this.pictureMenu(which, 'Delete');
    return id ? this.confirmDelete(id) : 'nowhere';
  },
  /** The dialog closed after "Save": from now on the caption has to be stored */
  captionSaved(item) {
    for (const [place, text] of item.values) this.chosen(`${item.target}/${place}`, this.healthy ? [...this.model.allowed(`${item.target}/${place}`)][0] : '', text);
    item.status = 'stored';
  },

  // ---- recordings
  async record([which, how, out, long]) {
    if (await this.dialogTitle() && !this.p.robot.item?.values.size) return 'nowhere';
    const s = pick((await this.spots('[data-add-audio]')).filter((s) => (s.id || s.dialog) && /^(lexemeForm|citationForm|sentence)$/.test(s.field)), which);
    if (!s) return 'nowhere';
    if (s.id && !this.model.places.has(s.id + '/@in')) await this.learnIds();
    const {item} = this.p.robot, key = `${s.id}/${s.field}/${AUDIO}`;
    this.left();
    if (!(await this.click(this.spot(s)))) return 'nowhere';
    const input = this.p.locator('[role=dialog] input[type=file][accept*=audio]').last(), save = this.p.getByRole('button', {name: 'Save audio'});
    await input.waitFor({state: 'attached', timeout: 1500}).catch(() => {});
    if (!(await input.count())) return 'no dialog';
    if (how < 0.5) await input.setInputFiles({name: `word-${this.token()}.wav`, mimeType: 'audio/wav', buffer: wav(this.n)});
    else {
      await this.click(this.p.getByRole('button', {name: 'Start recording'}));
      await this.p.getByRole('button', {name: 'Stop recording'}).waitFor({timeout: 3000}).catch(() => {});
      await wait(400 + long * 900);
      await this.click(this.p.getByRole('button', {name: 'Stop recording'}));
    }
    await save.waitFor({timeout: 8000}).catch(() => {});
    if (out < 0.2) { // a slip
      await this.p.keyboard.press('Escape');
      await this.p.getByText('Discard this audio?').waitFor({timeout: 2500}).catch(() => {});
      await wait(200);
      const stay = out < 0.1;
      if (!(await this.click(this.p.getByRole('button', {name: stay ? "Don't discard" : 'Discard', exact: true}))) && !(await save.count())) this.problems.push({kind: 'no question before a recording is thrown away', place: key, expected: '', found: ''});
      await wait(300);
      if (!stay) return `${key} discarded`;
      if (!(await save.count())) { this.problems.push({kind: 'a recording is gone', place: key, expected: '', found: ''}); return 'gone'; }
    }
    for (let i = 0; i < 80 && !(await save.isEnabled({timeout: 200}).catch(() => false)) && await save.count(); i++) await wait(100);
    const said = this.said.length;
    if (!(await this.click(save))) { await this.leaveAudio(); return 'cannot be saved'; }
    for (let i = 0; i < (this.healthy ? 60 : 200) && await save.count() && this.said.length === said; i++) await wait(100);
    if (await save.count() && !this.healthy) await this.recover();
    await wait(200);
    if (await save.count()) { await this.leaveAudio(); if (s.id) this.model.allowRecording(key); else item.maybeRecording = true; return `${key} not saved`; }
    if (s.dialog) { if (this.p.robot.item === item) item.values.set(`${s.field}/${AUDIO}`, RECORDING); return `dialog ${s.field}`; }
    let uri;
    for (let i = 0; i < 15 && !uri; i++) {
      const {json} = await this.shownIds() ?? {}, o = json?.id === s.id ? json : json?.senses.flatMap((x) => x.exampleSentences).find((x) => x.id === s.id), v = o?.[s.field]?.[AUDIO];
      uri = typeof v === 'string' ? v : v?.spans?.map((x) => x.text).join('');
      if (!uri) await wait(100);
    }
    if (!uri) { this.problems.push({kind: 'the recording is not on the screen', place: key, expected: '', found: ''}); this.model.expect(key, RECORDING); return key + ' not on the screen'; }
    this.chosen(key, '', uri);
    return `${key} ${uri}`;
  },
  async leaveAudio() {
    await this.click(this.p.getByRole('button', {name: 'Cancel', exact: true}).last());
    await wait(300);
  },

  /** In a FieldWorks project the address of a file says nothing about its name, so only its content can be looked for. */
  linkedFiles(uris) {
    const dir = `${this.app.dir}/fw/${this.code}/LinkedFiles`, all = existsSync(dir) ? readdirSync(dir, {recursive: true, withFileTypes: true}).filter((f) => f.isFile()) : [];
    const there = new Set(all.map((f) => hash(readFileSync(path.join(f.parentPath, f.name))))), stored = new Map(uris), findings = [];
    if (uris.some(([k]) => !k.endsWith('/file')) && !all.some((f) => /\.(wav|webm|mp3|ogg|m4a)$/i.test(f.name))) findings.push({kind: 'the file is missing', place: uris.find(([k]) => !k.endsWith('/file'))[0], expected: 'a recording', found: ''});
    for (const i of this.model.items) if (i.kind === 'picture' && i.file && i.status === 'submitted' && stored.size && !there.has(hash(png(i.file.n)))) findings.push({kind: 'the file is missing', place: 'picture', expected: i.file.name, found: ''});
    return findings;
  },
  /** Every new file has to be there, and a picture has to be the one that was chosen */
  files(stored) {
    const findings = [], uris = [...stored].filter(([k, v]) => /^sil-media:/.test(v) && !this.initialMedia.has(v));
    if (!uris.length) return findings;
    if (this.app.kind === 'FwData') return this.linkedFiles(uris);
    const rows = this.app.sql(this.code, 'select Id, LocalPath from LocalResource');
    for (const [key, uri] of uris) {
      const row = rows.find((r) => uri.toLowerCase().includes(r.Id.toLowerCase())), at = row && path.resolve(this.app.dir, 'projects/localResourcesCache', row.LocalPath);
      if (!row || !existsSync(at)) { findings.push({kind: 'the file is missing', place: key, expected: uri, found: row?.LocalPath ?? ''}); continue; }
      if (!key.endsWith('/file')) continue;
      const id = key.split('/')[0], item = this.model.items.find((i) => i.kind === 'picture' && i.file && [...i.values].some(([p, v]) => stored.get(`${id}/${p}`) === v));
      if (item && hash(readFileSync(at)) !== hash(png(item.file.n))) findings.push({kind: 'another picture', place: key, expected: item.file.name, found: row.LocalPath});
    }
    return findings;
  },
};
