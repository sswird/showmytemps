# Lucide SVG'lerini UI/IconData.cs dosyasına gömer.
# Kullanım: python tools/make_icons.py <svg klasörü> UI/IconData.cs
# Her öğe tek satıra indirgenir: "p <d>", "c cx cy r", "r x y w h rx ry", "l x1 y1 x2 y2", "pl <points>", "pg <points>", "e cx cy rx ry"
import os
import sys
import xml.etree.ElementTree as ET

src, out = sys.argv[1], sys.argv[2]
NS = '{http://www.w3.org/2000/svg}'
icons = {}
for fn in sorted(os.listdir(src)):
    if not fn.endswith('.svg'):
        continue
    root = ET.parse(os.path.join(src, fn)).getroot()
    lines = []
    for el in root.iter():
        tag = el.tag.replace(NS, '')
        a = el.attrib
        if tag == 'path':
            lines.append('p ' + a['d'])
        elif tag == 'circle':
            lines.append(f"c {a['cx']} {a['cy']} {a['r']}")
        elif tag == 'rect':
            rx = a.get('rx', a.get('ry', '0'))
            ry = a.get('ry', rx)
            lines.append(f"r {a.get('x', '0')} {a.get('y', '0')} {a['width']} {a['height']} {rx} {ry}")
        elif tag == 'line':
            lines.append(f"l {a['x1']} {a['y1']} {a['x2']} {a['y2']}")
        elif tag == 'polyline':
            lines.append('pl ' + a['points'])
        elif tag == 'polygon':
            lines.append('pg ' + a['points'])
        elif tag == 'ellipse':
            lines.append(f"e {a['cx']} {a['cy']} {a['rx']} {a['ry']}")
        elif tag != 'svg':
            raise SystemExit(f'desteklenmeyen öğe {tag} in {fn}')
    icons[fn[:-4]] = '\n'.join(lines)

with open(out, 'w', encoding='utf-8', newline='\n') as f:
    f.write('// Otomatik üretildi: tools/make_icons.py — elle düzenleme.\n')
    f.write('// İkonlar: Lucide (https://lucide.dev), ISC lisansı. Ayrıntı: THIRD-PARTY-NOTICES.txt\n')
    f.write('namespace ShowMyTemps.UI;\n\n')
    f.write('internal static partial class Icons\n{\n')
    f.write('    private static readonly Dictionary<string, string> Data = new()\n    {\n')
    for name, body in icons.items():
        esc = body.replace('\\', '\\\\').replace('"', '\\"').replace('\n', '\\n')
        f.write(f'        ["{name}"] = "{esc}",\n')
    f.write('    };\n}\n')
print(len(icons), 'ikon')
