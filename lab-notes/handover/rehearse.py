#!/usr/bin/env python3
"""Tries the merges of every wave with git only, after collect.py: no builds, nothing is pushed.

Releases 1 and 2 are tried as whole branches on develop. Each other wave is tried alone on release 2 (with what it
needs from earlier waves only through its own branches),
and all waves one after another. A conflict is counted, then solved by keeping both sides ("union"), so that
the next merge can be tried. The result of such a merge is only good for counting. Writes merges.json.
"""
import argparse, collections, json, os, re, subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
ap = argparse.ArgumentParser()
ap.add_argument('--work', default='/tmp/handover-work')
ap.add_argument('--harmony-only', action='store_true')
ap.add_argument('--fill-only', action='store_true', help='only write the tables of waves.md from merges.json')
args = ap.parse_args()
REPO = os.path.join(args.work, 'both.git')
TREE = os.path.join(args.work, 'tree')
UNION = os.path.abspath(os.path.join(args.work, 'union.attributes'))
data = json.load(open(os.path.join(HERE, 'pull-requests.json')))
SOLVED = 'refs/lexbox/' + data['next']
PRS = {('L' if p['fork'] == 'lexbox' else 'H') + str(p['number']): p for p in data['pull_requests']}
for k, p in PRS.items():
    p['in_copy'] = p['number'] not in (20, 21)  # what backend/harmony of #149 holds; checked by comparing the trees
