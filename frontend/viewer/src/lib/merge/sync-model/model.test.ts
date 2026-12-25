import {describe, expect, it} from 'vitest';
import {follow, mergeChanges, newId, replay, undoChanges, type Change, type Commit, type Rules, type State} from './model';

const today: Rules = {safe: false, forward: false};
const safe: Rules = {safe: true, forward: false};
const forward: Rules = {safe: true, forward: true};

class Device {
  known: Commit[];
  constructor(readonly name: string, private rules: Rules, base: readonly Commit[] = []) { this.known = [...base]; }
  get state(): State { return replay(this.known, this.rules); }
  /** Like a hybrid clock: after everything this device has seen */
  commit(...changes: Change[]): Change[] {
    this.known.push({time: Math.max(0, ...this.known.map(commit => commit.time)) + 1, device: this.name, changes});
    return changes;
  }
  /** An edit that was made at the same time as others, but whose clock is ahead or behind */
  commitAt(time: number, ...changes: Change[]): Change[] {
    this.known.push({time, device: this.name, changes});
    return changes;
  }
  /** The state just before the merge's commit, as the history has it */
  before(merge: Change[]): State {
    const at = this.known.find(commit => commit.changes[0] === merge[0])!;
    return replay(this.known.filter(commit => commit.time < at.time || (commit.time === at.time && commit.device < at.device)), this.rules);
  }
  undo(merge: Change[]): Change[] {
    const changes = undoChanges(this.state, this.before(merge), merge);
    return changes.length ? this.commit(...changes) : [];
  }
  merge(source: string, target: string, combine?: Map<string, string>): Change[] { return this.commit(...mergeChanges(this.state, source, target, combine)); }
}
function sync(...devices: Device[]): State {
  const all = [...new Set(devices.flatMap(device => device.known))];
  devices.forEach(device => { device.known = [...all]; });
  return devices[0].state;
}

function twoWords(rules: Rules): [Device, Device] {
  const base = new Device('base', rules);
  base.commit({type: 'createEntry', id: 'A'}, {type: 'createEntry', id: 'B'}, {type: 'createEntry', id: 'C'},
    {type: 'createSense', id: 'a1', entryId: 'A', gloss: 'a1'}, {type: 'createSense', id: 'b1', entryId: 'B', gloss: 'b1'},
    {type: 'createExample', id: 'ea', senseId: 'a1'}, {type: 'createExample', id: 'eb', senseId: 'b1'},
    {type: 'addLink', id: 'ca', from: 'C', to: 'A'}, {type: 'createThread', id: 't', subject: 'A'}, {type: 'createThread', id: 'ta', subject: 'a1'});
  return [new Device('ann', rules, base.known), new Device('ben', rules, base.known)];
}

function show({entries, senses, examples, links}: State): string {
  return [...entries.values()].filter(entry => !entry.deleted).map(({id}) => `${id}(${[...senses.values()].filter(sense => !sense.deleted && sense.entryId === id)
    .map(sense => sense.id + [...examples.values()].filter(example => !example.deleted && example.senseId === sense.id).map(example => `:${example.id}`).join('')).join(' ')})`).join(' ')
    + [...links.values()].filter(link => !link.deleted).map(link => ` ${link.from}>${link.toSense ?? link.to}`).join('');
}

