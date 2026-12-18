"""Authoritative rules and storage for online Go. Calls run in the authenticated chat transaction."""
import json

SCHEMA = '''
CREATE TABLE IF NOT EXISTS go_matches(
    id INTEGER PRIMARY KEY, black TEXT NOT NULL, white TEXT NOT NULL, size INTEGER NOT NULL,
    state TEXT NOT NULL, position TEXT NOT NULL, created INT NOT NULL, rev INT NOT NULL
);
CREATE INDEX IF NOT EXISTS go_black ON go_matches(black,id);
CREATE INDEX IF NOT EXISTS go_white ON go_matches(white,id);
CREATE TABLE IF NOT EXISTS go_positions(match_id INTEGER, board TEXT, PRIMARY KEY(match_id,board)) WITHOUT ROWID;
'''

BLACK, WHITE = 1, 2
KOMI = 7.5
ACTIVE = ('playing', 'counting')


class GoError(Exception):
    def __init__(self, message, status=400):
        super().__init__(message)
        self.status = status


def neighbors(size, point):
    x, y = point % size, point // size
    if x > 0: yield point - 1
    if x + 1 < size: yield point + 1
    if y > 0: yield point - size
    if y + 1 < size: yield point + size


def group_at(board, size, start):
    """Collect a connected group and the colors (including empty points) touching it."""
    color = board[start]
    group, queue, borders = {start}, [start], set()
    for p in queue:
        for q in neighbors(size, p):
            if board[q] != color:
                borders.add(board[q])
            elif q not in group:
                group.add(q)
                queue.append(q)
    return group, borders


def play(board, size, point, color):
    if board[point]: raise GoError('这个交叉点已有棋子。')
    board[point] = color
    captured = 0
    checked = set()
    for adjacent in neighbors(size, point):
        if board[adjacent] != 3 - color or adjacent in checked:
            continue
        group, borders = group_at(board, size, adjacent)
        checked.update(group)
        if 0 not in borders:
            for prisoner in group: board[prisoner] = 0
            captured += len(group)
    if 0 not in group_at(board, size, point)[1]:
        raise GoError('落子后无气且不能提子，请换一点。')
    return captured


def area_score(board, size, dead):
    board = board.copy()
    for point in dead: board[point] = 0
    territory = [0] * len(board)
    seen = set()
    for p, stone in enumerate(board):
        if stone or p in seen: continue
        region, borders = group_at(board, size, p)
        seen.update(region)
        if len(borders) == 1:
            owner = next(iter(borders))
            for q in region: territory[q] = owner
    black, white = board.count(BLACK), board.count(WHITE)
    black_territory, white_territory = territory.count(BLACK), territory.count(WHITE)
    winner = BLACK if black + black_territory > white + white_territory + KOMI else WHITE
    return dict(black_stones=black, white_stones=white, black_territory=black_territory,
                white_territory=white_territory, territory=territory, komi=KOMI, winner=winner)


def latest(c, me, now):
    c.execute("UPDATE go_matches SET state='expired',rev=rev+1 WHERE state='invite' AND created<? AND (black=? OR white=?)",
              (now - 300, me, me))
    fields = ('id', 'black', 'white', 'size', 'state', 'position', 'rev')
    row = c.execute('SELECT '+','.join(fields)+' FROM go_matches WHERE black=? OR white=? ORDER BY id DESC LIMIT 1', (me, me)).fetchone()
    return dict(zip(fields, row)) if row else None


def snapshot(game):
    if game is None: return None
    result = dict(game)
    pos = json.loads(result.pop('position'))
    pos['board'] = [int(stone) for stone in pos['board']]
    result.update(pos)
    if result['state'] in ('counting', 'scored'):
        result['score'] = area_score(pos['board'], result['size'], pos['dead'])
    return result


def latest_snapshot(c, me, now):
    return snapshot(latest(c, me, now))


