#!/usr/bin/env python3
"""Collects every open pull request of both forks into pull-requests.json and pull-requests.md.

Run again with:  python3 lab-notes/handover/collect.py
Needs git and gh (read access). Reads only; writes the two files beside it and a bare clone in --work.
What only a person can know (plain sentence, wave, replaced by, what must go together) comes from
curated.json. Pull requests that are missing there are listed at the end of the run.
"""
import argparse, json, os, re, subprocess
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
FORKS = {'lexbox': 'myieye/languageforge-lexbox', 'harmony': 'myieye/harmony'}
DEFAULT_BASE = {'lexbox': 'develop', 'harmony': 'main'}
COMBINED = 'refs/lexbox/claude/everything'

ap = argparse.ArgumentParser()
ap.add_argument('--work', default='/tmp/handover-work', help='bare clone, can be deleted')
ap.add_argument('--next', default='claude/lab-batch25', help='lab branch with the next batch for #149')
ap.add_argument('--reference', help='local clone to borrow objects from')
args = ap.parse_args()
REPO = os.path.join(args.work, 'both.git')
NEXT = 'refs/lexbox/' + args.next
# These fail at random in WebKit on branches without #139, which steadies them.
FLAKY = re.compile(r'\[webkit\] › tests/ui/(entries-list|long-select)\.test\.ts')
STEADY = 'refs/lexbox/claude/steady-webkit-list-tests'


def git(*a, ok=(0,)):
    r = subprocess.run(['git', '-C', REPO, *a], capture_output=True, text=True, errors='replace')
    if r.returncode not in ok:
        raise RuntimeError(f'git {" ".join(a)}: {r.stderr[:300]}')
    return r.stdout.strip() if ok == (0,) else (r.returncode, r.stdout)


def gh(path):
    r = subprocess.run(['gh', 'api', path], capture_output=True, text=True)
    if r.returncode:
        raise RuntimeError(f'{path}: {r.stderr[:300]}')
    return json.loads(r.stdout)


def pages(path, key=None):
    out, page = [], 1
    while True:
        d = gh(f'{path}{"&" if "?" in path else "?"}per_page=100&page={page}')
        d = d[key] if key else d
        out += d
        if len(d) < 100:
            return out
        page += 1


def fetch():
    if not os.path.isdir(REPO):
        os.makedirs(args.work, exist_ok=True)
        subprocess.run(['git', 'init', '-q', '--bare', REPO], check=True)
        if args.reference:
            path = subprocess.run(['git', '-C', args.reference, 'rev-parse', '--path-format=absolute',
                                   '--git-common-dir'], capture_output=True, text=True, check=True).stdout.strip()
            with open(os.path.join(REPO, 'objects/info/alternates'), 'w') as f:
                f.write(path + '/objects\n')
    for name, repo in FORKS.items():
        git('fetch', '-q', '--prune', '--no-tags', f'https://github.com/{repo}',
            f'+refs/heads/*:refs/{name}/*')


SKIP = [
    ('generated', re.compile(r'generated-types/|\.generated\.|Migrations/.*\.Designer\.cs$|ModelSnapshot\.cs$|'
                             r'pnpm-lock\.yaml$|schema\.graphql$|openapi.*\.json$|/generated/')),
    ('locales', re.compile(r'/locales?/|\.po$')),
    ('fixtures', re.compile(r'\.verified\.|\.fwdata$|\.sqlite$|\.(png|jpg|webp|webm|wav|mp3|zip|gif|svg)$|'
                            r'[Ff]ixtures?/|Snapshots?/.*\.(json|txt)$|templates?/.*\.json$|snapshot\.json$')),
]


