"""Run from the repository root: python -m unittest Server.test_go_game"""
import http.client
import json
import sqlite3
import tempfile
import threading
import time
import unittest
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from pathlib import Path

from Server import chat_server


class OnlineGoTest(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.db = Path(folder.name) / 'test.sqlite3'
        chat_server.init(self.db)
        server = chat_server.ThreadingHTTPServer(('127.0.0.1', 0), chat_server.Handler)
        server.db = self.db
        self.addCleanup(server.server_close)
        threading.Thread(target=server.serve_forever, kwargs={'poll_interval': .02}, daemon=True).start()
        self.addCleanup(server.shutdown)
        self.port = server.server_port
        self.tokens = {}
        for name in ('black', 'white', 'third'):
            self.tokens[name] = self.call(None, 'register', name=name, password='test-go-password')['token']
        self.call('black', 'request', peer='white')
        self.call('white', 'accept', peer='black')

    def request(self, me, op, data):
        headers = {'Content-Type': 'application/json'}
        if me: headers['Authorization'] = 'Bearer '+self.tokens[me]
        with closing(http.client.HTTPConnection('127.0.0.1', self.port, timeout=5)) as conn:
            conn.request('POST', '/'+op, json.dumps(data), headers)
            response = conn.getresponse()
            return response.status, json.loads(response.read())

    def call(self, me, op, expected=200, **data):
        status, result = self.request(me, op, data)
        self.assertEqual(status, expected, result)
        return result

    def sync(self, name):
        return self.call(name, 'sync', go=True)['go']

    def action(self, me, op, game, expected=200, **data):
        reply = self.call(me, 'go_'+op, expected, id=game['id'], rev=game['rev'], **data)
        return reply['go'] if expected == 200 else reply['error']

    def playing(self, size=9):
        invite = self.call('black', 'go_invite', peer='white', size=size)['go']
        return self.action('white', 'accept', invite)

    def moves(self, game, *points):
        for x, y in points:
            game = self.action(('black','white')[game['turn']-1], 'move', game, pos=y*game['size']+x)
        return game

    def test_invite_controls_and_both_games_sync(self):
        self.call(None, 'go_invite', 401, peer='white', size=13)
        self.call('black', 'go_invite', 403, peer='third', size=13)
        self.call('black', 'go_invite', 400, peer='white', size=15)
        self.call('black', 'go_invite', 400, peer='black', size=13)
        game = self.call('black', 'go_invite', peer='white', size=13)['go']
        self.assertEqual((game['state'], len(game['board'])), ('invite', 169))
        self.assertEqual(self.sync('white'), game)
        self.assertIsNone(self.sync('third'))
        self.action('third', 'accept', game, 409)
        self.action('black', 'accept', game, 409)
        self.call('white', 'go_invite', 409, peer='black', size=9)
        gomoku = self.call('black', 'game_invite', peer='white')['game']
        old_client = self.call('white', 'sync')
        self.assertNotIn('go', old_client)
        self.assertEqual(old_client['game'], gomoku)
        self.assertEqual(self.action('white', 'accept', game)['turn'], 1)

    def test_turn_auth_and_concurrent_requests(self):
        game = self.playing(19)
        self.action('white', 'move', game, 403, pos=0, turn=1, player='black')
        self.action('white', 'pass', game, 403)
        self.action('black', 'move', game, 400, pos=True)
        self.action('black', 'move', game, 400, pos=361)
        def move(point):
            return self.request('black', 'go_move', dict(id=game['id'], rev=game['rev'], pos=point))
        with ThreadPoolExecutor(max_workers=2) as pool:
            results = list(pool.map(move, (0, 360)))
        self.assertEqual(sorted(status for status, _ in results), [200, 409])
        current = self.sync('white')
        self.assertEqual(current['board'].count(1), 1)
        self.assertEqual(current['turn'], 2)
        self.action('black', 'move', current, 403, pos=1)
        self.action('black', 'pass', current, 403)
        self.action('white', 'move', game, 409, pos=1)
        self.action('white', 'move', current, 400, pos=current['last_point'])
        self.assertEqual(self.sync('black'), current)
        current = self.action('white', 'move', current, pos=1)
        self.assertEqual(self.sync('black')['board'], current['board'])

    def test_capture_and_suicide(self):
        game = self.moves(self.playing(), (1,0),(0,0),(0,1))
        self.assertEqual((game['board'][0], game['black_captures']), (0, 1))
        self.assertIn('无气', self.action('white', 'move', game, 400, pos=0))
        self.assertEqual(self.sync('black'), game)

    def test_ko_uses_position_history(self):
        game = self.moves(self.playing(), (0,2),(0,1),(2,2),(2,1),(1,3),(1,0),(8,8),(1,2),(1,1))
        self.assertEqual(game['black_captures'], 1)
        self.assertIn('重复', self.action('white', 'move', game, 400, pos=19))
        # Reinitializing the service must preserve the board and repetition history.
        chat_server.init(self.db)
        self.assertEqual(self.sync('white'), game)
        self.assertIn('重复', self.action('white', 'move', game, 400, pos=19))
        game = self.moves(game, (7,8),(8,7),(1,2))
        self.assertEqual((game['board'][10], game['white_captures']), (0, 1))

    def test_pass_score_and_confirmations_require_both_accounts(self):
        game = self.moves(self.playing(), (1,0),(7,8),(0,1),(8,7))
        game = self.action('black', 'pass', game)
        self.assertEqual((game['state'], game['turn'], game['passes']), ('playing', 2, 1))
        self.action('black', 'pass', game, 403)
        game = self.action('white', 'pass', game)
        self.assertEqual(game['state'], 'counting')
        score = game['score']
        self.assertEqual((score['black_stones'], score['white_stones'], score['komi']), (2, 2, 7.5))
        self.assertEqual((score['territory'][0], score['territory'][80], score['territory'][40]), (1, 2, 0))
        game = self.action('black', 'confirm', game)
        self.assertEqual(game['state'], 'counting')
        self.action('black', 'confirm', game, 409)
        previous = game
        game = self.action('white', 'mark', game, pos=1)
        self.assertFalse(game['black_confirmed'] or game['white_confirmed'])
        self.assertEqual(game['score']['black_stones'], 1)
        self.action('white', 'confirm', previous, 409)
        game = self.action('white', 'confirm', game)
        game = self.action('black', 'confirm', game)
        self.assertEqual((game['state'], game['score']['winner']), ('scored', 2))
        self.assertEqual(self.sync('white'), game)
        self.action('white', 'resume', game, 409)

    def test_resume_and_resign(self):
        game = self.moves(self.playing(), (0,0),(8,8),(1,0))
        game = self.action('white', 'pass', game)
        game = self.action('black', 'pass', game)
        self.action('black', 'mark', game, 400, pos=40)
        game = self.action('black', 'mark', game, pos=0)
        self.assertEqual(game['dead'], [0, 1])
        game = self.action('black', 'confirm', game)
        game = self.action('white', 'resume', game)
        self.assertEqual((game['state'], game['turn'], game['passes'], game['dead']), ('playing', 2, 0, []))
        self.assertFalse(game['black_confirmed'] or game['white_confirmed'])
        game = self.action('white', 'pass', game)
        game = self.moves(game, (2,0))
        self.assertEqual(game['passes'], 0)
        game = self.action('white', 'leave', game)
        self.assertEqual(self.sync('black')['state'], 'white_resigned')
        self.action('black', 'move', game, 409, pos=40)

    def test_invitation_decline_cancel_expiration_and_offline(self):
        with closing(sqlite3.connect(self.db)) as conn, conn:
            conn.execute('UPDATE sessions SET seen=0 WHERE name=?', ('white',))
        self.call('black', 'go_invite', 400, peer='white', size=9)
        self.assertIsNone(self.sync('white'))
        game = self.call('black', 'go_invite', peer='white', size=9)['go']
        self.assertEqual(self.action('white', 'decline', game)['state'], 'declined')
        game = self.call('black', 'go_invite', peer='white', size=13)['go']
        self.action('white', 'leave', game, 409)
        self.assertEqual(self.action('black', 'leave', game)['state'], 'cancelled')
        game = self.call('black', 'go_invite', peer='white', size=19)['go']
        with closing(sqlite3.connect(self.db)) as conn, conn:
            conn.execute('UPDATE go_matches SET created=? WHERE id=?', (int(time.time())-301, game['id']))
        expired = self.sync('white')
        self.assertEqual(expired['state'], 'expired')
        self.action('white', 'accept', game, 409)


if __name__ == '__main__':
    unittest.main()
