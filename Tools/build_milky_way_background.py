#!/usr/bin/env python3
"""Builds Assets/Resources/Sky/MilkyWayGaiaDR2.png, the diffuse sky behind the catalogue stars.

Source: NASA/Goddard Space Flight Center Scientific Visualization Studio, "Deep Star Maps 2020"
(https://svs.gsfc.nasa.gov/4851), built from Hipparcos-2, Tycho-2 and Gaia DR2 (ESA/Gaia/DPAC).
Download milkyway_2020_8k.exr and hiptyc_2020_8k.exr (or the 4k pair) from that page first.
Every radius and blur below is given in pixels of the 4k map and scaled to the input's width,
so any resolution gives the same sky. The app uses the 8k map (≈22.8 px per degree, the Quest
3S's density at render scale 1.2; the 4k map showed each of its pixels twice as large). Gaia's
faint-star layer is smoothed against its counting grain (see smooth_grain).

background = milkyway_2020 (Gaia DR2 stars fainter than the Hipparcos/Tycho limit)
           + hiptyc_2020 with every HYG star the app already draws as a point masked out and the
             remaining Tycho-2 stars (mag 7-11.5) smoothed into unresolved light.
So no star is counted twice and none is missing. The plate carrée map is in J2000 right
ascension and declination, centred on 0h with right ascension growing to the left, and the
pixel values are linear surface brightness. The output is an 8-bit RGB PNG with an asinh
encoding (knee 0.004, maximum 1.5) that SkyBackgroundURP.shader inverts exactly.

Calibration printed by this script feeds SkyBackgroundRenderer: a V = 0 star sums to about 106
(per cos δ) in hiptyc_2020_4k, measured on the unsaturated HYG stars of magnitude 5-7; the
script prints it per 4k pixel, so it stays 106 at any resolution (the pixels hold surface
brightness, and the renderer's constant is per arcsec²).

Requires numpy, Pillow and OpenEXR (pip install numpy pillow OpenEXR).

Usage:
    python3 Tools/build_milky_way_background.py milkyway_2020_8k.exr hiptyc_2020_8k.exr \
        Assets/StreamingAssets/Data/hyg_stars.bytes Assets/Resources/Sky/MilkyWayGaiaDR2.png preview.png
"""
import sys, math, struct, numpy as np, OpenEXR
from PIL import Image

mw_path, ht_path, hyg_path, out_png, out_preview = sys.argv[1:6]
def read(p):
    with OpenEXR.File(p) as f: return np.asarray(f.channels()['RGB'].pixels, dtype=np.float32)
mw = read(mw_path); ht = read(ht_path)
H, W = mw.shape[:2]
S = W / 4096.0  # pixels of this map per pixel of the 4k map
# The SVS maps hold light per pixel in units that change with the resolution, so each is
# brought to the 4k map's units, which the calibration below and SkyBackgroundRenderer use.
# Measured on 2026-12-01 by averaging the 8k maps over 2x2 pixels against the 4k ones:
# milkyway_2020 is light per pixel (4k = 4.00 x the 8k mean, the same in every 64x64 block);
# hiptyc_2020 draws its stars differently at each size (2.05 on average, 1.8-2.3 by block),
# which only touches the Tycho remainder, 4-7 % of the background's light.
UNITS_TO_4K = {4096: (1.0, 1.0), 8192: (4.0, 2.045)}
if W not in UNITS_TO_4K:
    sys.exit('No unit factors measured for %d px wide maps (see UNITS_TO_4K)' % W)
mw *= UNITS_TO_4K[W][0]; ht *= UNITS_TO_4K[W][1]  # now light per 4k-pixel area: surface brightness