CURATED = json.load(open(os.path.join(HERE, 'curated.json')))
ORDER = ['1', '2', 'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'M', '3', 'L']
# Releases 1 and 2 are merged as the branches that were tested, not one pull request at a time
RELEASES = {'1': 'claude/lab-groundwork-together', '2': 'claude/lab-release2-together'}
for w, branch in RELEASES.items():
    PRS['R' + w] = dict(head='refs/lexbox/' + branch, in_copy=True)


def git(*a, cwd=REPO, check=True):
    r = subprocess.run(['git', *a], cwd=cwd, capture_output=True, text=True, errors='replace')
    if check and r.returncode:
        raise RuntimeError(f'git {" ".join(a)}: {r.stderr[:400]} {r.stdout[-400:]}')
    return r.stdout.strip() if check else r


def kind(p):
    if re.search(r'/locales?/|\.po$', p): return 'translations'
    if re.search(r'ModelSnapshot\.cs$|\.Designer\.cs$|generated|\.verified\.|snapshot\.json|LexBoxApi/schema', p): return 'recreate'
    if re.search(r'\.md$', p): return 'docs'
    if re.search(r'[Tt]ests?[/.]|SyncChecks|\.test\.|stories', p): return 'tests'
    return 'code'


merges = {}
for line in git('log', '--merges', '--format=%h %P', SOLVED, '^refs/lexbox/develop').splitlines():
    m, *parents = line.split()
    for p in parents:
        merges.setdefault(p, []).append(m)


def solution(pr, path):
    """The merge commits below #149 that joined this branch and changed this file by hand."""
    own = git('rev-list', PRS[pr]['head'], '^refs/lexbox/develop').splitlines()
    seen = []
    for c in own[:400]:
        for m in merges.get(c, []):
            if m not in seen and git('diff-tree', '--cc', '--name-only', '--no-commit-id', m, '--', path):
                seen.append(m)
                if len(seen) == 3:
                    return seen
    return seen


def harmony_diff():
    return git('diff', '--stat', 'HEAD:', SOLVED + ':backend/harmony', cwd=TREE).splitlines()


def start(ref, harmony):
    if not os.path.isdir(TREE):
        git('worktree', 'add', '-q', '--detach', TREE, ref)
    git('merge', '--abort', cwd=TREE, check=False)
    git('checkout', '-q', '-f', '--detach', ref, cwd=TREE)
    git('clean', '-qfdx', cwd=TREE)
    if harmony:
        git('checkout', SOLVED, '--', 'backend/harmony', cwd=TREE)
        git('commit', '-q', '--allow-empty', '-m', 'Harmony as in the next batch', cwd=TREE)


def merge(pr):
    head = PRS[pr]['head']
    here = git('rev-parse', 'HEAD', cwd=TREE)
    if git('merge-base', '--is-ancestor', head, here, check=False).returncode == 0:
        return dict(pr=pr, state='already in')
    r = git('merge-tree', '--write-tree', '--name-only', '--no-messages', here, head, check=False)
    files = [f for f in r.stdout.strip().splitlines()[1:] if not f.startswith('backend/harmony/')] if r.returncode else []
    git('-c', f'core.attributesFile={UNION}', 'merge', '-q', '--no-commit', '--no-ff', head, cwd=TREE, check=False)
    if pr[0] != 'H':
        git('checkout', '-f', SOLVED, '--', 'backend/harmony', cwd=TREE)
    for f in git('diff', '--name-only', '--diff-filter=U', cwd=TREE).splitlines():
        if git('checkout', '--theirs', '--', f, cwd=TREE, check=False).returncode:
            git('checkout', '--ours', '--', f, cwd=TREE, check=False)
    git('add', '-A', cwd=TREE)
    git('commit', '-q', '--no-verify', '--allow-empty', '-m', f'Try {pr}', cwd=TREE)
    out = dict(pr=pr, state='conflict' if files else 'clean')
    if files:
        out['files'] = [dict(path=f, kind=kind(f), solved_in=solution(pr, f) if pr[0] != 'H' else []) for f in files]
    return out


def main():
    if args.fill_only:
        return fill(json.load(open(os.path.join(HERE, 'merges.json'))))
    os.environ.update(GIT_AUTHOR_NAME='rehearsal', GIT_AUTHOR_EMAIL='none@example.invalid',
                      GIT_COMMITTER_NAME='rehearsal', GIT_COMMITTER_EMAIL='none@example.invalid')
    with open(UNION, 'w') as f:
        f.write('* merge=union\n')
    waves = collections.defaultdict(list)
    for k, c in CURATED.items():
        if k in PRS:
            waves[c['wave']].append(k)
    result = dict(combined=data['combined'], next=data['next_head'], alone={}, together={}, harmony=[])
    start('refs/harmony/main', False)
    order = [k for w in ['1', 'E', '2', 'D'] for k in waves[w] if k[0] == 'H']
    order.sort(key=lambda k: not PRS[k]['in_copy'])
    for pr in order:
        if not PRS[pr]['in_copy'] and 'harmony_differs_from_149' not in result:
            result['harmony_differs_from_149'] = harmony_diff()
        result['harmony'].append(merge(pr))
    result.setdefault('harmony_differs_from_149', harmony_diff())
    if args.harmony_only:
        print(json.dumps(result['harmony_differs_from_149'], indent=1), [(m['pr'], len(m.get('files', []))) for m in result['harmony']])
        return
    steps = {w: ['R' + w] if w in RELEASES else [k for k in waves[w] if k[0] == 'L'] for w in ORDER}
    for w in ORDER:
        start('refs/lexbox/' + ('develop' if w in RELEASES else RELEASES['2']), True)
        result['alone'][w] = [merge(k) for k in steps[w]]
        report('alone', w, result['alone'][w])
    start('refs/lexbox/develop', True)
    for w in ORDER:
        result['together'][w] = [merge(k) for k in steps[w]]
        report('together', w, result['together'][w])
    result['differs_from_149'] = git('diff', '--shortstat', 'HEAD', SOLVED, cwd=TREE)
    json.dump(result, open(os.path.join(HERE, 'merges.json'), 'w'), indent=1)
    fill(result)


def fill(result):
    """Puts the conflict tables between the markers of waves.md."""
    path = os.path.join(HERE, 'waves.md')
    text = open(path).read()
    for w, rows in result['alone'].items():
        together = {m['pr']: m for m in result['together'][w]}
        real = lambda m: [f for f in m.get('files', []) if f['kind'] != 'translations']
        hit = [m for m in rows if real(m)]
        only_text = [m['pr'] for m in rows if m.get('files') and not real(m)]
        later = [m for m in result['together'][w] if real(m)]
        out = [f'**Tried:** {len(rows)} merges into ' + ('`develop`' if w in ('1', '2') else 'release 2') + f', {len(hit)} with conflicts, in '
               f'{sum(len(real(m)) for m in rows)} files. After all waves so far: {len(later)} with conflicts, in '
               f'{sum(len(real(m)) for m in later)} files.']
        if only_text:
            out[0] += ' Only in translations: ' + ', '.join(only_text) + '.'
        if hit:
            out += ['', '| Merging | Conflicts in this wave alone, and where they are solved | Files, all waves so far |',
                    '| --- | --- | --- |']
        for m in hit:
            by = collections.defaultdict(list)
            for f in real(m):
                by[', '.join(f['solved_in'][:1]) or 'final state'].append(f['path'].split('/')[-1])
            cells = [', '.join(f'`{n}`' for n in ns[:6]) + (f' and {len(ns) - 6} more' if len(ns) > 6 else '') +
                     f' ({c})' for c, ns in by.items()]
            out.append(f'| {m["pr"]} | {"; ".join(cells)} | {len(real(together[m["pr"]]))} |')
        block = f'<!-- conflicts:{w} -->\n' + '\n'.join(out) + '\n<!-- end -->'
        text = re.sub(rf'<!-- conflicts:{w} -->(?:\n(?:(?!<!-- conflicts).)*?<!-- end -->)?', lambda _: block, text, flags=re.S)
    open(path, 'w').write(text)


def report(how, w, r):
    c = collections.Counter(f['kind'] for m in r for f in m.get('files', []))
    print(how, w, len(r), 'merges,', sum(m['state'] == 'conflict' for m in r), 'with conflicts:', dict(c), flush=True)


if __name__ == '__main__':
    main()