def size(base, head):
    mb = git('merge-base', base, head)
    s = dict(files=0, added=0, removed=0, harmony_files=0, generated=0, locales=0, fixtures=0, test_lines=0)
    risky = set()
    for line in git('diff', '--numstat', '--no-renames', mb, head).splitlines():
        a, d, p = line.split('\t', 2)
        a, d = (0 if a == '-' else int(a)), (0 if d == '-' else int(d))
        kind = next((k for k, rx in SKIP if rx.search(p)), None)
        if re.search(r'Migrations/\d{8,}_.*(?<!Designer)\.cs$', p):
            risky.add('server migration' if 'LexData' in p else 'app migration')
        if kind:
            s[kind] += 1
            continue
        if p.startswith('backend/harmony/'):
            s['harmony_files'] += 1
            continue
        s['files'] += 1
        s['added'] += a
        s['removed'] += d
        if re.search(r'[Tt]ests?[/.]|SyncChecks|\.test\.|\.stories\.', p):
            s['test_lines'] += a + d
        if re.search(r'(?<!Tests/)Changes/[^/]*\.cs$', p) and 'Tests' not in p:
            risky.add('stored changes')
        if re.search(r'LcmCrdtKernel\.cs$', p) and 'Tests' not in p:
            risky.add('model registration')
        if re.search(r'FwLiteProjectSync/|FwHeadless/|MiniLcm/SyncHelpers/', p) and 'Test' not in p:
            risky.add('sync')
        if re.search(r'LexBoxApi/|LexData/|LexCore/', p):
            risky.add('server')
    s['lines'] = s['added'] + s['removed']
    return s, sorted(risky)


def ancestor(a, b):
    return git('merge-base', '--is-ancestor', a, b, ok=(0, 1))[0] == 0


def conflicts(base, head):
    code, out = git('merge-tree', '--write-tree', '--name-only', '--no-messages', base, head, ok=(0, 1))
    return out.strip().splitlines()[1:] if code else []


def record(body, head):
    """The review record table: rows, the two lines below it, and what doesn't add up."""
    rows, problems = [], []
    m = re.search(r'#+ *Review record(.*)', body or '', re.S)
    if not m:
        return dict(rows=[], changed=None, worth=None, problems=['no review record'])
    text = re.sub(r"\b(Tim|Kevin|Sara)\b", 'a person', m.group(1))  # no names in a public file
    for line in text.splitlines():
        c = [x.strip() for x in line.strip().strip('|').split('|')]
        if not line.strip().startswith('|') or len(c) < 2 or c[0] in ('Review', '') or set(c[0]) <= set('-: '):
            continue
        c += [''] * (4 - len(c))
        row = dict(review=c[0], done=c[1], at=c[2], result=' '.join(c[3:])[:400])
        done = not re.match(r'(no\b|not\b|-|$)', c[1].lower())
        row['yes'] = done
        sha = re.search(r'\b[0-9a-f]{7,40}\b', c[2])
        combined = 'combined' in c[0].lower()
        if done and sha:
            code, full = git('rev-parse', '--verify', '-q', sha.group() + '^{commit}', ok=(0, 1, 128))
            if code:
                problems.append(f'{c[0]}: commit {sha.group()} is unknown')
            elif not combined:
                if ancestor(full.strip(), head):
                    row['commits_since'] = int(git('rev-list', '--count', '--no-merges', '--first-parent',
                                                   f'{full.strip()}..{head}'))
                else:
                    problems.append(f'{c[0]}: commit {sha.group()} is not in this branch')
        elif done and not combined:
            problems.append(f'{c[0]}: done, but no commit named')
        rows.append(row)
    def after(label):
        m = re.search(r'\*\*' + label + r':?\*\*:?\s*(.*)', text)
        return m.group(1).strip()[:900] if m else None
    changed, worth = after('Changed since the last review'), after('Worth more review')
    if not rows:
        problems.append('empty review record')
    if worth is None:
        problems.append('no "Worth more review"')
    level = re.match(r'\W*(low|medium|high|none|no)\b', (worth or '').lower())
    return dict(rows=rows, changed=changed, worth=worth, level=level.group(1) if level else None, problems=problems)


def failed_tests(repo, run):
    """Names of what failed in a run, read from the logs."""
    names = set()
    for j in gh(f'repos/{repo}/actions/runs/{run["id"]}/jobs?per_page=100')['jobs']:
        if j['conclusion'] != 'failure':
            continue
        log = subprocess.run(['gh', 'api', f'repos/{repo}/actions/jobs/{j["id"]}/logs'], capture_output=True)
        log = re.sub(r'\x1b\[[0-9;]*m', '', log.stdout.decode(errors='replace'))
        found = set(re.findall(r'\bfailed ([A-Z][\w]+(?:\.\w+){2,})', log, re.I))
        block = re.search(r'\s\d+ failed$(.*?)\s\d+ (?:flaky|passed|skipped|did not run)', log, re.M | re.S)
        if block:
            found |= set(re.findall(r'\[\w+\] › \S+?\.ts:\d+', block.group(1)))
        names |= found or {'job: ' + j['name']}
    return sorted(names)[:12]