b = open(hyg_path,'rb').read(); n = struct.unpack_from('<I', b, 8)[0]
mask = np.zeros((H, W), bool)
yy_all = np.arange(H)
for i in range(n):
    o = 16 + i*48
    hip, ra, dec, mag = struct.unpack_from('<ifff', b, o)
    if mag < -10: continue  # Sun sentinel
    r = S * (9 if mag < 0 else 7 if mag < 1 else 5 if mag < 2 else 3.5 if mag < 4 else 2.5)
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
    c = math.cos(dec); rx = int(math.ceil(4*S / c)) + int(math.ceil(3*S)); ry = int(math.ceil(7*S))
    ys = np.arange(max(0, int(y)-ry), min(H, int(y)+ry+1)); xs = np.arange(int(x)-rx, int(x)+rx+1)
    sub = L_ht[np.ix_(ys, xs % W)]
    gy, gx = np.meshgrid(ys + 0.5 - y, xs + 0.5 - x, indexing='ij')
    inside = np.hypot(gy, gx * c) <= 4*S
    flux = sub[inside].sum() - np.median(sub[~inside]) * inside.sum()
    samples.append(flux / 10**(-0.4*mag) * c / (S*S))
print('calibration: summed pixel value of a V = 0 star x cos(dec), per 4k pixel = %.1f (median of %d stars)' % (np.median(samples), len(samples)))

def gblur(img, sigma):
    # separable Gaussian, wrapping in RA, clamped in dec
    k = int(math.ceil(3*sigma)); t = np.arange(-k, k+1); g = np.exp(-0.5*(t/sigma)**2); g /= g.sum()
    out = np.zeros_like(img)
    for i, w in zip(t, g): out += w * np.roll(img, i, axis=1)
    pad = np.pad(out, [(k, k)] + [(0, 0)]*(img.ndim-1), mode='edge')
    res = np.zeros_like(img)
    for i, w in zip(t, g): res += w * pad[k+i:k+i+img.shape[0]]
    return res