describe('two people at once', () => {
  const scenarios: Record<string, {run: (ann: Device, ben: Device) => void; today: string; safe: string; forward: string}> = {
    'the same merge twice': {
      run: (ann, ben) => { ann.merge('A', 'B'); ben.merge('A', 'B'); },
      today: 'B(a1:ea b1:eb) C() C>B', safe: 'B(a1:ea b1:eb) C() C>B', forward: 'B(a1:ea b1:eb) C() C>B',
    },
    'opposite merges': {
      run: (ann, ben) => { ann.merge('A', 'B'); ben.merge('B', 'A'); },
      today: 'C()', safe: 'B(a1:ea b1:eb) C() C>B', forward: 'B(a1:ea b1:eb) C() C>B',
    },
    'opposite merges that combine the meanings': {
      run: (ann, ben) => { ann.merge('A', 'B', new Map([['a1', 'b1']])); ben.merge('B', 'A', new Map([['b1', 'a1']])); },
      today: 'C()', safe: 'B(b1:ea:eb) C() C>B', forward: 'B(b1:ea:eb) C() C>B',
    },
    'a chain: A into B while B goes into C': {
      run: (ann, ben) => { ann.merge('A', 'B'); ben.merge('B', 'C'); },
      today: 'C(b1:eb)', safe: 'B(a1:ea) C(b1:eb) C>B', forward: 'B(a1:ea) C(b1:eb) C>B',
    },
    'the same chain, in the other order': {
      run: (ann, ben) => { ann.merge('B', 'C'); ben.merge('A', 'B'); },
      today: 'C(b1:eb)', safe: 'A(a1:ea) C(b1:eb) C>A', forward: 'C(a1:ea b1:eb)',
    },
    'a meaning added to the word that goes, with an earlier clock': {
      run: (ann, ben) => { ann.commitAt(5, ...mergeChanges(ann.state, 'A', 'B')); ben.commitAt(3, {type: 'createSense', id: 'late', entryId: 'A', gloss: 'late'}); },
      today: 'B(a1:ea b1:eb) C() C>B', safe: 'A(late) B(a1:ea b1:eb) C() C>B', forward: 'A(late) B(a1:ea b1:eb) C() C>B',
    },
    'the same, with a later clock': {
      run: (ann, ben) => { ann.merge('A', 'B'); ben.commitAt(9, {type: 'createSense', id: 'late', entryId: 'A', gloss: 'late'}); },
      today: 'B(a1:ea b1:eb) C() C>B', safe: 'B(a1:ea b1:eb) C() C>B', forward: 'B(a1:ea b1:eb late) C() C>B',
    },
    'an example added later to a meaning that was combined': {
      run: (ann, ben) => { ann.merge('A', 'B', new Map([['a1', 'b1']])); ben.commitAt(9, {type: 'createExample', id: 'late', senseId: 'a1'}); },
      today: 'B(b1:ea:eb) C() C>B', safe: 'B(b1:ea:eb) C() C>B', forward: 'B(b1:ea:eb:late) C() C>B',
    },
    'a link added later to the word that goes': {
      run: (ann, ben) => { ben.commit({type: 'createEntry', id: 'D'}); ann.merge('A', 'B'); ben.commitAt(9, {type: 'addLink', id: 'da', from: 'D', to: 'A'}); },
      today: 'B(a1:ea b1:eb) C() D() C>B', safe: 'B(a1:ea b1:eb) C() D() C>B', forward: 'B(a1:ea b1:eb) C() D() C>B D>B',
    },
    // Whoever links them saw two different words, so both stay
    'the two are linked while they are merged': {
      run: (ann, ben) => { ann.commitAt(9, ...mergeChanges(ann.state, 'A', 'B')); ben.commit({type: 'addLink', id: 'ab', from: 'A', to: 'B'}); },
      today: 'B(a1:ea b1:eb) C() C>B', safe: 'A() B(a1:ea b1:eb) C() C>B A>B', forward: 'A() B(a1:ea b1:eb) C() C>B A>B',
    },
    'the word that stays is deleted first': {
      run: (ann, ben) => { ann.commitAt(9, ...mergeChanges(ann.state, 'A', 'B')); ben.commit({type: 'delete', id: 'B'}); },
      today: 'C()', safe: 'A(a1:ea) C() C>A', forward: 'A(a1:ea) C() C>A',
    },
    // A limit of all the rules: whoever deleted B did not know what it held by then
    'the word that stays is deleted afterwards': {
      run: (ann, ben) => { ann.merge('A', 'B'); ben.commitAt(9, {type: 'delete', id: 'B'}); },
      today: 'C()', safe: 'C()', forward: 'C()',
    },
  };
  for (const [name, scenario] of Object.entries(scenarios)) {
    it.each([['today', today], ['safe', safe], ['forward', forward]] as const)(`${name}, %s`, (key, rules) => {
      const [ann, ben] = twoWords(rules);
      scenario.run(ann, ben);
      expect(show(sync(ann, ben))).toBe(scenario[key]);
    });
  }
});

describe('undo', () => {
  it.each([[new Map<string, string>()], [new Map([['a1', 'b1']])]])('puts back both words, after a sync too', (combine) => {
    const [ann, ben] = twoWords(forward);
    const before = show(ann.state);
    const merge = ann.merge('A', 'B', combine);
    expect(show(sync(ann, ben))).not.toBe(before);
    ben.undo(merge);
    expect(show(sync(ann, ben))).toBe(before);
  });

  it('leaves what was added since', () => {
    const [ann, ben] = twoWords(forward);
    const merge = ann.merge('A', 'B');
    sync(ann, ben);
    ben.commit({type: 'createSense', id: 'new', entryId: 'B', gloss: 'new'}, {type: 'setGloss', id: 'a1', gloss: 'edited'});
    ann.undo(merge);
    const state = sync(ann, ben);
    expect(show(state)).toBe('A(a1:ea) B(b1:eb new) C() C>A');
    expect(state.senses.get('a1')?.gloss).toBe('edited');
  });

  it('can be done by two people at once', () => {
    const [ann, ben] = twoWords(forward);
    const merge = ann.merge('A', 'B');
    sync(ann, ben);
    ann.undo(merge);
    ben.undo(merge);
    expect(show(sync(ann, ben))).toBe('A(a1:ea) B(b1:eb) C() C>A');
  });
});

