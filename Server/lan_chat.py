import argparse, datetime, ipaddress, os, socket, ssl, subprocess
from pathlib import Path
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from cryptography.x509.oid import NameOID
from chat_server import init, Handler, ThreadingHTTPServer

class LanServer(ThreadingHTTPServer):
    allow_reuse_address=False
    allow_reuse_port=False

    def server_bind(self):
        if os.name=='nt': self.socket.setsockopt(socket.SOL_SOCKET,socket.SO_EXCLUSIVEADDRUSE,1)
        super().server_bind()

def lan_address(host=None):
    def usable(value):
        addr=ipaddress.IPv4Address(value)
        return not (addr.is_loopback or addr.is_unspecified or addr.is_multicast or addr.is_reserved)
    if host:
        try:
            if usable(host): return str(ipaddress.IPv4Address(host))
        except ValueError: pass
        raise SystemExit('请指定本机 Wi-Fi 或以太网的 IPv4 地址。')
    candidates=[]
    try:
        # Ask the routing table for a source IP; UDP connect sends no packets.
        with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as sock:
            sock.connect(('192.0.2.1',9));candidates.append(sock.getsockname()[0])
    except OSError: pass
    try: candidates.extend(socket.gethostbyname_ex(socket.gethostname())[2])
    except OSError: pass
    valid=[v for v in candidates if usable(v)]
    if not valid: raise SystemExit('未找到局域网 IPv4 地址，请连接 Wi-Fi 或网线后重新启动。')
    return next((v for v in valid if not ipaddress.IPv4Address(v).is_link_local),valid[0])

def start(host=None,port=8766):
    host=lan_address(host)
    folder=Path(os.environ['LOCALAPPDATA'])/'MiaoTimer';folder.mkdir(exist_ok=True)
    pem=folder/'lan-identity.pem'
    if not pem.exists():
        key=rsa.generate_private_key(public_exponent=65537,key_size=2048);now=datetime.datetime.now(datetime.timezone.utc)
        name=x509.Name([x509.NameAttribute(NameOID.COMMON_NAME,'MiaoTimer LAN')]);cert=(x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key()).serial_number(x509.random_serial_number()).not_valid_before(now-datetime.timedelta(days=1)).not_valid_after(now+datetime.timedelta(days=3650)).add_extension(x509.SubjectAlternativeName([x509.IPAddress(ipaddress.ip_address(host))]),False).sign(key,hashes.SHA256()))
        with pem.open('xb') as f:f.write(cert.public_bytes(serialization.Encoding.PEM)+key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption()))
    cert=x509.load_pem_x509_certificate(pem.read_bytes());ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.load_cert_chain(pem)
    db=folder/'chat.sqlite3';init(db)
    try: server=LanServer((host,port),Handler)
    except OSError as e:
        if getattr(e,'winerror',None)==10049: raise SystemExit(f'{host} 不是当前可监听的本机地址。请重新运行 start-lan-chat.cmd，或用 --host 指定本机 IPv4。') from None
        if getattr(e,'winerror',None) in (10013,10048): raise SystemExit(f'{host}:{port} 无法独占监听，请先关闭正在使用该端口的旧聊天服务。') from None
        raise
    with server as srv:
        srv.db=db;srv.socket=ctx.wrap_socket(srv.socket,server_side=True)
        invite=f'https://{host}:{port}#{cert.fingerprint(hashes.SHA256()).hex()}'
        print('把整行邀请地址发给好友：\n'+invite,flush=True)
        copied=subprocess.run(['clip.exe'],input=invite.encode('ascii'),check=False).returncode==0
        print(('已复制到剪贴板。' if copied else '')+'请保持此窗口开启。',flush=True);srv.serve_forever()

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--host',help='指定本机局域网 IPv4，默认自动识别');start(parser.parse_args().host)
