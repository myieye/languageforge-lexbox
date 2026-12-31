// Programs that use the local web API while people type: two of them change which dictionaries the words are in, a third one reads.
// Nothing else looks at that, so a word whose last change was answered as OK has to have it at the end, also after the app was killed.
import {wait} from './app.mjs';

export class Crowd {
  // Its own code: the robot has another one while it is in its second project, where the words have the same ids (92001)
  constructor(robot) { Object.assign(this, {robot, code: robot.code, said: new Map(), problems: [], edits: 0, reads: 0, refused: 0}); }
  api(method, where, body) { return this.robot.app.request(method, `/api/mini-lcm/${this.robot.app.kind}/${this.code}/${where}`, body); }
  async start() {
    this.main = (await this.api('GET', 'publications'))[0];
    this.programs = [this.edit(0), this.edit(1), this.read()];
  }
  async each(what) {
    while (!this.stopped) {
      if (this.paused) { this.idle++; while (this.paused) await wait(20); this.idle--; }
      try { await what(); } catch (e) {
        // the app is frozen, killed or its database locked: whether the change was made isn't known
        const known = /^(PUT|GET) .*: \d+/.test(e.message);
        if (known && !/: 404|not found/i.test(e.message) && this.robot.app.kind === 'FwData') this.problems.push({kind: 'the API refused', expected: '', found: e.message.slice(0, 300)});
        this.refused++;
        await wait(100);
      }
    }
  }
  edit(n) {
    let i = n;
    return this.each(async () => {
      const entries = await this.api('GET', 'entries?count=100000'), e = entries.filter((e) => e.id.charCodeAt(0) % 2 === n)[(i = i * 7 + 3) % 5];
      if (!e) return wait(100);
      const isIn = !e.publishIn.some((p) => p.id === this.main.id), after = {...e, publishIn: isIn ? [...e.publishIn, this.main] : e.publishIn.filter((p) => p.id !== this.main.id)};
      this.said.delete(e.id);
      await this.api('PUT', 'entry/' + e.id, {before: e, after});
      this.said.set(e.id, isIn);
      this.edits++;
      await wait(30);
    });
  }
  read() { return this.each(async () => { await this.api('GET', 'entries?count=100000'); this.reads++; await wait(50); }); }
  idle = 0;
  /** Until every program has got its answer */
  async pause() { this.paused = true; for (let i = 0; i < 600 && this.idle < 3; i++) await wait(20); }
  go() { this.paused = false; }
  async stop() {
    this.stopped = true; this.go();
    await Promise.all(this.programs ?? []);
  }
  async judge() {
    await this.stop();
    const now = new Map((await this.api('GET', 'entries?count=100000')).filter((e) => !e.deletedAt).map((e) => [e.id, e.publishIn.some((p) => p.id === this.main.id)]));
    // a merged or restored word gets its dictionaries from elsewhere
    const lost = [...this.said].filter(([id, isIn]) => now.has(id) && now.get(id) !== isIn && !this.robot.model.loose.has(id) && !this.robot.log.some((l) => /version|estored|merge/i.test(l) && l.includes(id)));
    return [...this.problems, ...lost.map(([id, isIn]) => ({kind: 'a change through the API is gone', place: id, expected: String(isIn), found: String(!isIn)}))];
  }
}
