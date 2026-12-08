import datetime, ipaddress, os, ssl, subprocess
from pathlib import Path
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from cryptography.x509.oid import NameOID
from chat_server import init, Handler, ThreadingHTTPServer

def start(host='10.30.145.253',port=8766):
    folder=Path(os.environ['LOCALAPPDATA'])/'MiaoTimer';folder.mkdir(exist_ok=True)
    pem=folder/'lan-identity.pem'
    if not pem.exists():
        key=rsa.generate_private_key(public_exponent=65537,key_size=2048);now=datetime.datetime.now(datetime.timezone.utc)
        name=x509.Name([x509.NameAttribute(NameOID.COMMON_NAME,'MiaoTimer LAN')]);cert=(x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key()).serial_number(x509.random_serial_number()).not_valid_before(now-datetime.timedelta(days=1)).not_valid_after(now+datetime.timedelta(days=3650)).add_extension(x509.SubjectAlternativeName([x509.IPAddress(ipaddress.ip_address(host))]),False).sign(key,hashes.SHA256()))
        with pem.open('xb') as f:f.write(cert.public_bytes(serialization.Encoding.PEM)+key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption()))
    cert=x509.load_pem_x509_certificate(pem.read_bytes());ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.load_cert_chain(pem)
    db=folder/'chat.sqlite3';init(db)
    with ThreadingHTTPServer((host,port),Handler) as srv:
        srv.db=db;srv.socket=ctx.wrap_socket(srv.socket,server_side=True)
        invite=f'https://{host}:{port}#{cert.fingerprint(hashes.SHA256()).hex()}'
        print('把整行邀请地址发给好友：\n'+invite,flush=True)
        copied=subprocess.run(['clip.exe'],input=invite.encode('ascii'),check=False).returncode==0
        print(('已复制到剪贴板。' if copied else '')+'请保持此窗口开启。',flush=True);srv.serve_forever()

if __name__=='__main__':start()
