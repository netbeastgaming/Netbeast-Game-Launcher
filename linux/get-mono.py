#!/usr/bin/env python3
# Gets the parts of Mono (and what it draws with) that the AppImage carries, from Ubuntu 20.04's own packages: old enough to run on every current Linux.
# Usage: get-mono.py <folder>
import gzip, hashlib, os, re, subprocess, sys, urllib.request
SITE = 'http://archive.ubuntu.com/ubuntu/'; out = sys.argv[1]; packs = {}
for suite in ('focal', 'focal-updates'):
    for part in ('main', 'universe'):
        text = gzip.decompress(urllib.request.urlopen(f'{SITE}dists/{suite}/{part}/binary-amd64/Packages.gz').read()).decode()
        for block in text.split('\n\n'):
            d = dict(re.findall(r'^(\S+): (.*)$', block, re.M))
            if 'Package' in d: packs[d['Package']] = d
want = ['mono-runtime-common', 'mono-runtime-sgen', 'ca-certificates-mono', 'libsecret-tools', 'libsecret-1-0', 'libgcrypt20', 'libgpg-error0', 'libffi7', 'libglib2.0-0', 'libpcre3',
        'libexif12', 'libgif7', 'libtiff5', 'libjpeg-turbo8', 'libjpeg8', 'libwebp6', 'libjbig0', 'libzstd1', 'liblzma5', 'libcairo2', 'libpixman-1-0', 'libpng16-16', 'libxcb-render0', 'libxcb-shm0', 'libxrender1', 'libxext6', 'libgssapi-krb5-2', 'libkrb5-3', 'libk5crypto3', 'libkrb5support0', 'libcom-err2', 'libkeyutils1',
        'libpango-1.0-0', 'libpangocairo-1.0-0', 'libpangoft2-1.0-0', 'libharfbuzz0b', 'libfribidi0', 'libthai0', 'libdatrie1', 'libgraphite2-3',
        'libx11-6', 'libxcb1', 'libxau6', 'libxdmcp6', 'libbsd0', 'libxcursor1', 'libxfixes3', 'libxi6', 'libxinerama1', 'libfontconfig1', 'libfreetype6', 'libexpat1', 'libuuid1', 'zlib1g', 'libstdc++6', 'libgcc-s1']
want += [f'libmono-{n}-cil' for n in ('corlib4.5', 'btls-interface4.0', 'system-windows-forms4.0', 'system-management4.0', 'system-security4.0', 'system-xml-linq4.0', 'system-io-compression4.0', 'system-io-compression-filesystem4.0', 'system-drawing4.0', 'system-core4.0', 'i18n4.0', 'i18n-west4.0')]
seen = set()
while want:
    p = want.pop()
    if p in seen: continue
    if p not in packs: sys.exit('No package ' + p)
    seen.add(p)
    want += [n for n in (d.strip().split(' ')[0].split(':')[0] for d in re.split(r'[,|]', packs[p].get('Depends', ''))) if n.startswith('libmono') and n in packs]
os.makedirs(out, exist_ok=True)
for p in sorted(seen):
    data = urllib.request.urlopen(SITE + packs[p]['Filename']).read()
    if hashlib.sha256(data).hexdigest() != packs[p]['SHA256']: sys.exit('Bad download: ' + p)
    f = os.path.join(out, p + '.deb'); open(f, 'wb').write(data); subprocess.check_call(['dpkg-deb', '-x', f, out], stderr=subprocess.DEVNULL); os.remove(f)
print(len(seen), 'packages')
