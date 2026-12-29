#!/usr/bin/env python3
"""The hand-in board: what is ready to merge, what is in, what was sent back.

Every worktree shares one git repository, so the board is kept there and needs no messages.

  handin.py                      the board: every hand-in, and whether they all merge together
  handin.py ready <name> -m "…"  hand in this worktree's HEAD; say what was and wasn't tested
  handin.py news                 what the next version gained since your base, in files you changed
  handin.py return <name> -m "…" lead: send a hand-in back with the reason
  handin.py target <branch>      lead: name the branch that collects the next version
  handin.py cut "22:30 …"        lead: say when the next copy is cut; every command shows it

A hand-in leaves the board by itself once the target contains it. Hand in again under the same name to replace it.
"""
import argparse
import subprocess
import sys

READY, TARGET, CUT = 'refs/handin/ready/', 'refs/handin/target', 'refs/handin/cut'


def git(*args, stdin=None, codes=(0,)):
    done = subprocess.run(['git', *args], input=stdin, capture_output=True, text=True)
    if done.returncode not in codes:
        sys.exit(done.stderr.strip() or f'git {args[0]} failed')
    return done


def out(*args, **kw):
    return git(*args, **kw).stdout.strip()


def target():
    ref = git('symbolic-ref', '-q', TARGET, codes=(0, 1)).stdout.strip()
    if not ref:
        sys.exit('No target yet. The lead sets it: handin.py target <branch>')
    return ref


def merge(ours, theirs):
    """Merge two commits without a checkout: (merged commit, []) or (None, conflicting files)."""
    done = git('merge-tree', '--write-tree', '--name-only', '--no-messages', ours, theirs, codes=(0, 1))
    tree, *files = done.stdout.split('\n')
    if done.returncode:
        return None, [f for f in files if f]
    return out('commit-tree', tree, '-p', ours, '-p', theirs, '-m', 'hand-in trial'), []


def inside(commit, branch):
    return git('merge-base', '--is-ancestor', commit, branch, codes=(0, 1)).returncode == 0


def adds_nothing(commit, branch):
    """Work that arrived by cherry-pick, or before the branch was rewritten: another commit, but no change left."""
    joined = merge(branch, commit)[0]
    return joined and out('rev-parse', f'{joined}^{{tree}}') == out('rev-parse', f'{branch}^{{tree}}')


def write(ref, commit, text):
    """An annotated tag holds the commit, who wrote it, when, and the text."""
    who, name = out('var', 'GIT_COMMITTER_IDENT'), ref.rpartition('/')[2]
    tag = out('mktag', stdin=f'object {commit}\ntype commit\ntag {name}\ntagger {who}\n\n{text.strip()}\n')
    git('update-ref', '--create-reflog', ref, tag)


def show_cut():
    text = out('for-each-ref', '--format=%(contents)', CUT)
    if text:
        print(f'next copy: {text}')


def entries():
    form = '%(refname)%00%(*objectname)%00%(taggerdate:relative)%00%(contents)%01'
    for record in out('for-each-ref', '--sort=taggerdate', f'--format={form}', READY).split('\x01'):
        if record.strip():
            ref, commit, age, text = record.strip().split('\0')
            state, _, note = text.strip().partition('\n')
            yield ref[len(READY):], commit, age, state, note.strip()


def board(_):
    ref = target()
    head = trial = out('rev-parse', ref)
    print(f'next version: {ref.removeprefix("refs/heads/")} at {out("log", "-1", "--format=%h, %cr", ref)}')
    show_cut()
    ready = joined = 0
    for name, commit, age, state, note in entries():
        if inside(commit, head) or adds_nothing(commit, head):
            continue
        short = commit[:9]
        if state == 'returned':
            print(f'  sent back  {name} {short}, {age}: {note}')
            continue
        ready += 1
        result, files = merge(trial, commit)
        if result:
            trial, joined = result, joined + 1
            print(f'  ready      {name} {short}, {age}: {note}')
        else:
            cause = 'with the next version' if merge(head, commit)[0] is None else 'with an earlier hand-in above'
            print(f'  conflict   {name} {short}, {age}, {cause}: {", ".join(files)}')
    print(f'{joined} of {ready} merge together cleanly' if ready else 'nothing is waiting')


def hand_in(args):
    if out('status', '--porcelain', '--untracked-files=no'):
        sys.exit('Commit your changes first: tracked files differ from HEAD.')
    git('check-ref-format', READY + args.name)
    commit, ref = out('rev-parse', 'HEAD'), target()
    if inside(commit, ref):
        sys.exit('The next version already contains this commit.')
    files = merge(ref, commit)[1]
    if files:
        sys.exit(f'Merge {ref.removeprefix("refs/heads/")} into your branch first. It conflicts in: {", ".join(files)}')
    write(READY + args.name, commit, f'ready\n{args.message.strip()}')
    print(f'{args.name} {commit[:9]} is on the board. No message needed.')
    show_cut()


def send_back(args):
    commit = next((e[1] for e in entries() if e[0] == args.name), None)
    if not commit:
        sys.exit(f'No hand-in is called {args.name}.')
    write(READY + args.name, commit, f'returned\n{args.message.strip()}')
    print(f'{args.name} is marked as sent back.')


def news(_):
    ref = target()
    base = out('merge-base', 'HEAD', ref)
    mine = [f for f in out('diff', '--name-only', '-z', base).split('\0') if f]
    behind = out('rev-list', '--count', f'{base}..{ref}')
    log = out('log', '--no-merges', '--format=%h %s', f'{base}..{ref}', '--', *mine) if mine else ''
    print(f'{behind} commits behind; ' + (f'these touch files you changed:\n{log}' if log else 'none touch files you changed'))
    mark = out('rev-parse', 'HEAD')
    for name, commit, age, state, note in entries():
        if state == 'returned' and inside(commit, mark):
            print(f'sent back: {name} {commit[:9]}, {age}: {note}')
    show_cut()


def set_cut(args):
    write(CUT, out('rev-parse', target()), args.when)
    show_cut()


def set_target(args):
    ref = f'refs/heads/{args.branch}'
    git('rev-parse', '--verify', '--quiet', ref)
    git('symbolic-ref', TARGET, ref)
    print(f'The next version collects on {args.branch}.')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.set_defaults(run=board)
    sub = parser.add_subparsers()
    for name, run in (('ready', hand_in), ('return', send_back)):
        cmd = sub.add_parser(name)
        cmd.add_argument('name')
        cmd.add_argument('-m', '--message', required=True)
        cmd.set_defaults(run=run)
    sub.add_parser('news').set_defaults(run=news)
    cmd = sub.add_parser('target')
    cmd.add_argument('branch')
    cmd.set_defaults(run=set_target)
    cmd = sub.add_parser('cut')
    cmd.add_argument('when')
    cmd.set_defaults(run=set_cut)
    args = parser.parse_args()
    args.run(args)


if __name__ == '__main__':
    main()
