// What the app keeps as a draft has to be on the screen again when the same thing is opened.
import {wait} from './app.mjs';
import {tidy, tokens} from './model.mjs';

/** After everything else, because it opens and closes dialogs. */
export async function shownDrafts(robot) {
  const findings = [], actual = [...(await robot.stored()).values()].join(' ') + robot.comments().join(' ');
  for (const p of robot.pages) {
    robot.p = p;
    const kept = tokens(await robot.drafts(p));
    const mine = robot.model.items.filter((i) => i.page === p && i.status === 'kept' && /word|meaning|example|picture|caption|comment/.test(i.kind)
      && tokens([...i.values.values()].join(' ')).some((t) => kept.includes(t) && !actual.includes(t) && !robot.said.includes(t)));
    if (!mine.length) continue;
    await p.setViewportSize({width: 1280, height: 800});
    await robot.goto(`/project/${robot.code}/browse`);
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
    await robot.goto(`/project/${robot.code}/browse?entryId=${id}&entryOpen=true`);
    await p.waitForFunction((id) => [...document.querySelectorAll('details code')].some((c) => c.textContent.includes(id)), id, {timeout: 8000});
    await wait(400);
  };
  const press = async (locator) => { if (!(await robot.click(locator))) throw new Error('no button'); await wait(500); };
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
