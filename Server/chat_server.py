"""秒秒喵聊天服务。默认仅监听本机；共享部署见 CHAT.md。"""
import argparse, base64, hashlib, hmac, json, os, re, secrets, sqlite3, ssl, struct, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from contextlib import closing
if __package__:
    from . import go_game
else:
    import go_game

def init(path):
    with closing(sqlite3.connect(path)) as c, c:
        c.executescript('''PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS users(name TEXT PRIMARY KEY,salt BLOB,hash BLOB);
        CREATE TABLE IF NOT EXISTS profiles(name TEXT PRIMARY KEY,nick TEXT,bio TEXT,avatar INTEGER);
        CREATE TABLE IF NOT EXISTS portraits(name TEXT PRIMARY KEY,revision TEXT NOT NULL,picture TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS sessions(key BLOB PRIMARY KEY,name TEXT,expires INT,seen INT);
        CREATE TABLE IF NOT EXISTS presence(key BLOB PRIMARY KEY,state TEXT NOT NULL);
        CREATE TRIGGER IF NOT EXISTS clear_presence AFTER DELETE ON sessions BEGIN DELETE FROM presence WHERE key=OLD.key; END;
        CREATE TABLE IF NOT EXISTS links(a TEXT,b TEXT,creator TEXT,accepted INT,remark TEXT DEFAULT '',PRIMARY KEY(a,b));
        CREATE TABLE IF NOT EXISTS msgs(id INTEGER PRIMARY KEY,src TEXT,dst TEXT,kind TEXT,body TEXT,ts INT);
        CREATE TABLE IF NOT EXISTS msg_meta(id INTEGER PRIMARY KEY,src TEXT,nonce TEXT,reply_to INTEGER,UNIQUE(src,nonce));
        CREATE TABLE IF NOT EXISTS rooms(peer TEXT PRIMARY KEY,title TEXT,owner TEXT,notice TEXT);
        CREATE TABLE IF NOT EXISTS members(name TEXT,peer TEXT,PRIMARY KEY(name,peer));
        CREATE TABLE IF NOT EXISTS gomoku(id INTEGER PRIMARY KEY,black TEXT,white TEXT,state TEXT,moves TEXT,created INT,rev INT);
        CREATE INDEX IF NOT EXISTS gomoku_black ON gomoku(black,id);
        CREATE INDEX IF NOT EXISTS gomoku_white ON gomoku(white,id);
        CREATE INDEX IF NOT EXISTS recipients ON msgs(dst,id);
        CREATE INDEX IF NOT EXISTS senders ON msgs(src,id);
        CREATE TABLE IF NOT EXISTS attempts(ip TEXT PRIMARY KEY,start INT,count INT);'''+go_game.SCHEMA)
        if 'remark' not in [r[1] for r in c.execute('PRAGMA table_info(links)')]: c.execute("ALTER TABLE links ADD COLUMN remark TEXT DEFAULT ''")

class Error(Exception):
    def __init__(self,msg,status=400): super().__init__(msg); self.status=status

def profile(c,name,include_photo=True):
    row=c.execute('SELECT nick,bio,avatar FROM profiles WHERE name=?',(name,)).fetchone() or (name,'',0)
    result=dict(zip(('nick','bio','avatar'),row)); pic=c.execute('SELECT revision'+(',picture' if include_photo else '')+' FROM portraits WHERE name=?',(name,)).fetchone()
    if pic:
        result['revision']=pic[0]
        if include_photo: result['photo']=pic[1]
    return result

