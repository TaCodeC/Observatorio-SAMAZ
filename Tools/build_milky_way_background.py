#!/usr/bin/env python3
"""Builds Assets/Resources/Sky/MilkyWayGaiaDR2.png, the diffuse sky behind the catalogue stars.

Source: NASA/Goddard Space Flight Center Scientific Visualization Studio, "Deep Star Maps 2020"
(https://svs.gsfc.nasa.gov/4851), built from Hipparcos-2, Tycho-2 and Gaia DR2 (ESA/Gaia/DPAC).
Download milkyway_2020_4k.exr and hiptyc_2020_4k.exr from that page first.

background = milkyway_2020 (Gaia DR2 stars fainter than the Hipparcos/Tycho limit)
           + hiptyc_2020 with every HYG star the app already draws as a point masked out and the
             remaining Tycho-2 stars (mag 7-11.5) smoothed into unresolved light.
So no star is counted twice and none is missing. The plate carrée map is in J2000 right
ascension and declination, centred on 0h with right ascension growing to the left, and the
pixel values are linear surface brightness. The output is an 8-bit RGB PNG with an asinh
encoding (knee 0.004, maximum 1.5) that SkyBackgroundURP.shader inverts exactly.

Calibration printed by this script feeds SkyBackgroundRenderer: a V = 0 star sums to about 106
(per cos δ) in hiptyc_2020_4k, measured on the unsaturated HYG stars of magnitude 5-7.

Requires numpy, Pillow and OpenEXR (pip install numpy pillow OpenEXR).

Usage:
    python3 Tools/build_milky_way_background.py milkyway_2020_4k.exr hiptyc_2020_4k.exr \
        Assets/StreamingAssets/Data/hyg_stars.bytes Assets/Resources/Sky/MilkyWayGaiaDR2.png preview.png
"""
import sys, math, struct, numpy as np, OpenEXR
from PIL import Image

mw_path, ht_path, hyg_path, out_png, out_preview = sys.argv[1:6]
def read(p):
    with OpenEXR.File(p) as f: return np.asarray(f.channels()['RGB'].pixels, dtype=np.float32)
mw = read(mw_path); ht = read(ht_path)
H, W = mw.shape[:2]

b = open(hyg_path,'rb').read(); n = struct.unpack_from('<I', b, 8)[0]
mask = np.zeros((H, W), bool)
yy_all = np.arange(H)
for i in range(n):
    o = 16 + i*48
    hip, ra, dec, mag = struct.unpack_from('<ifff', b, o)
    if mag < -10: continue  # Sun sentinel
    r = 9 if mag < 0 else 7 if mag < 1 else 5 if mag < 2 else 3.5 if mag < 4 else 2.5
    x = ((0.5 - ra/(2*math.pi)) % 1.0) * W; y = (0.5 - dec/math.pi) * H
    c = max(0.02, math.cos(dec))
    rx = int(math.ceil(r / c)) + 1; ry = int(math.ceil(r)) + 1
    ys = np.arange(max(0, int(y)-ry), min(H, int(y)+ry+1))
    xs = np.arange(int(x)-rx, int(x)+rx+1)
    gy, gx = np.meshgrid(ys + 0.5 - y, xs + 0.5 - x, indexing='ij')
    inside = np.hypot(gy, gx * c) <= r
    mask[np.ix_(ys, xs % W)] |= inside
print('masked pixels %.3f%%' % (100*mask.mean()))

# Calibration: summed hiptyc light of unsaturated HYG stars (V 5-7) per V = 0 star, times cos δ.
L_ht = 0.2126*ht[...,0] + 0.7152*ht[...,1] + 0.0722*ht[...,2]
samples = []
for i in range(n):
    hip, ra, dec, mag = struct.unpack_from('<ifff', b, 16 + i*48)
    if not (5.0 <= mag <= 7.0) or abs(dec) > 1.05 or hip <= 0:
        continue
    x = ((0.5 - ra/(2*math.pi)) % 1.0) * W; y = (0.5 - dec/math.pi) * H
    c = math.cos(dec); rx = int(math.ceil(4 / c)) + 3
    ys = np.arange(max(0, int(y)-7), min(H, int(y)+8)); xs = np.arange(int(x)-rx, int(x)+rx+1)
    sub = L_ht[np.ix_(ys, xs % W)]
    gy, gx = np.meshgrid(ys + 0.5 - y, xs + 0.5 - x, indexing='ij')
    inside = np.hypot(gy, gx * c) <= 4
    flux = sub[inside].sum() - np.median(sub[~inside]) * inside.sum()
    samples.append(flux / 10**(-0.4*mag) * c)
print('calibration: summed pixel value of a V = 0 star x cos(dec) = %.1f (median of %d stars)' % (np.median(samples), len(samples)))

def gblur(img, sigma):
    # separable Gaussian, wrapping in RA, clamped in dec
    k = int(math.ceil(3*sigma)); t = np.arange(-k, k+1); g = np.exp(-0.5*(t/sigma)**2); g /= g.sum()
    out = np.zeros_like(img)
    for i, w in zip(t, g): out += w * np.roll(img, i, axis=1)
    pad = np.pad(out, [(k, k)] + [(0, 0)]*(img.ndim-1), mode='edge')
    res = np.zeros_like(img)
    for i, w in zip(t, g): res += w * pad[k+i:k+i+H]
    return res

w = (~mask).astype(np.float32)
filled = ht.copy()
num = gblur(ht * w[..., None], 4.0); den = gblur(w, 4.0)[..., None]
fill = num / np.maximum(den, 1e-4)
filled[mask] = fill[mask]
tycho_diffuse = gblur(filled, 2.0)
bg = mw + tycho_diffuse
L = lambda a: 0.2126*a[...,0] + 0.7152*a[...,1] + 0.0722*a[...,2]
print('mw  lum pct', np.round(np.percentile(L(mw), [1, 50, 99, 99.9]), 5))
print('tyc lum pct', np.round(np.percentile(L(tycho_diffuse), [1, 50, 99, 99.9]), 5))
print('bg  lum pct', np.round(np.percentile(L(bg), [1, 50, 99, 99.9, 100]), 5))
print('tycho share of total light %.1f%%' % (100 * L(tycho_diffuse).sum() / L(bg).sum()))

KNEE, VMAX = 0.004, 1.5
enc = np.arcsinh(np.clip(bg, 0, VMAX) / KNEE) / math.asinh(VMAX / KNEE)
q = np.clip(np.rint(enc * 255), 0, 255).astype(np.uint8)  # the shader dithers on decode
Image.fromarray(q).save(out_png, optimize=True)
dec = KNEE * np.sinh(q.astype(np.float32) / 255 * math.asinh(VMAX / KNEE))
rel = np.abs(dec - np.clip(bg, 0, VMAX)) / np.maximum(np.clip(bg, 0, VMAX), 0.002)
print('round-trip relative error median %.3f p99 %.3f' % (np.median(rel), np.percentile(rel, 99)))
prev = np.clip((bg / 0.25) ** (1/2.2), 0, 1)
Image.fromarray((prev[::2, ::2] * 255).astype(np.uint8)).save(out_preview)
