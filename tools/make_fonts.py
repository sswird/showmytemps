# Google Sans değişken fontundan uygulamaya gömülecek sabit ağırlıkları üretir.
# Kullanım: python tools/make_fonts.py <GoogleSans[GRAD,opsz,wght].ttf> Assets/Fonts
# - wght 400 -> "Google Sans"          (Regular)
# - wght 600 -> "Google Sans SemiBold" (ayrı aile adı; GDI bunu doğrudan seçebilsin)
# - Sadece Latin + Türkçe + sık kullanılan simgeler bırakılır (dosya küçük kalsın).
# Font OFL 1.1 lisanslıdır, Reserved Font Name içermez (bkz. THIRD-PARTY-NOTICES.txt).
import os
import sys

from fontTools.subset import Options, Subsetter
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

from tabular_digits import make_tabular

src, out_dir = sys.argv[1], sys.argv[2]
os.makedirs(out_dir, exist_ok=True)

UNICODES = (
    list(range(0x20, 0x7F)) + list(range(0xA0, 0x250)) + list(range(0x300, 0x370)) +
    list(range(0x2000, 0x2070)) + list(range(0x20A0, 0x20C1)) + list(range(0x2190, 0x2200)) +
    [0x2122, 0x2212, 0x2215, 0x2219, 0x221E, 0x2248, 0x2260, 0x2264, 0x2265, 0x25CF, 0xFFFD]
)

for weight, family, sub, out_name in [
    (400, "Google Sans", "Regular", "GoogleSans-Regular.ttf"),
    (600, "Google Sans SemiBold", "Regular", "GoogleSans-SemiBold.ttf"),
]:
    vf = TTFont(src)
    font = instantiateVariableFont(vf, {"wght": weight, "opsz": 17, "GRAD": 0})

    opts = Options()
    opts.layout_features = ["*"]
    opts.name_IDs = ["*"]
    opts.notdef_outline = True
    opts.glyph_names = False
    sub_ = Subsetter(opts)
    sub_.populate(unicodes=UNICODES)
    sub_.subset(font)

    name = font["name"]
    ps = family.replace(" ", "") + "-Regular"
    for rec in list(name.names):
        if rec.nameID in (16, 17, 21, 22, 25):
            name.removeNames(nameID=rec.nameID)
    name.setName(family, 1, 3, 1, 0x409)
    name.setName(sub, 2, 3, 1, 0x409)
    name.setName(f"{family} {sub}" if sub != "Regular" else family, 4, 3, 1, 0x409)
    name.setName(ps, 6, 3, 1, 0x409)
    name.setName(f"{ps};instance", 3, 3, 1, 0x409)
    font["OS/2"].usWeightClass = weight
    font["OS/2"].fsSelection = (font["OS/2"].fsSelection & ~0b1100001) | 0b1000000  # REGULAR
    font["head"].macStyle = 0

    # Windows, STAT tablosu varsa aile adını oradan türetir ("Google Sans Text" gibi); sabit fontta gereksiz
    for tag in ("STAT", "fvar", "avar", "gvar", "HVAR", "MVAR"):
        if tag in font:
            del font[tag]

    # rakamlar sabit genişlikli olsun (değerler değişirken sayılar kaymasın)
    make_tabular(font)

    path = os.path.join(out_dir, out_name)
    font.save(path)
    print(path, os.path.getsize(path) // 1024, "KB")