/** What nobody deleted, but is gone. Nothing in a random history is deleted by hand. */
function lost(state: State): string[] {
  const {entries, senses, examples, links, threads} = state;
  const live = (id: string) => entries.get(id)?.deleted === false || senses.get(id)?.deleted === false;
  return [
    ...[...senses.values()].filter(sense => !live(follow(senses, sense.id))).map(({id}) => `sense ${id}`),
    ...[...senses.values()].filter(sense => !sense.deleted && !live(sense.entryId)).map(({id}) => `sense without word ${id}`),
    ...[...examples.values()].filter(example => example.deleted || !live(example.senseId)).map(({id}) => `example ${id}`),
    ...[...threads.values()].filter(thread => !live(thread.subject)).map(({id}) => `comment ${id}`),
    ...[...links.values()].filter(original => {
      // The same link twice is one link: what happens to the other one counts
      let link = original;
      while (link.deleted && link.duplicateOf) link = links.get(link.duplicateOf)!;
      if (!link.deleted) return !live(link.from) || !live(link.toSense ?? link.to);
      const from = follow(entries, link.from);
      const toSense = link.toSense && follow(senses, link.toSense);
      const to = toSense ? senses.get(toSense)!.entryId : follow(entries, link.to);
      return from !== to && ![...links.values()].some(other => !other.deleted && other.from === from && (toSense ? other.toSense === toSense : other.to === to));
    }).map(({id}) => `link ${id}`),
  ];
}

describe('random histories without deletes', () => {
  function run(rules: Rules, runs: number, withUndo: boolean, seed = 7): {runs: number; kinds: Record<string, number>; first?: string} {
    const random = (n: number) => { seed = (seed * 48271) % 2147483647; return seed % n; };
    const pick = <T>(items: T[]): T | undefined => items[random(items.length)];
    const kinds: Record<string, number> = {};
    let failed = 0;
    let first: string | undefined;
    for (let i = 0; i < runs; i++) {
      const base = new Device('base', rules);
      const ids = ['A', 'B', 'C', 'D'];
      base.commit(...ids.map(id => ({type: 'createEntry' as const, id})), ...ids.map(id => ({type: 'createSense' as const, id: `${id}s`, entryId: id, gloss: id})));
      const devices = ['ann', 'ben', 'cat'].map(name => new Device(name, rules, base.known));
      const merges: Change[][] = [];
      const log: string[] = [];
      for (let step = 0; step < 14; step++) {
        const device = pick(devices)!;
        const {state} = device;
        const entries = [...state.entries.values()].filter(entry => !entry.deleted).map(({id}) => id);
        const senses = [...state.senses.values()].filter(sense => !sense.deleted);
        const [a, b] = [pick(entries)!, pick(entries)!];
        const action = random(withUndo ? 8 : 7);
        log.push(`${device.name}:${action}:${a}${b}`);
        if (action < 2 && a !== b) {
          const target = senses.filter(sense => sense.entryId === b);
          const combine = new Map(senses.filter(sense => sense.entryId === a && target.length && random(2)).map(sense => [sense.id, pick(target)!.id]));
          merges.push(device.merge(a, b, combine));
        } else if (action === 2) device.commit({type: 'createSense', id: newId('s'), entryId: a, gloss: 'x'});
        else if (action === 3 && senses.length) device.commit({type: 'createExample', id: newId('e'), senseId: pick(senses)!.id});
        else if (action === 4 && a !== b) device.commit({type: 'addLink', id: newId('l'), from: a, to: b});
        else if (action === 5) device.commit({type: 'createThread', id: newId('t'), subject: random(2) ? a : pick(senses)?.id ?? a});
        else if (action === 6) sync(pick(devices)!, device);
        else if (action === 7) {
          const known = merges.filter(merge => device.known.some(commit => commit.changes[0] === merge[0]));
          if (known.length) device.undo(pick(known)!);
        }
      }
      const problems = lost(sync(...devices));
      if (problems.length) {
        failed++;
        first ??= `${log.join(' ')} -> ${problems.join(', ')}`;
        for (const kind of new Set(problems.map(problem => problem.replace(/ \S+$/, '')))) kinds[kind] = (kinds[kind] ?? 0) + 1;
      }
    }
    return {runs: failed, kinds, first};
  }

  it('loses things today and with only the safe changes, so the check can see a loss', () => {
    const results = {today: run(today, 1500, false), safe: run(safe, 1500, false)};
    console.log('of 1500 histories, with a loss:', JSON.stringify(results));
    expect(results.today.runs).toBeGreaterThan(results.safe.runs);
    expect(results.safe.runs).toBeGreaterThan(0);
  });

  it('loses nothing when a merged word passes things on', () => {
    for (const seed of [7, 11, 13, 17]) expect(run(forward, 5000, false, seed)).toEqual({runs: 0, kinds: {}, first: undefined});
  });

  // Two people merge the same word into different ones, and one of them undoes it. The word is back for both, but not the
  // link between it and the word the other one chose.
  it('with undo in between, only loses a link in a rare case', () => {
    const result = run(forward, 5000, true);
    console.log('with undo, of 5000 histories with a loss:', JSON.stringify(result));
    expect(Object.keys(result.kinds)).toEqual(['link']);
    expect(result.runs).toBeLessThanOrEqual(10);
  });
});
