// What the app keeps as a draft has to be on the screen again when the same thing is opened.
import {wait} from './app.mjs';
import {tidy, tokens} from './model.mjs';

/** After everything else, because it opens and closes dialogs. */
export async function shownDrafts(robot) {
  const findings = [], actual = [...(await robot.stored()).values()].join(' ') + (await robot.comments()).join(' ');
  for (const p of robot.pages) {
    robot.p = p;
    const kept = tokens(await robot.drafts(p));
    const mine = robot.model.items.filter((i) => i.page === p && (i.status === 'kept' && /word|meaning|example|picture|caption|comment/.test(i.kind) || i.status === 'maybe' && i.kind === 'task' || i.topic && /maybe|kept/.test(i.status))
      && tokens([...i.values.values()].join(' ')).some((t) => kept.includes(t) && !actual.includes(t) && !robot.said.includes(t)));
    if (!mine.length) continue;
    await p.setViewportSize({width: 1280, height: 800});
    await robot.goto(`${robot.app.base}/${robot.code}/browse`);
    for (const item of mine) {
      const seen = await look(robot, item).catch((e) => 'not looked: ' + e.message.split('\n')[0]);
      const marks = tokens([...item.values.values()].join(' '));
      if (!seen || seen.startsWith('not looked')) robot.note('draft of', item.kind, 'not looked at', marks, seen ?? '');
      else if (!marks.every((t) => seen.includes(t))) findings.push({kind: 'the draft is not shown', place: item.kind, expected: Object.fromEntries(item.values), found: seen.slice(0, 400), lost: marks.filter((t) => !seen.includes(t))});
      else robot.note('draft is shown:', item.kind, marks);
      await robot.escapeAll();
    }
  }
  return findings;
}

const gone = (robot, id) => !id || !robot.model.places.has(id + '/@in') || robot.model.allowed(id + '/@in').has('');

