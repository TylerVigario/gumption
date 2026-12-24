"""Real servers for Gumption's RealServerTests, on this computer only.

    python -I tools/test-servers/serve.py <folder> [<log>]

Starts, each on 127.0.0.1 and a free port, with a user "test":
- FTP over explicit TLS (pyftpdlib), twice: once as it comes, and once with MDTM switched
  off, as some servers are, so that no file's age can be read;
- SFTP (asyncssh), signed in to with a password at /site and with a key file at /keyed;
- WebDAV over HTTPS (WsgiDAV, on cheroot). Its ETag is a file's time in whole seconds and its
  size, so two writes of one size in one second share one, and its entry says so;
- S3 over plain HTTP (moto), with a bucket made for it. moto does not refuse a request signed
  by a clock far off, as Amazon and Silo do, and its entry says so.

Everything is made new in <folder>, which must be empty or not there: the served folders, a
TLS certificate, an SSH host key, a client key and a password. When all are up it writes
<folder>/remotes.json, the list GUMPTION_TEST_REMOTES names, and prints "serving". It runs until
it is stopped. What it prints goes to <log>, when given one. README.md beside it says how CI
and a developer use it.
"""
import asyncio
import base64
import datetime
import hashlib
import ipaddress
import json
import os
import secrets
import socket
import sys
import threading

if __name__ == '__main__' and len(sys.argv) == 3:
    # Before the imports below, so that one that fails is in the log.
    sys.stdout = sys.stderr = open(sys.argv[2], 'w', encoding='utf-8', buffering=1)

import asyncssh
import boto3
from cheroot import wsgi
from cheroot.ssl.builtin import BuiltinSSLAdapter
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.x509.oid import NameOID
from moto.server import ThreadedMotoServer
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import TLS_FTPHandler
from pyftpdlib.servers import FTPServer
from wsgidav.wsgidav_app import WsgiDAVApp

HOST = '127.0.0.1'
USER = 'test'
BUCKET = 'gumption-test'


def made(path):
    os.makedirs(path, exist_ok=True)
    return path


def certificate(folder):
    """A self-signed certificate for 127.0.0.1, and its fingerprint as Gumption's trustedKey."""
    key = ec.generate_private_key(ec.SECP256R1())
    name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, HOST)])
    now = datetime.datetime.now(datetime.timezone.utc)
    cert = (x509.CertificateBuilder()
            .subject_name(name).issuer_name(name)
            .public_key(key.public_key())
            .serial_number(x509.random_serial_number())
            .not_valid_before(now - datetime.timedelta(minutes=5))
            .not_valid_after(now + datetime.timedelta(days=2))
            .add_extension(x509.SubjectAlternativeName([x509.IPAddress(ipaddress.ip_address(HOST))]), critical=False)
            .sign(key, hashes.SHA256()))
    cert_path = os.path.join(folder, 'tls.crt')
    key_path = os.path.join(folder, 'tls.key')
    with open(cert_path, 'wb') as f:
        f.write(cert.public_bytes(serialization.Encoding.PEM))
    with open(key_path, 'wb') as f:
        f.write(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.TraditionalOpenSSL,
                                  serialization.NoEncryption()))
    der = cert.public_bytes(serialization.Encoding.DER)
    fingerprint = 'SHA256:' + base64.b64encode(hashlib.sha256(der).digest()).decode().rstrip('=')
    return cert_path, key_path, fingerprint


def ftp(served, password, cert_path, key_path, mdtm):
    auth = DummyAuthorizer()
    auth.add_user(USER, password, served, perm='elradfmwMT')

    class Handler(TLS_FTPHandler):
        authorizer = auth
        certfile = cert_path
        keyfile = key_path
        tls_control_required = True
        tls_data_required = True
        proto_cmds = dict(TLS_FTPHandler.proto_cmds)
        if not mdtm:
            proto_cmds.pop('MDTM')

    server = FTPServer((HOST, 0), Handler)
    return server, server.socket.getsockname()[1]


def free_port():
    with socket.socket() as s:
        s.bind((HOST, 0))
        return s.getsockname()[1]