def invite(c, d, me, now, game):
    peer, size = d.get('peer'), d.get('size')
    if not isinstance(peer, str) or peer == me or not 2 <= len(peer) <= 24:
        raise GoError('请选择要邀请的好友。')
    if type(size) is not int or size not in (9, 13, 19):
        raise GoError('请选择 9、13 或 19 路棋盘。')
    if not c.execute('SELECT 1 FROM links WHERE a=? AND b=? AND accepted=1', sorted((me, peer))).fetchone():
        raise GoError('只能邀请已添加的好友。', 403)
    if not c.execute('SELECT 1 FROM sessions WHERE name=? AND seen>? AND expires>?', (peer, now - 25, now)).fetchone():
        raise GoError('好友当前不在线。')
    if any(g and g['state'] in ('invite',) + ACTIVE for g in (game, latest(c, peer, now))):
        raise GoError('有一方正在进行围棋对局或等待邀请。', 409)
    board = '0' * (size * size)
    position = dict(board=board, turn=BLACK, passes=0, last_point=-1, black_captures=0, white_captures=0,
                    dead=[], black_confirmed=False, white_confirmed=False)
    match_id = c.execute("INSERT INTO go_matches(black,white,size,state,position,created,rev) VALUES(?,?,?,'invite',?,?,1)",
                         (me, peer, size, json.dumps(position), now)).lastrowid
    c.execute('INSERT INTO go_positions VALUES(?,?)', (match_id, board))


def clear_marks(pos):
    pos.update(dead=[], black_confirmed=False, white_confirmed=False)


def checked_point(d, size):
    point = d.get('pos')
    if type(point) is not int or not 0 <= point < size * size:
        raise GoError('落点无效。')
    return point


def update_match(c, op, d, me, game):
    if not game or type(d.get('id')) is not int or d['id'] != game['id']:
        raise GoError('对局已变更，请查看最新棋局。', 409)
    if type(d.get('rev')) is not int or d['rev'] != game['rev']:
        raise GoError('棋局已更新，请同步后重试。', 409)
    state, size, match_id = game['state'], game['size'], game['id']
    pos = json.loads(game['position'])
    player = BLACK if me == game['black'] else WHITE
    side = 'black' if player == BLACK else 'white'

    if state == 'invite' and player == WHITE and op in ('accept', 'decline'):
        state = 'playing' if op == 'accept' else 'declined'
    elif state == 'invite' and player == BLACK and op == 'leave':
        state = 'cancelled'
    elif state in ACTIVE and op == 'leave':
        state = side + '_resigned'
        clear_marks(pos)
    elif state == 'playing' and op in ('move', 'pass'):
        if player != pos['turn']:
            raise GoError('还没轮到你。', 403)
        if op == 'move':
            point = checked_point(d, size)
            board = [int(stone) for stone in pos['board']]
            captured = play(board, size, point, player)
            board_key = ''.join(map(str, board))
            # Position superko: only a real move may add a board position. Passes are exempt.
            if not c.execute('INSERT OR IGNORE INTO go_positions VALUES(?,?)', (match_id, board_key)).rowcount:
                raise GoError('这步会重复本局棋形，请先在别处落子。')
            pos[side+'_captures'] += captured
            pos.update(board=board_key, last_point=point, passes=0)
        else:
            pos['passes'] += 1
            pos['last_point'] = -1
            if pos['passes'] == 2: state = 'counting'
        pos['turn'] = 3 - player
    elif state == 'counting' and op == 'mark':
        point = checked_point(d, size)
        board = [int(stone) for stone in pos['board']]
        if not board[point]: raise GoError('请选择要标记的棋块，空点无需标记。')
        group, _ = group_at(board, size, point)
        # A change to the dead stones invalidates both players' approvals.
        pos.update(dead=sorted(set(pos['dead']) ^ group), black_confirmed=False, white_confirmed=False)
    elif state == 'counting' and op == 'confirm':
        if pos[side+'_confirmed']: raise GoError('你已确认，正在等待对方。', 409)
        pos[side+'_confirmed'] = True
        if pos['black_confirmed'] and pos['white_confirmed']: state = 'scored'
    elif state == 'counting' and op == 'resume':
        state = 'playing'
        pos['passes'] = 0
        clear_marks(pos)
    else:
        raise GoError('当前不能执行此操作。', 409)
    c.execute('UPDATE go_matches SET state=?,position=?,rev=rev+1 WHERE id=?', (state, json.dumps(pos), match_id))


def action(c, op, d, me, now):
    if not isinstance(d, dict): raise GoError('请求格式错误。')
    game = latest(c, me, now)
    if op == 'invite': invite(c, d, me, now, game)
    else: update_match(c, op, d, me, game)
    return dict(go_supported=True, go=latest_snapshot(c, me, now))