/** The text that is shown when the thing is opened again. Undefined if that can't be done, e.g. its word was deleted. */
async function look(robot, item) {
  const {p} = robot;
  const texts = async () => tidy((await robot.fields()).filter((f) => f.dialog).map((f) => f.text).join(' '));
  const open = async (id) => {
    await robot.goto(`${robot.app.base}/${robot.code}/browse?entryId=${id}&entryOpen=true`);
    await p.waitForFunction((id) => [...document.querySelectorAll('details code')].some((c) => c.textContent.includes(id)), id, {timeout: 8000});
    await wait(400);
  };
  const press = async (locator) => { if (!(await robot.click(locator))) throw new Error('no button'); await wait(500); };
  const marks = tokens([...item.values.values()].join(' '));
  if (item.topic) { // of "Add words": half typed, or not saved yet
    await robot.goto(`${robot.app.base}/${robot.code}/add-words`);
    let seen = '';
    // Windows that load again can take over each other's half-typed words (96302)
    for (const other of robot.pages) if (other !== p) { await other.goto(`${robot.app.url}${robot.app.base}/${robot.code}/add-words`).catch(() => {}); await other.locator('#add-word').waitFor({timeout: 8000}).catch(() => {}); }
    for (let i = 0; i < 15 && !marks.every((t) => seen.includes(t)); i++) {
      await wait(200);
      seen = (await Promise.all(robot.pages.map((p) => p.evaluate(() => [...document.querySelectorAll('main input,main textarea')].map((e) => e.value).join(' ') + ' ' + document.querySelector('main').innerText).catch(() => '')))).join(' ');
      const stored = [...(await robot.stored()).values()].join(' ');
      if (marks.every((t) => stored.includes(t))) return stored; // it went on saving
    }
    return tidy(seen) || ' ';
  }
  if (item.kind === 'task') { // skipped: it waits with the meaning or example that it was typed for
    const draft = await p.evaluate((marks) => {
      for (const [k, v] of Object.entries(sessionStorage)) if (k.startsWith('draft-task:'))
        for (const [key, value] of JSON.parse(v)) if (marks.some((t) => JSON.stringify(value.after).includes(t))) return key;
    }, marks);
    if (!draft) return undefined;
    const at = draft.lastIndexOf(':'), task = draft.slice(0, at), id = draft.slice(at + 1);
    const entry = (await robot.app.api(robot.code, 'GET', 'entries?count=100000')).find((e) => JSON.stringify(e).includes(id));
    if (!entry) return undefined;
    await robot.goto(`${robot.app.base}/${robot.code}/tasks?taskId=${encodeURIComponent(task)}`);
    const row = p.locator('[role=table] [role=row]').filter({hasText: Object.values(entry.lexemeForm)[0]}).first();
    await row.waitFor({timeout: 5000}).catch(() => {});
    if (!(await robot.click(row))) return undefined; // somebody else filled it in, so it isn't in the list any more
    let all = '';
    for (let i = 0; i < 6; i++) { // a word can have several
      await wait(500);
      all += ' ' + await texts();
      if (marks.every((t) => all.includes(t)) || !(await robot.click(robot.dialog().getByRole('button', {name: 'Skip', exact: true})))) break;
    }
    return all || ' ';
  }
  if (item.kind === 'word') {
    let all = '';
    for (let i = 0; i < 6; i++) { // the latest first; the next one when that is gone
      if (!(await robot.dialogTitle())) await press(p.getByRole('button', {name: /^New word$/}));
      const now = await texts();
      all += ' ' + now;
      if (tokens([...item.values.values()].join(' ')).every((t) => now.includes(t))) return now;
      if (!tokens(now).length) break;
      const other = robot.model.items.find((x) => x !== item && x.kind === 'word' && [...x.values.values()].some((v) => tokens(v).some((t) => now.includes(t))));
      if (other) other.status = 'seen';
      await press(robot.dialog().getByRole('button', {name: 'Cancel', exact: true}));
    }
    return all || ' ';
  }
  if (item.kind === 'comment') {
    if (gone(robot, item.entry)) return undefined;
    await open(item.entry);
    await press(p.getByRole('button', {name: /^Comments/}).first());
    await wait(800);
    let all = '';
    for (let i = 0; i < 6; i++) { // each about something else; the others are listed as "Draft"
      all += ' ' + await p.evaluate(() => [...document.querySelectorAll('textarea')].map((e) => e.value).join(' '));
      if (tokens(item.values.get('text')).every((t) => all.includes(t)) || !(await robot.click(p.getByRole('button', {name: /^Draft /}).last()))) break;
      await wait(400);
    }
    return all;
  }
  const entries = await robot.app.api(robot.code, 'GET', 'entries?count=100000');
  const entry = entries.find((e) => e.id === item.parent || e.senses.some((s) => s.id === item.parent || s.pictures.some((x) => x.id === item.target)));
  if (!entry || gone(robot, entry.id)) return undefined;
  await open(entry.id);
  if (item.kind === 'meaning') await press(p.getByRole('button', {name: 'Add meaning', exact: true}));
  if (item.kind === 'example') await press(p.locator('[data-add-example]').nth(entry.senses.findIndex((s) => s.id === item.parent)));
  if (item.kind === 'picture') {
    const s = (await robot.spots('[data-field-id="pictures"] button')).find((s) => s.id === item.parent && s.text === 'Add picture');
    if (!s) return undefined;
    await robot.chooseFile(s, item.file);
  }
  if (item.kind === 'caption') {
    const all = entry.senses.flatMap((s) => s.pictures), n = all.findIndex((x) => x.id === item.target);
    if (await robot.pictureMenu((n + 0.5) / all.length, 'Edit') !== item.target) return undefined;
    await wait(400);
  }
  if (!(await robot.dialogTitle())) throw new Error('no dialog');
  const fields = await robot.fields(), places = fields.map((f) => `${f.field}/${f.ws}`);
  if ([...item.values.keys()].some((k) => /gloss|definition|sentence|caption|translations|custom/.test(k) && !places.includes(k))) return undefined; // this view hides it
  return texts().then((t) => t || ' ');
}