async def main(root):
    if os.path.exists(root) and os.listdir(root):
        sys.exit(f'{root} is not empty: give a folder of its own, made new for each run.')
    keys = made(os.path.join(root, 'keys'))
    password = secrets.token_urlsafe(18)
    cert_path, key_path, cert_fingerprint = certificate(keys)

    # FTP. Both servers share pyftpdlib's one I/O loop, run by one thread: each run by a
    # thread of its own, the two raced in it and broke each other's transfers.
    ftp_folder = made(os.path.join(root, 'ftp'))
    bare_folder = made(os.path.join(root, 'ftp-without-mdtm'))
    first, ftp_port = ftp(ftp_folder, password, cert_path, key_path, mdtm=True)
    _, bare_port = ftp(bare_folder, password, cert_path, key_path, mdtm=False)
    threading.Thread(target=first.serve_forever, daemon=True).start()

    # SFTP: a password, or the client key alone. A key with a passphrase would need bcrypt
    # as well, to test SSH.NET's reading of one rather than Gumption.
    sftp_folder = made(os.path.join(root, 'sftp'))
    host_key = asyncssh.generate_private_key('ssh-ed25519')
    client_key = asyncssh.generate_private_key('ssh-ed25519')
    client_key_path = os.path.join(keys, 'client_ed25519')
    client_key.write_private_key(client_key_path)
    authorized = asyncssh.import_authorized_keys(client_key.export_public_key().decode())

    class Ssh(asyncssh.SSHServer):
        def begin_auth(self, username):
            return True

        def password_auth_supported(self):
            return True

        def validate_password(self, username, given):
            return username == USER and secrets.compare_digest(given, password)

    def sftp_server(chan):
        return asyncssh.SFTPServer(chan, chroot=sftp_folder)

    ssh = await asyncssh.create_server(Ssh, HOST, 0, server_host_keys=[host_key], authorized_client_keys=authorized,
                                       sftp_factory=sftp_server)
    sftp_port = ssh.sockets[0].getsockname()[1]

    # WebDAV over HTTPS.
    dav_folder = made(os.path.join(root, 'dav'))
    dav = WsgiDAVApp({
        'provider_mapping': {'/': dav_folder},
        'simple_dc': {'user_mapping': {'*': {USER: {'password': password}}}},
        'http_authenticator': {'accept_basic': True, 'accept_digest': False, 'default_to_digest': False},
        'verbose': 1,
        'logging': {'enable_loggers': []},
    })
    dav_server = wsgi.Server((HOST, 0), dav)
    dav_server.ssl_adapter = BuiltinSSLAdapter(cert_path, key_path)
    dav_server.prepare()
    dav_port = dav_server.bind_addr[1]
    threading.Thread(target=dav_server.serve, daemon=True).start()

    # S3, with the bucket made.
    s3_port = free_port()
    s3 = ThreadedMotoServer(ip_address=HOST, port=s3_port)
    s3.start()
    endpoint = f'http://{HOST}:{s3_port}'
    boto3.client('s3', endpoint_url=endpoint, region_name='us-east-1', aws_access_key_id=USER,
                 aws_secret_access_key=password).create_bucket(Bucket=BUCKET)

    remotes = [
        {'location': f'ftp://{HOST}:{ftp_port}/site', 'user': USER, 'password': password,
         'trustedKey': cert_fingerprint, 'folder': made(os.path.join(ftp_folder, 'site'))},
        {'location': f'ftp://{HOST}:{bare_port}/site', 'user': USER, 'password': password,
         'trustedKey': cert_fingerprint, 'folder': made(os.path.join(bare_folder, 'site')), 'withoutMdtm': True},
        {'location': f'sftp://{HOST}:{sftp_port}/site', 'user': USER, 'password': password,
         'trustedKey': host_key.get_fingerprint('sha256'), 'folder': made(os.path.join(sftp_folder, 'site'))},
        {'location': f'sftp://{HOST}:{sftp_port}/keyed', 'user': USER,
         'keyFile': client_key_path, 'trustedKey': host_key.get_fingerprint('sha256')},
        {'location': f'davs://{HOST}:{dav_port}/site', 'user': USER, 'password': password,
         'trustedKey': cert_fingerprint, 'etagsBySecond': True},
        {'location': f's3://{BUCKET}/site', 'user': USER, 'password': password, 'region': 'us-east-1',
         'endpoint': endpoint, 'allowUnencrypted': True, 'clockNotChecked': True},
    ]
    listing = os.path.join(root, 'remotes.json')
    with open(listing + '.part', 'w', encoding='utf-8') as f:
        json.dump(remotes, f, indent=2)
    os.replace(listing + '.part', listing)
    print(f'serving: {listing}', flush=True)
    await asyncio.Event().wait()


if __name__ == '__main__':
    if len(sys.argv) not in (2, 3):
        sys.exit(__doc__)
    asyncio.run(main(os.path.abspath(sys.argv[1])))
