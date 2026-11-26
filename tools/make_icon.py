# app.ico üretir: koyu yuvarlak kare + üç çubuk (biri mor). Bağımlılık yok.
import struct, zlib, sys

def render(n):
    ss = 4  # süper örnekleme
    N = n * ss
    def inside_round(x, y, r0, r1, rad):
        # r0..r1 kare içinde, köşe yarıçapı rad
        if x < r0 or x > r1 or y < r0 or y > r1: return False
        cx = min(max(x, r0 + rad), r1 - rad)
        cy = min(max(y, r0 + rad), r1 - rad)
        return (x - cx) ** 2 + (y - cy) ** 2 <= rad * rad
    bars = [  # (x0, x1, y0) 0..1 koordinatlarında, alt kenar 0.78
        (0.25, 0.36, 0.47, (232, 229, 223)),
        (0.445, 0.555, 0.28, (232, 229, 223)),
        (0.64, 0.75, 0.38, (155, 108, 255)),
    ]
    px = bytearray()
    for j in range(n):
        for i in range(n):
            acc = [0, 0, 0, 0]
            for sj in range(ss):
                for si in range(ss):
                    x = (i * ss + si + 0.5) / N
                    y = (j * ss + sj + 0.5) / N
                    col = None
                    if inside_round(x, y, 0.04, 0.96, 0.22):
                        col = (24, 25, 29)
                        for x0, x1, y0, c in bars:
                            if x0 <= x <= x1 and y0 <= y <= 0.76:
                                col = c
                    if col:
                        acc[0] += col[0]; acc[1] += col[1]; acc[2] += col[2]; acc[3] += 255
            cnt = ss * ss
            a = acc[3] / cnt
            if a > 0:
                k = 255 * cnt / acc[3] / cnt
                r, g, b = (acc[0] / cnt) * 255 / a, (acc[1] / cnt) * 255 / a, (acc[2] / cnt) * 255 / a
            else:
                r = g = b = 0
            px += bytes((int(min(255, r)), int(min(255, g)), int(min(255, b)), int(a)))
    return px

def png(n, px):
    raw = b''.join(b'\x00' + bytes(px[y * n * 4:(y + 1) * n * 4]) for y in range(n))
    def chunk(t, d):
        return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', n, n, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))

sizes = [16, 20, 24, 32, 40, 48, 64, 256]
imgs = [png(n, render(n)) for n in sizes]
out = struct.pack('<HHH', 0, 1, len(sizes))
off = 6 + 16 * len(sizes)
for n, d in zip(sizes, imgs):
    out += struct.pack('<BBBBHHII', n % 256, n % 256, 0, 0, 1, 32, len(d), off)
    off += len(d)
out += b''.join(imgs)
open(sys.argv[1], 'wb').write(out)
print('ok', len(out))
