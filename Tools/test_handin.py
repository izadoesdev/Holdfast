import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

TOOL = Path(__file__).with_name('handin.py')


class HandIn(unittest.TestCase):
    """Runs the real command in a real repository with one worktree per owner."""

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.lead = self.root / 'lead'
        self.git(self.root, 'init', '-q', '-b', 'next', 'lead')
        self.git(self.lead, 'config', 'user.name', 'Test')
        self.git(self.lead, 'config', 'user.email', 'test@example.invalid')
        self.commit(self.lead, 'shared', 'start\n')
        self.run_tool(self.lead, 'target', 'next')

    def git(self, at, *args):
        return subprocess.run(['git', *args], cwd=at, check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, at, file, text):
        (at / file).write_text(text)
        self.git(at, 'add', file)
        self.git(at, 'commit', '-qm', f'{file} changed')

    def owner(self, name):
        self.git(self.lead, 'worktree', 'add', '-q', '-b', name, self.root / name, 'next')
        return self.root / name

    def run_tool(self, at, *args, fails=False):
        done = subprocess.run([sys.executable, TOOL, *args], cwd=at, capture_output=True, text=True)
        self.assertEqual(done.returncode != 0, fails, done.stdout + done.stderr)
        return done.stdout + done.stderr

    def test_a_hand_in_shows_everywhere_and_leaves_when_merged(self):
        sound = self.owner('sound')
        self.commit(sound, 'sound', 'loud\n')
        self.run_tool(sound, 'ready', 'sound', '-m', 'Suite passed; not heard in Unity')
        self.assertIn('not heard in Unity', self.run_tool(self.lead))
        self.git(self.lead, 'merge', '-q', '--no-edit', 'sound')
        self.assertIn('nothing is waiting', self.run_tool(sound))

    def test_hand_ins_that_clash_with_each_other_are_named(self):
        for name in ('one', 'two', 'three'):
            at = self.owner(name)
            self.commit(at, 'other' if name == 'three' else 'shared', f'{name}\n')
            self.run_tool(at, 'ready', name, '-m', 'tested')
        text = self.run_tool(self.lead)
        self.assertRegex(text, r'conflict .*earlier hand-in above: shared')
        self.assertIn('2 of 3 merge together cleanly', text)

    def test_unfinished_or_outdated_work_is_refused_until_repaired(self):
        late = self.owner('late')
        self.commit(late, 'shared', 'mine\n')
        (late / 'shared').write_text('not committed\n')
        self.assertIn('Commit your changes', self.run_tool(late, 'ready', 'late', '-m', 'x', fails=True))
        (late / 'shared').write_text('mine\n')
        self.commit(self.lead, 'shared', 'theirs\n')
        self.assertIn('shared', self.run_tool(late, 'ready', 'late', '-m', 'x', fails=True))
        self.assertIn('shared changed', self.run_tool(late, 'news'))
        self.git(late, 'merge', '-q', '-X', 'ours', '--no-edit', 'next')
        self.run_tool(late, 'ready', 'late', '-m', 'x')

    def test_the_owner_sees_the_reason_and_can_hand_in_again(self):
        sound = self.owner('sound')
        self.commit(sound, 'sound', 'loud\n')
        self.run_tool(sound, 'ready', 'sound', '-m', 'first')
        self.run_tool(self.lead, 'return', 'sound', '-m', 'too loud')
        self.assertIn('too loud', self.run_tool(sound, 'news'))
        self.commit(sound, 'sound', 'soft\n')
        self.run_tool(sound, 'ready', 'sound', '-m', 'second')
        text = self.run_tool(self.lead)
        self.assertIn('second', text)
        self.assertNotIn('too loud', text)

    def test_every_owner_sees_when_the_next_copy_is_cut(self):
        sound = self.owner('sound')
        self.commit(sound, 'sound', 'loud\n')
        self.run_tool(self.lead, 'cut', '22:30, from whatever is in')
        for args in (['ready', 'sound', '-m', 'tested'], ['news'], []):
            self.assertIn('next copy: 22:30, from whatever is in', self.run_tool(sound, *args))
        self.run_tool(self.lead, 'cut', 'tomorrow 12:00')
        text = self.run_tool(sound)
        self.assertIn('tomorrow 12:00', text)
        self.assertNotIn('22:30', text)


if __name__ == '__main__':
    unittest.main()
