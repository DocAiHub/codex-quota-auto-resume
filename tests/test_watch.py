"""Offline checks using a disposable database and synthetic events only."""
import datetime as dt
import json
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest
from unittest.mock import patch
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
import watch


class WatchTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.tid = str(uuid.uuid4())
        self.db = self.root / 'state_1.sqlite'
        self.path = self.root / 'sessions' / (self.tid + '.jsonl')
        self.path.parent.mkdir()
        self.path.touch()
        self.cli = self.root / 'mock.exe'
        self.cli.touch()
        self.now = dt.datetime(2030, 1, 15, 9, 0).timestamp()
        self.stamp = dt.datetime.fromtimestamp(self.now, dt.timezone.utc).isoformat()
        for obj, key, value in [
            (watch, 'home', self.root), (watch, 'state', self.root / 'watch.json'),
            (watch, 'cli', self.cli), (watch.time, 'time', lambda: self.now)
        ]:
            ctx = patch.object(obj, key, value)
            ctx.start()
            self.addCleanup(ctx.stop)
        ctx = patch.object(watch.subprocess, 'Popen')
        self.spawn = ctx.start()
        self.addCleanup(ctx.stop)
        con = sqlite3.connect(self.db)
        self.addCleanup(con.close)
        self.con = con
        con.execute('CREATE TABLE threads(id,rollout_path,cwd,source,creator_account_id,'
                    'sandbox_policy,archived,name,title)')
        con.execute('INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?)',
                    (self.tid, str(self.path), str(self.root), 'vscode', None,
                     json.dumps({'type': 'read-only'}), 0, 'sample', 'sample'))
        con.commit()
        self.event('task_started')

    def event(self, kind, turn='first', **fields):
        payload = dict(type=kind, turn_id=turn, **fields)
        record = dict(type='event_msg', timestamp=self.stamp, payload=payload)
        with self.path.open('a', encoding='utf8') as stream:
            stream.write(json.dumps(record, separators=(',', ':')) + '\n')

    def limit(self, message='try again at 10:00 AM'):
        self.event('task_complete', error=dict(
            codex_error_info='usage_limit_exceeded', message=message))

    def test_cancel_and_query(self):
        watch.toggle('sample')
        self.assertEqual(watch.panel('sample'), 'armed|0|0|0')
        watch.toggle('sample', inspect=True)
        self.assertIn(self.tid, watch.read())
        watch.toggle('sample')
        self.limit()
        self.now += 7200
        watch.check()
        self.assertEqual(watch.read(), {})
        self.spawn.assert_not_called()

    def test_one_dispatch_after_buffer(self):
        watch.toggle('sample')
        self.limit()
        watch.check()
        self.assertEqual(watch.read()[self.tid]['due'], self.now + 3720)
        self.assertTrue(watch.panel('sample').startswith('wait|'))
        self.now += 3719
        watch.check()
        self.spawn.assert_not_called()
        self.now += 1
        watch.check()
        watch.check()
        self.spawn.assert_called_once()
        args = self.spawn.call_args.args[0]
        self.assertEqual(args[1:-1], ['exec', '-s', 'read-only', 'resume',
                                     '--skip-git-repo-check', self.tid])
        self.assertEqual(self.spawn.call_args.kwargs['cwd'], str(self.root))
        self.event('task_started', 'second')
        watch.check()
        self.assertEqual(watch.read(), {})

    def test_already_limited_and_cross_day(self):
        self.limit('try again at Jan 17th, 2030 2:09 PM')
        watch.toggle('sample')
        self.assertEqual(watch.read()[self.tid]['due'],
                         dt.datetime(2030, 1, 17, 14, 11).timestamp())
        self.assertEqual(watch.reset_time('try again at 1:00 AM', self.stamp, []),
                         dt.datetime(2030, 1, 16, 1, 2).timestamp())

    def test_metadata_fallback(self):
        self.event('token_count', rate_limits=dict(limit_id='codex',
                   primary=dict(used_percent=100, resets_at=self.now + 900)))
        self.limit('unknown')
        watch.toggle('sample')
        self.assertEqual(watch.read()[self.tid]['due'], self.now + 1020)

    def test_unknown_reset(self):
        self.limit('unknown')
        watch.toggle('sample')
        self.assertEqual(watch.read(), {})

    def test_normal_completion_or_abort(self):
        for kind in ['task_complete', 'turn_aborted']:
            self.event('task_started')
            watch.toggle('sample')
            self.event(kind)
            watch.check()
            self.assertEqual(watch.read(), {})
        self.spawn.assert_not_called()

    def test_manual_takeover(self):
        self.limit()
        watch.toggle('sample')
        self.event('task_started', 'second')
        self.now += 7200
        watch.check()
        self.assertEqual(watch.read(), {})
        self.spawn.assert_not_called()

    def test_ambiguous_title(self):
        self.con.execute('INSERT INTO threads SELECT * FROM threads')
        self.con.commit()
        with self.assertRaises(ValueError):
            watch.toggle('sample')

    def test_changed_directory(self):
        self.limit()
        watch.toggle('sample')
        self.con.execute('UPDATE threads SET cwd=?', (str(self.path.parent),))
        self.con.commit()
        self.now += 7200
        watch.check()
        self.spawn.assert_not_called()
        self.assertEqual(watch.read(), {})

    def test_expiration(self):
        watch.toggle('sample')
        self.now += 11 * 86400
        watch.check()
        self.assertEqual(watch.read(), {})

    def test_missing_cli(self):
        self.cli.unlink()
        watch.toggle('sample')
        self.assertEqual(watch.read(), {})

    def test_failed_spawn_is_not_retried(self):
        self.limit()
        watch.toggle('sample')
        self.spawn.side_effect = OSError('simulation')
        self.now += 7200
        watch.check()
        watch.check()
        self.spawn.assert_called_once()
        self.assertEqual(watch.read(), {})


if __name__ == '__main__':
    unittest.main()