def ci(repo, head, branch, steady):
    skipped = ('skipped', 'neutral')
    runs = gh(f'repos/{repo}/actions/runs?head_sha={head}&per_page=100')['workflow_runs']
    by = {}
    for r in sorted(runs, key=lambda r: r['created_at']):
        by[r['name']] = r
    real = {k: r for k, r in by.items() if r['conclusion'] not in skipped}
    if real:
        bad = {k: r for k, r in real.items() if r['conclusion'] != 'success'}
        ends = {r['conclusion'] or 'running' for r in bad.values()}
        state = 'green' if not bad else 'red' if 'failure' in ends else 'running' if 'running' in ends else 'stopped'
        failed = [t for r in bad.values() if r['conclusion'] == 'failure' for t in failed_tests(repo, r)]
        if state == 'red' and failed and not steady and all(FLAKY.search(t) for t in failed):
            state = 'red, only known WebKit tests'
        return dict(state=state, runs={k: r['conclusion'] or r['status'] for k, r in real.items()}, failed=failed)
    old = [r for r in gh(f'repos/{repo}/actions/runs?branch={branch}&per_page=100')['workflow_runs']
           if r['conclusion'] in ('success', 'failure')]
    last = None
    if old:
        code, n = git('rev-list', '--count', '--no-merges', f'{old[0]["head_sha"]}..{head}', ok=(0, 128))
        last = dict(at=old[0]['head_sha'][:9], name=old[0]['name'], conclusion=old[0]['conclusion'],
                    commits_since=None if code else int(n))
    return dict(state='none', runs={}, last_run=last)


def one(fork, p, heads):
    head, base, branch = p['head']['sha'], p['base']['ref'], p['head']['ref']
    if git('cat-file', '-t', head, ok=(0, 128))[0]:
        git('fetch', '-q', f'https://github.com/{FORKS[fork]}', head)
    baseref = f'refs/{fork}/{base}'
    main = f'refs/{fork}/{DEFAULT_BASE[fork]}'
    s, risky = size(baseref, head)
    c = conflicts(baseref, head)
    merged = git('for-each-ref', '--merged', head, '--format=%(objectname)', f'refs/{fork}/').splitlines()
    dev_mb = git('merge-base', main, head)
    return dict(
        fork=fork, number=p['number'], title=re.sub(r'^\[claude\]\s*', '', p['title']), branch=branch, base=base,
        head=head[:9], draft=p['draft'], created=p['created_at'][:10], updated=p['updated_at'][:16],
        size=s, touches=risky, ci=ci(FORKS[fork], head, branch, fork == 'lexbox' and ancestor(STEADY, head)), conflicts=c,
        conflicts_default=conflicts(main, head) if base != DEFAULT_BASE[fork] else c,
        stacked_on=next((n for (f, r), n in heads['branch'].items() if f == fork and r == base), None),
        base_ahead=int(git('rev-list', '--count', f'{head}..{baseref}')),
        behind_default=int(git('rev-list', '--count', f'{dev_mb}..{main}')),
        contains=sorted({n for x in merged for n in heads['sha'].get((fork, x), [])} - {p['number']}),
        merge_commits=int(git('rev-list', '--count', '--merges', head, f'^{main}')),
        has_fork_files=git('cat-file', '-e', head + ':FORK.md', ok=(0, 1, 128))[0] == 0 if fork == 'lexbox' else False,
        conflicts_next=conflicts(NEXT, head) if fork == 'lexbox' and not ancestor(head, NEXT) else [],
        in_combined=ancestor(head, COMBINED), in_next=ancestor(head, NEXT),
        missing_from_combined=int(git('rev-list', '--count', '--no-merges', head, f'^{COMBINED}', f'^{main}')),
        missing_from_next=int(git('rev-list', '--count', '--no-merges', head, f'^{NEXT}', f'^{main}')),
        review=record(p['body'], head))


def ci_text(c):
    last = c.get('last_run')
    if not last:
        return c['state']
    return f"none; {last['conclusion']} at {last['at']}, {last['commits_since']} commits ago"


