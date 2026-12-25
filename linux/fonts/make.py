#!/usr/bin/env python3
# Makes the small icon font the AppImage carries, for systems without an emoji font: only the symbols Netbeast uses.
# Usage: make.py <folder with NotoEmoji.ttf, NotoSymbols2.ttf and NotoSymbols.ttf from github.com/google/fonts>   (needs fonttools)
import glob, os, re, sys
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from fontTools import subset
here = os.path.dirname(os.path.abspath(__file__)); want = set()
for f in glob.glob(os.path.join(here, '../../src/*.cs')):
    t = open(f, encoding='utf-8').read()
    t = re.sub(r'\\u([0-9A-Fa-f]{4})', lambda m: chr(int(m.group(1), 16)), t).encode('utf-16', 'surrogatepass').decode('utf-16', 'replace')
    want |= {ord(c) for c in t if ord(c) >= 0x2190 and not 0xD800 <= ord(c) <= 0xF8FF and ord(c) not in (0xFE0F, 0xFFFD)}
left = set(want)
for n in ('NotoEmoji', 'NotoSymbols2', 'NotoSymbols'):
    font = TTFont(os.path.join(sys.argv[1], n + '.ttf')); has = left & set(font.getBestCmap())
    if not has: continue
    if 'fvar' in font: font = instantiateVariableFont(font, {'wght': 400})
    o = subset.Options(); o.layout_features = []; o.name_IDs = ['*']; s = subset.Subsetter(o); s.populate(unicodes=has); s.subset(font)
    out = os.path.join(here, n + '-Netbeast.ttf'); font.save(out); left -= has; print(n, len(has), 'symbols', os.path.getsize(out), 'bytes')
print('in none of them:', ' '.join('%04X' % c for c in sorted(left)))
