"""秒秒喵聊天服务。默认仅监听本机；共享部署见 CHAT.md。"""
import argparse, hashlib, hmac, json, os, re, secrets, sqlite3, ssl, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from contextlib import closing

def init(path):
    with closing(sqlite3.connect(path)) as c, c:
        c.executescript('''PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS users(name TEXT PRIMARY KEY,salt BLOB,hash BLOB);
        CREATE TABLE IF NOT EXISTS profiles(name TEXT PRIMARY KEY,nick TEXT,bio TEXT,avatar INTEGER);
        CREATE TABLE IF NOT EXISTS sessions(key BLOB PRIMARY KEY,name TEXT,expires INT,seen INT);
        CREATE TABLE IF NOT EXISTS links(a TEXT,b TEXT,creator TEXT,accepted INT,PRIMARY KEY(a,b));
        CREATE TABLE IF NOT EXISTS msgs(id INTEGER PRIMARY KEY,src TEXT,dst TEXT,kind TEXT,body TEXT,ts INT);
        CREATE INDEX IF NOT EXISTS recipients ON msgs(dst,id);
        CREATE INDEX IF NOT EXISTS senders ON msgs(src,id);
        CREATE TABLE IF NOT EXISTS attempts(ip TEXT PRIMARY KEY,start INT,count INT);''')

class Error(Exception):
    def __init__(self,msg,status=400): super().__init__(msg); self.status=status

def profile(c,name):
    row=c.execute('SELECT nick,bio,avatar FROM profiles WHERE name=?',(name,)).fetchone() or (name,'',0)
    return dict(zip(('nick','bio','avatar'),row))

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
        token=secrets.token_urlsafe(32); c.execute('DELETE FROM sessions WHERE expires<=?',(now,)); c.execute('INSERT INTO sessions VALUES(?,?,?,?)',(hashlib.sha256(token.encode()).digest(),name,now+7*86400,now)); return dict(token=token,name=name,profile=profile(c,name),baseline=c.execute('SELECT coalesce(max(id),0) FROM msgs WHERE dst=?',(name,)).fetchone()[0])
    c.execute('BEGIN IMMEDIATE'); rec=c.execute('SELECT name FROM sessions WHERE key=? AND expires>?',(key,now)).fetchone()
    if not rec: raise Error('登录已过期，请重新登录。',401)
    me=rec[0]; c.execute('UPDATE sessions SET seen=? WHERE key=?',(now,key))
    if op=='logout': c.execute('DELETE FROM sessions WHERE key=?',(key,)); return {}
    if op=='profile':
        nick=d.get('nick','').strip();bio=d.get('bio','').strip();avatar=d.get('avatar')
        if not 1<=len(nick)<=24 or len(bio)>80 or type(avatar)!=int or not 0<=avatar<6: raise Error('昵称需 1–24 字，签名最多 80 字，请选择有效头像。')
        c.execute('INSERT OR REPLACE INTO profiles VALUES(?,?,?,?)',(me,nick,bio,avatar));return dict(profile=profile(c,me))
    if op=='sync':
        friends=[]; requests=[]; pending=[]
        for a,b,creator,accepted in c.execute('SELECT * FROM links WHERE a=? OR b=?',(me,me)):
            other=b if a==me else a
            if accepted: friends.append(dict(name=other,online=bool(c.execute('SELECT 1 FROM sessions WHERE name=? AND seen>? AND expires>? LIMIT 1',(other,now-25,now)).fetchone()),**profile(c,other)))
            else: (pending if creator==me else requests).append(other)
        rows=c.execute('SELECT id,src,dst,kind,body,ts FROM msgs WHERE (src=? OR dst=?) AND id>? ORDER BY id LIMIT 250',(me,me,int(d.get('after',0))))
        return dict(profile=profile(c,me),friends=friends,requests=requests,pending=pending,messages=[dict(zip(('id','src','dst','kind','body','ts'),r)) for r in rows])
    peer=d.get('peer','').strip(); a,b=sorted((me,peer)); link=c.execute('SELECT creator,accepted FROM links WHERE a=? AND b=?',(a,b)).fetchone()
    if op=='request':
        if peer==me or not c.execute('SELECT 1 FROM users WHERE name=?',(peer,)).fetchone(): raise Error('请选择存在的其他账号。')
        if link: raise Error('已经是好友，或已有待处理的申请。')
        c.execute('INSERT INTO links VALUES(?,?,?,0)',(a,b,me)); return {}
    if op in ('accept','decline'):
        if not link or link!=(peer,0): raise Error('没有这条好友申请。')
        c.execute('UPDATE links SET accepted=1 WHERE a=? AND b=?' if op=='accept' else 'DELETE FROM links WHERE a=? AND b=?',(a,b)); return {}
    if op not in ('send','shake') or not link or not link[1]: raise Error('请先添加好友。',403)
    body=d.get('body','').strip() if op=='send' else ''
    if op=='send' and not 1<=len(body)<=2000: raise Error('消息长度需为 1–2000 字。')
    if op=='shake' and c.execute("SELECT 1 FROM msgs WHERE src=? AND dst=? AND kind='shake' AND ts>? LIMIT 1",(me,peer,now-10)).fetchone(): raise Error('等 10 秒再抖一下吧。',429)
    c.execute('INSERT INTO msgs(src,dst,kind,body,ts) VALUES(?,?,?,?,?)',(me,peer,op,body,now)); return {}

class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        try:
            size=int(self.headers.get('Content-Length',0)); self.connection.settimeout(8)
            if not 0<size<=20000: raise Error('请求过大。',413)
            data=json.loads(self.rfile.read(size)); token=self.headers.get('Authorization','').removeprefix('Bearer ')
            with closing(sqlite3.connect(self.server.db,timeout=8)) as c, c: result=action(c,self.path.strip('/'),data,token,self.client_address[0]); status=200
        except Error as e: result={'error':str(e)}; status=e.status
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
