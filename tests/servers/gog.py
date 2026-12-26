# A pretend GOG for the tests: cloud saves of one game, kept in memory. It only listens on this computer.
import datetime, gzip, hashlib, json, urllib.parse, zlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

PORT = 8197
ME = f'http://127.0.0.1:{PORT}'
FILES = '/v1/U1/C1'
saved = {}  # name -> (gzipped bytes, when)
broken = ''  # sending a file with this in its name fails


class Gog(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def answer(self, code, body=b'', headers=None):
        if not isinstance(body, bytes):
            body = json.dumps(body).encode()
        self.send_response(code)
        for k, v in (headers or {}).items():
            self.send_header(k, v)
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def signed_in(self):
        return self.headers['Authorization'] == 'Bearer GT'

    def name(self):
        return urllib.parse.unquote(self.path)[len(FILES) + 1:]

    def do_GET(self):
        global broken
        path = urllib.parse.unquote(self.path)
        # for the tests themselves
        if path == '/dump':
            return self.answer(200, {k: gzip.decompress(v[0]).decode() for k, v in saved.items()})
        if path.startswith('/put/'):
            name, text = path[5:].split('/', 1)
            saved[name.replace('|', '/')] = (gzip.compress(text.encode(), mtime=0), '2026-12-01T10:00:00+00:00')
            return self.answer(200)
        if path.startswith('/fail/'):
            broken = path[6:]
            return self.answer(200)
        # what GOG answers
        if '/builds?' in path:
            return self.answer(200, {'items': [{'link': ME + '/meta'}]})
        if path == '/meta':
            return self.answer(200, zlib.compress(json.dumps({'version': 2, 'clientId': 'C1', 'clientSecret': 'S1'}).encode()))
        if path.startswith('/components'):
            places = [{'name': 'saves', 'location': '<?SAVED_GAMES?>/Example/Save'}, {'name': 'settings', 'location': '<?INSTALL?>/profile'}]
            return self.answer(200, {'content': {'Windows': {'cloudStorage': {'enabled': True, 'locations': places}}}})
        if not self.signed_in():
            return self.answer(401)
        if path == FILES:
            if not saved:
                return self.answer(404)
            return self.answer(200, [{'bytes': len(b), 'last_modified': when, 'hash': hashlib.md5(b).hexdigest(), 'name': k} for k, (b, when) in saved.items()])
        body, when = saved.get(self.name(), (gzip.compress(b'x', mtime=0), '2026-12-01T10:00:00+00:00'))
        self.answer(200, body, {'Content-Encoding': 'gzip', 'X-Object-Meta-LocalLastModified': when})

    def do_PUT(self):
        body = self.rfile.read(int(self.headers['Content-Length']))
        when = self.headers['X-Object-Meta-LocalLastModified']
        datetime.datetime.fromisoformat(when)
        if not self.signed_in() or self.headers['Etag'] != hashlib.md5(body).hexdigest():
            return self.answer(400)
        if broken and broken in self.name():
            return self.answer(503)
        saved[self.name()] = (body, when)
        self.answer(200)

    def do_DELETE(self):
        saved.pop(self.name(), None)
        self.answer(204)


ThreadingHTTPServer(('127.0.0.1', PORT), Gog).serve_forever()