# Rows of the map are circles of declination: near the poles a texel spans only cos δ of the
# sky in right ascension, so the smoothing is done in angle on the sky, not in texels: along a
# row the Gaussian is wider by 1 / cos δ (by FFT, wrapping in RA), down a column it is not. Done
# in texels the pole kept its per-texel grain, and SkyBackgroundURP (which picks the mip from
# the pixel's real size on the sky) would have shown it sparkling there.
row_cos = np.cos((0.5 - (np.arange(H) + 0.5) / H) * math.pi).astype(np.float32)
freq2 = (np.arange(W // 2 + 1, dtype=np.float32) / W) ** 2

def vblur(img, sigma, top_is_pole, bottom_is_pole):
    # Gaussian down the columns. Past a pole a column goes on down the other side of the sky,
    # in the row's mirror at the opposite right ascension (a band's other edges are clamped).
    k = int(math.ceil(3*sigma)); t = np.arange(-k, k+1); g = np.exp(-0.5*(t/sigma)**2); g /= g.sum()
    top = np.roll(img[k-1::-1], W // 2, axis=1) if top_is_pole else np.repeat(img[:1], k, axis=0)
    bottom = np.roll(img[:-k-1:-1], W // 2, axis=1) if bottom_is_pole else np.repeat(img[-1:], k, axis=0)
    pad = np.concatenate([top, img, bottom], axis=0)
    res = np.zeros_like(img)
    for i, w in zip(t, g): res += w * pad[k+i:k+i+img.shape[0]]
    return res

def angular_blur(band, rows, sigma):
    # band: rows `rows` of the map; Gaussian of `sigma` texels of declination in both directions
    sigma_ra = np.minimum(sigma / np.maximum(row_cos[rows], 1e-6), W / 6.0)
    gain = np.exp(-2.0 * math.pi**2 * sigma_ra[:, None]**2 * freq2[None, :])
    spectrum = np.fft.rfft(band, axis=1) * gain[..., None]
    smoothed = np.fft.irfft(spectrum, n=W, axis=1).astype(np.float32)
    return vblur(smoothed, sigma, rows[0] == 0, rows[-1] == H - 1)

def angular_gblur(img, sigma):
    # angular_blur over the whole map, in bands with their own margin
    out = np.empty_like(img)
    margin = int(math.ceil(3*sigma)) + 1
    for y0 in range(0, H, 256):
        y1 = min(H, y0 + 256); a = max(0, y0 - margin); b = min(H, y1 + margin)
        out[y0:y1] = angular_blur(img[a:b], np.arange(a, b), sigma)[y0-a:y1-a]
    return out

w = (~mask).astype(np.float32)
filled = ht.copy()
num = angular_gblur(ht * w[..., None], 4.0*S); den = angular_gblur(w[..., None], 4.0*S)
fill = num / np.maximum(den, 1e-4)
filled[mask] = fill[mask]
# In angle too (see angular_blur): smoothed in texels, the Tycho stars near the poles stayed
# thin in right ascension and drew radial streaks converging on the pole.
tycho_diffuse = angular_gblur(filled, 2.0*S)
L = lambda a: 0.2126*a[...,0] + 0.7152*a[...,1] + 0.0722*a[...,2]

# Gaia's faint stars (V > 11.5) are counted, not seen: each pixel holds a handful of them at
# random, so the layer is grainy at the pixel scale. The grain's size relative to the local
# light goes as the light to the -0.56 (shot noise; measured on the 8k map: 176 % in the darkest
# sky, 100 % at the median, 33 % in the bright star clouds). On the PC the map is shown reduced
# and its mipmaps average the grain away; in the headset it is magnified, and the grain
# shimmered like the blocks of a compressed video (a viewer took it for compression artifacts).
# The naked eye at night resolves only about 10' and sees a smooth glow, so the layer is
# smoothed by a Gaussian wide enough to bring the grain to about a tenth of the local light:
# 1.4 4k pixels at the median sky, from 0.4 in the bright clouds (which keep their fine dust
# lanes) to 2.0 in the darkest sky (0.8-4 pixels of the 8k map, 0.035-0.18 degrees). It keeps
# the light: the mean ratio is printed.
GRAIN_SIGMA_AT_MEDIAN, GRAIN_MEDIAN_LUM, GRAIN_EXPONENT = 1.4, 0.015, -0.56
GRAIN_SIGMA_RANGE = (0.4, 2.0)

def smooth_grain(layer):
    level = gblur(L(layer)[..., None], 3.0*S)[..., 0]
    sigma = np.clip(GRAIN_SIGMA_AT_MEDIAN * (np.maximum(level, 1e-6) / GRAIN_MEDIAN_LUM) ** GRAIN_EXPONENT,
                    *GRAIN_SIGMA_RANGE).astype(np.float32) * S
    steps = np.geomspace(GRAIN_SIGMA_RANGE[0], GRAIN_SIGMA_RANGE[1], 6) * S
    logs = np.log(steps)
    out = np.empty_like(layer)
    margin = int(math.ceil(3*steps[-1])) + 1
    for y0 in range(0, H, 256):
        y1 = min(H, y0 + 256); a = max(0, y0 - margin); b = min(H, y1 + margin)
        rows = np.arange(a, b)
        blurs = np.stack([angular_blur(layer[a:b], rows, s)[y0-a:y1-a] for s in steps])
        ls = np.log(sigma[y0:y1])
        i = np.clip(np.searchsorted(logs, ls) - 1, 0, len(steps) - 2)
        f = np.clip((ls - logs[i]) / (logs[i+1] - logs[i]), 0.0, 1.0)[..., None]
        lo = np.take_along_axis(blurs, np.broadcast_to(i[None, ..., None], (1,) + blurs.shape[1:]), 0)[0]
        hi = np.take_along_axis(blurs, np.broadcast_to((i+1)[None, ..., None], (1,) + blurs.shape[1:]), 0)[0]
        out[y0:y1] = lo * (1.0 - f) + hi * f
    return out

mw_smooth = smooth_grain(mw)
print('grain smoothing kept %.4f of the Gaia light' % (L(mw_smooth).sum() / L(mw).sum()))
mw = mw_smooth
bg = mw + tycho_diffuse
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