def store_photo(c,name,picture):
    if picture=='': c.execute('DELETE FROM portraits WHERE name=?',(name,))
    elif picture is not None:
        if not isinstance(picture,str) or len(picture)>90000: raise Error('头像过大。')
        raw=base64.b64decode(picture,validate=True)
        if not (raw.startswith(b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR') and raw[16:24]==struct.pack('>II',96,96) and raw.endswith(b'\x00\x00\x00\x00IEND\xaeB`\x82')):raise Error('头像必须为 96×96 PNG。')
        c.execute('INSERT OR REPLACE INTO portraits VALUES(?,?,?)',(name,hashlib.sha256(raw).hexdigest(),picture))

def latest_game(c,me,now):
    c.execute("UPDATE gomoku SET state='expired',rev=rev+1 WHERE state='invite' AND created<? AND (black=? OR white=?)",(now-300,me,me))
    row=c.execute('SELECT id,black,white,state,moves,rev FROM gomoku WHERE black=? OR white=? ORDER BY id DESC LIMIT 1',(me,me)).fetchone()
    if row: return dict(id=row[0],black=row[1],white=row[2],state=row[3],moves=json.loads(row[4]),rev=row[5])

def gomoku_action(c,op,d,me,now):
    g=latest_game(c,me,now)
    if op=='game_invite':
        peer=d.get('peer','');a,b=sorted((me,peer))
        if not c.execute('SELECT 1 FROM links WHERE a=? AND b=? AND accepted=1',(a,b)).fetchone():raise Error('只能邀请已添加的好友。')
        if not c.execute('SELECT 1 FROM sessions WHERE name=? AND seen>? AND expires>?',(peer,now-25,now)).fetchone():raise Error('好友当前不在线。')
        if any(x and x['state'] in ('invite','playing') for x in (g,latest_game(c,peer,now))):raise Error('有一方正在对局或等待邀请。')
        c.execute("INSERT INTO gomoku(black,white,state,moves,created,rev) VALUES(?,?,'invite','[]',?,1)",(me,peer,now))
    else:
        if not g or g['id']!=d.get('id'):raise Error('对局已变更，请刷新。')
        state=g['state'];moves=g['moves']
        if op in ('game_accept','game_decline') and state=='invite' and me==g['white']:state='playing' if op=='game_accept' else 'declined'
        elif op=='game_leave' and state=='invite' and me==g['black']:state='cancelled'
        elif op=='game_leave' and state=='playing':state='black_resigned' if me==g['black'] else 'white_resigned'
        elif op=='game_move' and state=='playing':
            if me!=g[('black','white')[len(moves)%2]]:raise Error('还没轮到你。')
            p=d.get('pos');
            if type(p)!=int or not 0<=p<225 or p in moves or d.get('rev')!=g['rev']:raise Error('落点无效或棋局已更新。')
            stone=len(moves)%2;moves.append(p);own=set(moves[stone::2]);x,y=p%15,p//15
            for dx,dy in ((1,0),(0,1),(1,1),(1,-1)):
                count=1
                for sign in (-1,1):
                    xx,yy=x+dx*sign,y+dy*sign
                    while 0<=xx<15 and 0<=yy<15 and yy*15+xx in own:
                        count+=1;xx+=dx*sign;yy+=dy*sign
                if count>=5:state=('black_won','white_won')[stone];break
            if state=='playing' and len(moves)==225:state='draw'
        else:raise Error('当前不能执行此操作。')
        c.execute('UPDATE gomoku SET state=?,moves=?,rev=rev+1 WHERE id=?',(state,json.dumps(moves),g['id']))
    return dict(game=latest_game(c,me,now))

def action(c, op, d, token, ip):
    now=int(time.time()); key=hashlib.sha256(token.encode()).digest()
    if op in ('login','register'):
        name=d.get('name','').strip(); pw=d.get('password','')
        if not re.fullmatch(r'[\w-]{2,24}',name) or not 6<=len(pw)<=128:
            if op=='login': raise Error('账号或密码不正确。',403)
            raise Error('账号需 2–24 个字母、汉字、数字、下划线或短横线；密码需 6–128 位。')
        c.execute('BEGIN IMMEDIATE'); c.execute('DELETE FROM attempts WHERE start<?',(now-60,)); c.execute('INSERT INTO attempts VALUES(?,?,1) ON CONFLICT(ip) DO UPDATE SET count=count+1',(ip,now)); c.commit()
        if c.execute('SELECT count FROM attempts WHERE ip=?',(ip,)).fetchone()[0]>30: raise Error('尝试过多，请稍后再试。',429)
        rec=c.execute('SELECT salt,hash FROM users WHERE name=?',(name,)).fetchone(); salt=rec[0] if rec else secrets.token_bytes(16); digest=hashlib.pbkdf2_hmac('sha256',pw.encode(),salt,600000)
        if op=='register':
            if not c.execute('INSERT OR IGNORE INTO users VALUES(?,?,?)',(name,salt,digest)).rowcount: raise Error('账号已存在。')
        elif not rec or not hmac.compare_digest(rec[1],digest): raise Error('账号或密码不正确。',403)
        token=secrets.token_urlsafe(32); c.execute('DELETE FROM sessions WHERE expires<=?',(now,)); c.execute('INSERT INTO sessions VALUES(?,?,?,?)',(hashlib.sha256(token.encode()).digest(),name,now+7*86400,now)); return dict(token=token,name=name,profile=profile(c,name),baseline=c.execute('SELECT coalesce(max(id),0) FROM msgs WHERE src=? OR dst=? OR dst IN (SELECT peer FROM members WHERE name=?)',(name,name,name)).fetchone()[0])
    c.execute('BEGIN IMMEDIATE'); rec=c.execute('SELECT name FROM sessions WHERE key=? AND expires>?',(key,now)).fetchone()
    if not rec: raise Error('登录已过期，请重新登录。',401)
    me=rec[0]; c.execute('UPDATE sessions SET seen=? WHERE key=?',(now,key))
    if op=='logout': c.execute('DELETE FROM sessions WHERE key=?',(key,)); return {}
    if op.startswith('game_'): return gomoku_action(c,op,d,me,now)
    if op.startswith('go_'): return go_game.action(c,op[3:],d,me,now)
    if op=='room_members':
        peer=d.get('peer','')
        if not c.execute('SELECT 1 FROM members WHERE peer=? AND name=?',(peer,me)).fetchone():raise Error('只有群成员可以查看成员资料。',403)
        people=[]
        for (name,) in c.execute('SELECT name FROM members WHERE peer=?',(peer,)):
            link=c.execute('SELECT accepted,creator FROM links WHERE a=? AND b=?',sorted((me,name))).fetchone()
            relation='self' if me==name else 'none' if not link else 'friend' if link[0] else 'pending' if link[1]==me else 'incoming'
            people.append(dict(name=name,relation=relation,**profile(c,name)))
        return dict(friends=people)
    if op in ('room_create','room_edit'):
        title=d.get('title','').strip(); notice=d.get('notice','').strip()
        if not 1<=len(title)<=32 or len(notice)>240: raise Error('群名需 1–32 字，群公告最多 240 字。')
        if op=='room_edit':
            peer=d.get('peer','')
            if not c.execute('UPDATE rooms SET title=?,notice=? WHERE peer=? AND owner=?',(title,notice,peer,me)).rowcount: raise Error('只有群主可以修改群资料。',403)
        else:
            invited=d.get('members')
            if not isinstance(invited,list) or not 2<=len(invited)<=49 or not all(isinstance(x,str) for x in invited) or len(set(invited))!=len(invited): raise Error('请选择 2–49 位不同的好友。')
            for other in invited:
                if not c.execute('SELECT 1 FROM links WHERE a=? AND b=? AND accepted=1',sorted((me,other))).fetchone(): raise Error('只能邀请自己的好友。',403)
            peer='#'+secrets.token_hex(12);c.execute('INSERT INTO rooms VALUES(?,?,?,?)',(peer,title,me,notice));c.executemany('INSERT INTO members VALUES(?,?)',[(x,peer) for x in [me]+invited])
        store_photo(c,peer,d.get('photo'));return dict(name=peer)
    if op in ('profile','profile_photo'):
        nick=d.get('nick','').strip();bio=d.get('bio','').strip();avatar=d.get('avatar')
        if not 1<=len(nick)<=24 or len(bio)>80 or type(avatar)!=int or not 0<=avatar<6: raise Error('昵称需 1–24 字，签名最多 80 字，请选择有效头像。')
        if op=='profile_photo': store_photo(c,me,d.get('photo'))
        c.execute('INSERT OR REPLACE INTO profiles VALUES(?,?,?,?)',(me,nick,bio,avatar));return dict(profile=profile(c,me))
    visible="((m.src=? AND m.dst NOT LIKE '#%') OR m.dst=? OR m.dst IN (SELECT peer FROM members WHERE name=?))"
    fields="m.id,m.src,m.dst,m.kind,CASE WHEN m.kind='image' THEN NULL ELSE m.body END,CAST(m.ts AS INTEGER),x.nonce,coalesce(x.reply_to,0)"
    keys=('id','src','dst','kind','body','ts','nonce','reply_to')
    if op=='history':
        peer=d.get('peer','');limit=d.get('limit',25);before=d.get('before',2147483647);term=d.get('query','')
        if not isinstance(peer,str) or type(limit)!=int or not 1<=limit<=50 or type(before)!=int or not isinstance(term,str) or len(term)>200: raise Error('无效的历史查询。')
        if peer.startswith('#'):
            if not c.execute('SELECT 1 FROM members WHERE peer=? AND name=?',(peer,me)).fetchone():raise Error('无权查看此群。',403)
            scope='m.dst=?';args=[peer]
        else:scope='((m.src=? AND m.dst=?) OR (m.src=? AND m.dst=?))';args=[peer,me,me,peer]
        if term:
            scope+=" AND (instr(lower(m.src),lower(?)) OR instr(lower(CASE m.kind WHEN 'image' THEN '[图片]' WHEN 'shake' THEN '[抖一抖]' ELSE m.body END),lower(?)))";args.extend((term,term))
        rows=list(c.execute('SELECT '+fields+' FROM msgs m LEFT JOIN msg_meta x ON x.id=m.id WHERE '+scope+' AND m.id<? ORDER BY m.id DESC LIMIT ?',args+[before,limit+1]));return dict(messages=[dict(zip(keys,row)) for row in rows[:limit]],more=len(rows)>limit)
    if op=='attachment':
        row=c.execute("SELECT m.body FROM msgs m WHERE m.id=? AND m.kind='image' AND "+visible,(d.get('id'),me,me,me)).fetchone()
        if not row:raise Error('图片不可用。',404)
        return dict(image=row[0])
    if op=='remark':
        peer=d.get('peer','').strip();remark=d.get('remark','').strip()
        if len(remark)>32: raise Error('备注最多 32 个字。')
        a,b=sorted((me,peer));link=c.execute('SELECT accepted FROM links WHERE a=? AND b=?',(a,b)).fetchone()
        if not link or not link[0]: raise Error('只能给已添加的好友设置备注。',403)
        c.execute('UPDATE links SET remark=? WHERE a=? AND b=?',(remark,a,b));return {}
    if op=='sync':
        if 'presence' in d:
            state=d['presence']
            if state not in ('online','busy','away'): raise Error('状态无效。')
            c.execute('INSERT OR REPLACE INTO presence VALUES(?,?)',(key,state))
        friends=[]; requests=[]; pending=[];known=d.get('known_portraits');photo_budget=8
        for a,b,creator,accepted in c.execute('SELECT a,b,creator,accepted FROM links WHERE a=? OR b=?',(me,me)):
            other=b if a==me else a
            if accepted:
                states={r[0] for r in c.execute("SELECT coalesce(p.state,'online') FROM sessions s LEFT JOIN presence p USING(key) WHERE s.name=? AND s.seen>? AND s.expires>?",(other,now-25,now))}
                state=next((s for s in ('busy','online','away') if s in states),'offline')
                prof=profile(c,other,False)
                if photo_budget and isinstance(known,dict) and prof.get('revision') and known.get(other)!=prof['revision']:
                    prof=profile(c,other);photo_budget-=1
                remark=c.execute("SELECT coalesce(remark,'') FROM links WHERE a=? AND b=?",sorted((me,other))).fetchone()[0]
                friends.append(dict(name=other,online=bool(states),status=state,remark=remark,**prof))
            else: (pending if creator==me else requests).append(other)
        rooms=[]; enabled=d.get('rooms') is True
        if enabled:
            for peer,title,owner,notice in c.execute('SELECT peer,title,owner,notice FROM rooms JOIN members USING(peer) WHERE name=?',(me,)):
                names=dict(c.execute("SELECT m.name,coalesce(nullif(p.nick,''),m.name) FROM members m LEFT JOIN profiles p ON p.name=m.name WHERE peer=? ORDER BY m.name",(peer,)))
                room=dict(name=peer,nick=title,owner=owner,bio=notice,members=list(names),memberNames=names)
                rev=c.execute('SELECT revision FROM portraits WHERE name=?',(peer,)).fetchone()
                if rev:
                    room['revision']=rev[0]
                    if photo_budget and isinstance(known,dict) and known.get(peer)!=rev[0]:room['photo']=c.execute('SELECT picture FROM portraits WHERE name=?',(peer,)).fetchone()[0];photo_budget-=1
                rooms.append(room)
        after=int(d.get('after',0));previews=[];compact=d.get('compact') is True
        if compact and d.get('bootstrap') is True:
            for person in friends+rooms:
                peer=person['name'];scope,args=('m.dst=?',(peer,)) if peer.startswith('#') else ('((m.src=? AND m.dst=?) OR (m.src=? AND m.dst=?))',(me,peer,peer,me))
                row=c.execute('SELECT '+fields+' FROM msgs m LEFT JOIN msg_meta x ON x.id=m.id WHERE '+scope+' ORDER BY m.id DESC LIMIT 1',args).fetchone()
                if row:previews.append(dict(zip(keys,row)))
        rows=c.execute('SELECT '+(fields if compact else fields.replace("CASE WHEN m.kind='image' THEN NULL ELSE m.body END","m.body"))+" FROM msgs m LEFT JOIN msg_meta x ON x.id=m.id WHERE ((m.src=? AND m.dst NOT LIKE '#%') OR m.dst=? OR (? AND m.dst IN (SELECT peer FROM members WHERE name=?))) AND m.id>? ORDER BY m.id LIMIT 250",(me,me,enabled,me,after))
        messages=[]; total=0
        for r in rows:
            if messages and total+len(r[4] or '')>2000000: break
            messages.append(dict(zip(keys,r))); total+=len(r[4] or '')
        result=dict(game=latest_game(c,me,now),profile=profile(c,me,after==2147483647),friends=friends,rooms=rooms,requests=requests,pending=pending,messages=messages,previews=previews,baseline=c.execute('SELECT coalesce(max(m.id),0) FROM msgs m WHERE '+visible,(me,me,me)).fetchone()[0] if compact and after==2147483647 else 0)
        if d.get('go') is True: result.update(go_supported=True,go=go_game.latest_snapshot(c,me,now))
        return result
    peer=d.get('peer','').strip(); a,b=sorted((me,peer)); link=c.execute('SELECT creator,accepted FROM links WHERE a=? AND b=?',(a,b)).fetchone()
    if op=='request':
        if peer==me or not c.execute('SELECT 1 FROM users WHERE name=?',(peer,)).fetchone(): raise Error('请选择存在的其他账号。')
        if link: raise Error('已经是好友，或已有待处理的申请。')
        c.execute('INSERT INTO links(a,b,creator,accepted,remark) VALUES(?,?,?,0,?)',(a,b,me,'')); return {}
    if op in ('accept','decline'):
        if not link or link!=(peer,0): raise Error('没有这条好友申请。')
        c.execute('UPDATE links SET accepted=1 WHERE a=? AND b=?' if op=='accept' else 'DELETE FROM links WHERE a=? AND b=?',(a,b)); return {}
    room=peer.startswith('#')
    if room:
        if not c.execute('SELECT 1 FROM members WHERE name=? AND peer=?',(me,peer)).fetchone(): raise Error('你不是该群成员。',403)
        if op not in ('send','image'): raise Error('群聊支持文字、图片和表情。')
    elif op not in ('send','shake','image') or not link or not link[1]: raise Error('请先添加好友。',403)
    nonce=d.get('nonce'); reply=d.get('reply_to',0)
    if nonce is not None:
        if not isinstance(nonce,str) or not re.fullmatch('[0-9a-f]{32}',nonce): raise Error('消息编号无效。')
        existing=c.execute('SELECT id FROM msg_meta WHERE src=? AND nonce=?',(me,nonce)).fetchone()
        if existing: return dict(id=existing[0])
    if type(reply)!=int or (reply and not c.execute('SELECT 1 FROM msgs WHERE id=? AND ((src=? AND dst=?) OR (src=? AND dst=?) OR (? AND dst=?))',(reply,me,peer,peer,me,room,peer)).fetchone()): raise Error('引用的消息不在此会话中。')
    body=d.get('body','').strip() if op=='send' else ''
    if op=='send' and not 1<=len(body)<=2000: raise Error('消息长度需为 1–2000 字。')
    if op=='image':
        body=d.get('body','')
        if not isinstance(body,str) or len(body)>1400000: raise Error('图片过大。')
        raw=base64.b64decode(body,validate=True)
        if (len(raw)<45 or not raw.startswith(b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR') or
                not all(1<=n<=1600 for n in struct.unpack('>II',raw[16:24])) or
                not raw.endswith(b'\x00\x00\x00\x00IEND\xaeB`\x82')): raise Error('图片格式无效。')
    if op=='shake':
        now=time.time()  # Keep fractional seconds for the cooldown, whole seconds on the wire.
        if c.execute("SELECT 1 FROM msgs WHERE src=? AND dst=? AND kind='shake' AND ts>? LIMIT 1",(me,peer,now-2)).fetchone(): raise Error('抖一抖频率太快',429)
    mid=c.execute('INSERT INTO msgs(src,dst,kind,body,ts) VALUES(?,?,?,?,?)',(me,peer,op,body,now)).lastrowid
    if nonce or reply: c.execute('INSERT INTO msg_meta VALUES(?,?,?,?)',(mid,me,nonce,reply))
    return dict(id=mid)

class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        try:
            size=int(self.headers.get('Content-Length',0)); self.connection.settimeout(8)
            if not 0<size<=(1410000 if self.path=='/image' else 96000 if self.path in ('/profile_photo','/room_create','/room_edit') else 200000 if self.path=='/sync' else 20000): raise Error('请求过大。',413)
            data=json.loads(self.rfile.read(size)); token=self.headers.get('Authorization','').removeprefix('Bearer ')
            with closing(sqlite3.connect(self.server.db,timeout=8)) as c, c: result=action(c,self.path.strip('/'),data,token,self.client_address[0]); status=200
        except (Error,go_game.GoError) as e: result={'error':str(e)}; status=e.status
        except (ValueError,AttributeError,TypeError): result={'error':'请求格式错误。'};status=400
        except sqlite3.Error: result={'error':'数据库暂不可用。'};status=503
        raw=json.dumps(result,ensure_ascii=False).encode();self.send_response(status);self.send_header('Content-Type','application/json; charset=utf-8');self.send_header('Content-Length',str(len(raw)));self.end_headers();self.wfile.write(raw)
    def log_message(self,*args): pass

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--host',default='127.0.0.1');p.add_argument('--port',type=int,default=8765);p.add_argument('--cert');p.add_argument('--key');p.add_argument('--db',default=str(Path(os.getenv('LOCALAPPDATA',Path.home()))/'MiaoTimer'/'chat.sqlite3'));args=p.parse_args()
    if args.host not in ('localhost','127.0.0.1') and not(args.cert and args.key): p.error('公网或局域网监听需要 --cert 和 --key')
    Path(args.db).parent.mkdir(parents=True,exist_ok=True);init(args.db);server=ThreadingHTTPServer((args.host,args.port),Handler);server.db=args.db
    if args.cert: ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.load_cert_chain(args.cert,args.key);server.socket=ctx.wrap_socket(server.socket,server_side=True)
    print(f'MiaoTimer chat: {args.host}:{args.port}',flush=True);server.serve_forever()
