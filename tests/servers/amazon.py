# A pretend Amazon Games for the tests: one account, one made-up game in two versions. It only listens on this computer.
# The game's files are random bytes, and its file list is signed with a key made for this run.
import base64, hashlib, json, lzma, random, struct, time, urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import padding, rsa

PORT = 8195
key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
modulus = base64.b64encode(key.public_key().public_numbers().n.to_bytes(256, 'big')).decode()
random.seed(5)
some = random.randbytes
start = b'''// how it starts
{"SchemaVersion":"2","Main":{"Command":"bin\\\\game.exe","Args":["-a","two words",],"WorkingSubdirOverride":"bin"}}'''
v1 = {'fuel.json': start, 'bin\\game.exe': b'MZ1' + some(1000), 'data\\big.pak': some(9_000_000), 'data\\two.pak': some(3_000_000), 'data\\zero.txt': b'', 'old\\gone.txt': b'bye'}
v2 = {**v1, 'data\\two.pak': some(2_500_000), 'new.txt': b'hi'}
del v2['old\\gone.txt']
versions = {'v1': v1, 'v2': v2}
state = {'live': 'v1', 'sig': True, 'evil': False, 'key': 0, 'cut': 0, 'corrupt': 0, 'slow': False, 'served': 0, 'hits': [], 'dereg': 0, 'n': modulus}


def number(n):
    out = b''
    while n > 127:
        out += bytes([n & 127 | 128])
        n >>= 7
    return out + bytes([n])


def part(field, value):  # one field of a protocol buffer
    if isinstance(value, int):
        return number(field << 3) + number(value)
    if isinstance(value, str):
        value = value.encode()
    return number(field << 3 | 2) + number(len(value)) + value


def file_list(version):
    files = b''
    for i, (name, data) in enumerate(versions[version].items()):
        if state['evil'] and i == 0:
            name = '..\\..\\evil.exe'
        digest = part(1, 0) + part(2, hashlib.sha256(data).digest())
        files += part(2, part(1, name) + part(2, 420) + part(3, len(data)) + part(4, '2020') + part(5, digest))
    body = part(1, part(1, 'main') + files + part(3, part(1, 'data')))
    signature = key.sign(body, padding.PKCS1v15(), hashes.SHA256())
    if not state['sig']:
        signature = bytes([signature[0] ^ 1]) + signature[1:]
    head = part(1, part(1, 1)) + part(2, part(1, 0) + part(2, hashlib.sha256(body).digest())) + part(3, part(1, 0) + part(2, signature))
    return struct.pack('>I', len(head)) + head + lzma.compress(body)


class Amazon(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def log_message(self, *_):
        pass

    def begin(self, code, length, headers=None):
        self.send_response(code)
        for k, v in (headers or {}).items():
            self.send_header(k, v)
        self.send_header('Content-Length', str(length))
        self.end_headers()

    def answer(self, code, body=b'', headers=None):
        if not isinstance(body, bytes):
            body = json.dumps(body).encode()
        self.begin(code, len(body), headers)
        self.wfile.write(body)

    def do_GET(self):
        url = urllib.parse.urlparse(self.path)
        if url.path == '/state':
            return self.answer(200, state)
        if urllib.parse.parse_qs(url.query).get('sig') != [str(state['key'])]:
            return self.answer(403)  # an address that ran out
        _, _, version, rest = url.path.split('/', 3)
        if rest == 'manifest.proto':
            return self.answer(200, file_list(version))
        wanted = rest.split('/')[1]
        data = next((d for d in versions[version].values() if hashlib.sha256(d).hexdigest() == wanted), None)
        if data is None:
            return self.answer(404)
        asked = self.headers.get('Range') or ''
        state['hits'].append(wanted[:6] + asked)
        code, headers = 200, {}
        if asked:
            at = int(asked[6:-1])
            if at >= len(data):
                return self.answer(416)
            code, headers = 206, {'Content-Range': f'bytes {at}-{len(data) - 1}/{len(data)}'}
            data = data[at:]
        big = len(data) > 1_000_000
        if state['corrupt'] and big:
            state['corrupt'] -= 1
            data = data[:50] + b'XXXX' + data[54:]
        if state['cut'] and big:
            state['cut'] -= 1
            self.begin(code, len(data), headers)
            self.wfile.write(data[:700_000])
            self.wfile.flush()
            self.close_connection = True
            self.connection.shutdown(2)
            return
        if state['slow'] and big:
            self.begin(code, len(data), headers)
            try:
                for i in range(0, len(data), 65536):
                    self.wfile.write(data[i:i + 65536])
                    time.sleep(.03)
            except OSError:
                pass  # Netbeast paused or gave up
            return
        state['served'] += len(data)
        self.answer(code, data, headers)

    def do_POST(self):
        ask = json.loads(self.rfile.read(int(self.headers['Content-Length'])))
        if self.path == '/state':
            state.update(ask)
            return self.answer(200, state)
        if self.path == '/auth/register':
            tokens = {'bearer': {'access_token': 'AT', 'refresh_token': 'RT', 'expires_in': '3600'}}
            more = {'device_info': {'device_serial_number': 'SER'}, 'customer_info': {'name': 'Some One', 'given_name': 'Some', 'user_id': 'u'}}
            return self.answer(200, {'response': {'success': {'tokens': tokens, 'extensions': more}}})
        if self.path == '/auth/token':
            return self.answer(200, {'access_token': 'AT', 'expires_in': 3600})
        if self.path == '/auth/deregister':
            state['dereg'] += 1
            return self.answer(200, {})
        if self.headers['x-amzn-token'] != 'AT':
            return self.answer(401)
        what = self.headers['X-Amz-Target']
        if what.endswith('GetEntitlements'):
            game = {'id': 'amzn1.adg.product.1', 'title': 'Game One', 'sku': 'sku1', 'productLine': 'Sonic:Game'}
            return self.answer(200, {'entitlements': [{'id': 'ent-1', 'product': game}]})
        if what.endswith('GetGameDownload'):
            url = f"http://127.0.0.1:{PORT}/dl/{state['live']}?sig={state['key']}"
            return self.answer(200, {'downloadUrl': url, 'versionId': state['live']})
        if what.endswith('GetLiveVersionIds'):
            return self.answer(200, {'adgProductIdToVersionIdMap': {x: state['live'] for x in ask['adgProductIds']}})
        self.answer(404)


ThreadingHTTPServer(('127.0.0.1', PORT), Amazon).serve_forever()
