# Gömülü Google Sans'ta rakamları sabit genişlikli (tabular) yapar.
# Google Sans'ın varsayılan rakamları orantılı: "1" "0"dan çok dar. Değerler değişirken
# (özellikle animasyonda) sayılar sağa sola kayıyordu. Fontun kendi 'tnum' alternatifleri
# cmap'e yazılır; GDI/GDI+ OpenType özelliklerini uygulamadığı için bu kalıcı çözüm.
# Kullanım: python tools/tabular_digits.py Assets/Fonts/GoogleSans-Regular.ttf [...]
import sys

from fontTools.ttLib import TTFont


def make_tabular(font):
    gsub = font["GSUB"].table if "GSUB" in font else None
    if gsub is None:
        return 0
    mapping = {}
    for fr in gsub.FeatureList.FeatureRecord:
        if fr.FeatureTag != "tnum":
            continue
        for li in fr.Feature.LookupListIndex:
            lookup = gsub.LookupList.Lookup[li]
            for st in lookup.SubTable:
                if hasattr(st, "ExtSubTable"):
                    st = st.ExtSubTable
                mapping.update(getattr(st, "mapping", {}) or {})
    changed = 0
    for table in font["cmap"].tables:
        if not table.isUnicode():
            continue
        for ch in "0123456789":
            g = table.cmap.get(ord(ch))
            if g in mapping:
                table.cmap[ord(ch)] = mapping[g]
                changed += 1
    return changed


if __name__ == "__main__":
    for path in sys.argv[1:]:
        f = TTFont(path)
        n = make_tabular(f)
        f.save(path)
        cmap = f.getBestCmap()
        widths = sorted({f["hmtx"][cmap[ord(c)]][0] for c in "0123456789"})
        print(path, "değişen:", n, "rakam genişlikleri:", widths)