def table(prs, combined):
    def rec(r):
        yes = [x['review'].replace('/code-review', 'code').replace('In the combined branch', 'combined')
               .replace('Risk agent', 'risk') for x in r['rows'] if x['yes']]
        return ', '.join(y[:28] for y in yes) or 'none'
    cell = lambda t: str(t or '').replace('|', '\\|').replace('\n', ' ')
    out = ['# Open pull requests on both forks', '',
           f'Made by `collect.py`. {len(prs)} open. #149 was at {combined[:9]}. L is the lexbox fork, H the Harmony '
           'fork. GitHub can\'t sort this table; any spreadsheet can, after pasting it. All details, such as each row '
           'of the review records, are in `pull-requests.json`.', '',
           '- **Size**: files and changed lines against its base, without generated files, translations, fixtures and '
           'the copy of Harmony.',
           '- **CI**: at its head. "none" means that no workflow ran on that commit, mostly because its base isn\'t '
           '`develop`; the last run on its branch follows, if there was one.',
           '- **In #149**: yes, "next" (only in the next batch), or how many of its commits are missing.',
           '- **Size** counts what was merged into a branch from another one, too, if its base lacks it.',
           '- **Wave**: see `waves.md`. "old" is from before this run, "never" is an experiment.',
           '- **Needs**: what must be merged or released before it, or with it.',
           '- **Reviews**: the rows of its record that say something other than no.', '',
           '| PR | Wave | What it is | Branch → base | Head | Draft | Size | CI | Conflicts with base | Reviews | '
           'More review | Changed since | In #149 | Needs | Replaced by |',
           '| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |']
    for p in prs:
        s = p['size']
        inn = 'yes' if p['in_combined'] else 'yes, as a copy' if p.get('copied') else 'next' if p['in_next'] else f'{p["missing_from_combined"]} missing'
        ch = p['review']['changed'] or ''
        out.append('| ' + ' | '.join(map(cell, [
            ('L' if p['fork'] == 'lexbox' else 'H') + str(p['number']), p.get('wave', '?'), p['what'],
            f'`{p["branch"].replace("claude/", "")}` → `{p["base"].replace("claude/", "")}`', p['head'],
            'yes' if p['draft'] else 'no', f'{s["files"]} / {s["lines"]}', ci_text(p['ci']),
            len(p['conflicts']) or '', rec(p['review']), p['review'].get('level') or '',
            'nothing' if re.match(r'(nothing|no)\b', ch.lower()) else (ch[:90] + ('…' if len(ch) > 90 else '')), inn,
            p.get('needs', ''), p.get('replaced_by', '')])) + ' |')
    return '\n'.join(out) + '\n'


def main():
    fetch()
    prs = [(f, p) for f, r in FORKS.items() for p in pages(f'repos/{r}/pulls?state=open')]
    heads = dict(branch={(f, p['head']['ref']): p['number'] for f, p in prs}, sha={})
    for f, p in prs:
        heads['sha'].setdefault((f, p['head']['sha']), []).append(p['number'])
    with ThreadPoolExecutor(6) as ex:
        out = list(ex.map(lambda x: one(*x, heads), prs))
    path = os.path.join(HERE, 'curated.json')
    curated = json.load(open(path)) if os.path.exists(path) else {}
    missing = []
    for p in out:
        key = ('L' if p['fork'] == 'lexbox' else 'H') + str(p['number'])
        c = curated.get(key)
        if not c:
            missing.append(key)
        p.update(c or {})
        p.setdefault('what', p['title'])
    out.sort(key=lambda p: (p['fork'] != 'harmony', p['number']))
    combined = git('rev-parse', COMBINED)
    data = dict(combined=combined[:9], next=args.next, next_head=git('rev-parse', NEXT)[:9],
                default={f: git('rev-parse', f'refs/{f}/{b}')[:9] for f, b in DEFAULT_BASE.items()}, pull_requests=out)
    json.dump(data, open(os.path.join(HERE, 'pull-requests.json'), 'w'), indent=1, ensure_ascii=False)
    open(os.path.join(HERE, 'pull-requests.md'), 'w').write(table(out, combined))
    print(len(out), 'pull requests. Not in curated.json:', ' '.join(missing) or 'none')


if __name__ == '__main__':
    main()
