#!/usr/bin/env python3
"""Build high-res layered sprites for the Title screen character.

Source: the See-through PSD of the title character (768x768) plus CharacterTitle.png, the character cut
out of TITLE.png at full resolution. The PSD -> cutout scale / offset is fitted by silhouette overlap, then
layers are upscaled exactly like build_home_live_layers.py (original pixels where visible, See-through
inpainting where occluded). Also writes the glow sprite and red/black variants used by the title screen.

Output: Assets/Resources/TitleCharacterLive/Title/<layer>.png (+ .meta) and layout.json,
        Assets/Resources/TitleScreen/TitleLogo.png, TitleGlow.png and title_logo.json (placement in TITLE.png)
Usage (from HackathonGame/):
    python3 Tools/build_title_live_layers.py
"""
import json
import os
import sys
import uuid

import numpy as np
from PIL import Image, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from extract_psd_layers import read_psd_layers, sanitize  # noqa: E402
from build_home_live_layers import (  # noqa: E402
    META_TEMPLATE, TEXT_META_TEMPLATE, alpha_bbox, canonical_order, ensure_folder, ensure_meta,
    merge_residual, upscale_layer,
)

SRC_DIR = 'Assets/OutGame/Sprites/TitleScene'
PSD_PATH = os.path.join(SRC_DIR, 'seethrough_output.psd')
REF_PATH = os.path.join(SRC_DIR, 'CharacterTitle.png')
TITLE_PATH = os.path.join(SRC_DIR, 'TitleSprite.png')
TITLE_FULL_PATH = os.path.join(SRC_DIR, 'TITLE.png')
# Where CharacterTitle.png was cut from TITLE.png (top-left pixel).
CHARACTER_IN_TITLE = (444, 318)
OUT_DIR = 'Assets/Resources/TitleCharacterLive'
VARIANT = 'Title'
SCREEN_DIR = 'Assets/Resources/TitleScreen'


def psd_alpha(canvas, records):
    comp = np.zeros((canvas, canvas), np.float32)
    for r in records:
        if r['image'] is None or r['hidden']:
            continue
        left, top, right, bottom = r['rect']
        a = np.asarray(r['image'], np.float32)[..., 3] / 255.0
        x0, y0, x1, y1 = max(0, left), max(0, top), min(canvas, right), min(canvas, bottom)
        sub = comp[y0:y1, x0:x1]
        sub[:] = sub + (1.0 - sub) * a[y0 - top:y1 - top, x0 - left:x1 - left]
    return comp


def fit_mapping(comp, ref_a):
    """Scale and offset (of the cutout inside the upscaled PSD canvas) maximizing silhouette IoU."""
    canvas = comp.shape[0]
    ys, xs = np.nonzero(comp > 0.5)
    ry, rx = np.nonzero(ref_a > 0.5)
    guess = ((ry.max() - ry.min()) / (ys.max() - ys.min()) + (rx.max() - rx.min()) / (xs.max() - xs.min())) * 0.5
    ref_mask = ref_a > 0.5
    best = None
    for scale in np.linspace(guess * 0.96, guess * 1.04, 17):
        size = int(round(canvas * scale))
        big = np.asarray(Image.fromarray(comp).resize((size, size), Image.BILINEAR)) > 0.5
        by, bx = np.nonzero(big)
        ox0, oy0 = bx.min() - rx.min(), by.min() - ry.min()
        for dx in range(-6, 7):
            for dy in range(-6, 7):
                ox, oy = ox0 + dx, oy0 + dy
                crop = big[oy:oy + ref_a.shape[0], ox:ox + ref_a.shape[1]]
                if crop.shape != ref_a.shape:
                    continue
                iou = (crop & ref_mask).sum() / max(1, (crop | ref_mask).sum())
                if best is None or iou > best[0]:
                    best = (iou, size, ox, oy)
    print('fit: iou %.3f canvas %d offset (%d, %d)' % best)
    return best[1:]


def build_character():
    canvas_lo, _, records = read_psd_layers(PSD_PATH)
    ref_img = np.asarray(Image.open(REF_PATH).convert('RGBA'), np.float32) / 255.0
    rh, rw = ref_img.shape[:2]
    canvas_hi, ox, oy = fit_mapping(psd_alpha(canvas_lo, records), ref_img[..., 3])

    ref = np.zeros((canvas_hi, canvas_hi, 4), np.float32)
    ref[oy:oy + rh, ox:ox + rw] = ref_img
    ref_rgb, ref_a = ref[..., :3], ref[..., 3]

    order = [r for r in canonical_order(records)
             if r['image'] is not None and not r['hidden'] and r['image'].getbbox() is not None]
    out_dir = os.path.join(OUT_DIR, VARIANT)
    ensure_folder(OUT_DIR)
    ensure_folder(out_dir)

    above = np.ones((canvas_hi, canvas_hi), np.float32)
    layers = []
    for rec in reversed(order):
        rgb, a = upscale_layer(rec, canvas_lo, canvas_hi / canvas_lo, canvas_hi)
        vis = above.copy()
        above *= 1.0 - a
        match = (vis > 0.95) & (a > 0.95) & (ref_a > 0.95)
        if match.sum() > 64:
            rgb = np.clip(rgb + (ref_rgb[match] - rgb[match]).mean(axis=0), 0.0, 1.0)
        w = vis * np.clip(ref_a * 4.0, 0.0, 1.0)
        out_rgb = rgb * (1.0 - w[..., None]) + ref_rgb * w[..., None]
        out_a = a - vis * np.maximum(0.0, a - ref_a)
        bbox = alpha_bbox(out_a, canvas_hi)
        if bbox is None:
            continue
        x0, y0, x1, y1 = bbox
        layers.append({'rec': rec, 'x0': x0, 'y0': y0,
                       'rgb': out_rgb[y0:y1, x0:x1].copy(), 'a': out_a[y0:y1, x0:x1].copy()})

    merge_residual(layers, ref_rgb, ref_a, 1.0 - above, above, canvas_hi)

    entries = []
    used = set()
    composite = np.zeros((canvas_hi, canvas_hi, 4), np.float32)
    for layer in reversed(layers):
        x0, y0 = layer['x0'], layer['y0']
        h, w_ = layer['a'].shape
        dst = composite[y0:y0 + h, x0:x0 + w_]
        la = layer['a'][..., None]
        dst[..., :3] = layer['rgb'] * la + dst[..., :3] * (1.0 - la)
        dst[..., 3:] = la + dst[..., 3:] * (1.0 - la)
    comp_crop = composite[oy:oy + rh, ox:ox + rw]
    diff = np.abs(comp_crop[..., :3] * comp_crop[..., 3:] - ref_img[..., :3] * ref_img[..., 3:]).mean() * 255.0
    print('composite vs cutout mean abs diff: %.2f / 255' % diff)

    for layer in layers:
        rec = layer['rec']
        x0, y0 = layer['x0'], layer['y0']
        h, w_ = layer['a'].shape
        crop = np.dstack([layer['rgb'], layer['a']])
        crop[..., :3] *= crop[..., 3:4] > 0
        img = Image.fromarray((np.clip(crop, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8), 'RGBA')
        base = sanitize(rec['name'])
        fname = base
        i = 2
        while fname in used:
            fname = '%s_%d' % (base, i)
            i += 1
        used.add(fname)
        png_out = os.path.join(out_dir, fname + '.png')
        img.save(png_out, optimize=True)
        ensure_meta(png_out, META_TEMPLATE, sprite_id=uuid.uuid4().hex)
        entries.append({'name': rec['name'], 'sprite': fname,
                        'x': int(x0 - ox), 'y': int(y0 - oy), 'width': int(w_), 'height': int(h)})

    for name in os.listdir(out_dir):
        if name.endswith('.png') and name[:-4] not in used:
            os.remove(os.path.join(out_dir, name))
            meta = os.path.join(out_dir, name + '.meta')
            if os.path.exists(meta):
                os.remove(meta)

    entries.reverse()
    layout_path = os.path.join(out_dir, 'layout.json')
    with open(layout_path, 'w', encoding='utf-8') as f:
        json.dump({'width': rw, 'height': rh, 'layers': entries,
                   'titleX': CHARACTER_IN_TITLE[0], 'titleY': CHARACTER_IN_TITLE[1],
                   'psdCanvas': int(canvas_hi), 'psdOffsetX': int(ox), 'psdOffsetY': int(oy)}, f, indent=2)
    ensure_meta(layout_path, TEXT_META_TEMPLATE)
    print('character: %d layers' % len(entries))


def fit_logo_in_title(logo_rgba):
    """Where (and how wide) the logo sits in TITLE.png: template match against its white lettering."""
    import cv2
    title = np.asarray(Image.open(TITLE_FULL_PATH).convert('RGB'), np.float32)
    white = ((title.mean(axis=2) > 215) & (title.max(axis=2) - title.min(axis=2) < 45)).astype(np.float32)
    src = np.asarray(logo_rgba, np.float32)
    logo = ((src[..., 3] > 128) & (src[..., :3].mean(axis=2) > 215)).astype(np.float32)
    best = None
    for w in range(560, 820, 4):
        h = int(round(logo.shape[0] * w / logo.shape[1]))
        tpl = cv2.resize(logo, (w, h), interpolation=cv2.INTER_AREA)
        _, score, _, loc = cv2.minMaxLoc(cv2.matchTemplate(white, tpl, cv2.TM_CCORR_NORMED))
        if best is None or score > best[0]:
            best = (score, w, loc)
    print('logo fit: score %.3f width %d at %s' % best)
    return best[1] / logo.shape[1], best[2]


def build_title_logo():
    """Trimmed logo + soft white glow (tinted at runtime), placed where the logo sits in TITLE.png."""
    ensure_folder(SCREEN_DIR)
    title = Image.open(TITLE_PATH).convert('RGBA')
    l, t, r, b = title.getchannel('A').getbbox()
    scale, (fx, fy) = fit_logo_in_title(title.crop((l, t, r, b)))

    pad = 120
    box = (l - pad, t - pad, r + pad, b + pad)
    crop = Image.new('RGBA', (box[2] - box[0], box[3] - box[1]), (0, 0, 0, 0))
    crop.paste(title.crop((max(0, box[0]), max(0, box[1]), min(title.width, box[2]), min(title.height, box[3]))),
               (max(0, box[0]) - box[0], max(0, box[1]) - box[1]))
    logo_path = os.path.join(SCREEN_DIR, 'TitleLogo.png')
    crop.save(logo_path, optimize=True)
    ensure_meta(logo_path, META_TEMPLATE, sprite_id=uuid.uuid4().hex)

    a = crop.getchannel('A')
    wide = np.asarray(a.filter(ImageFilter.GaussianBlur(44)), np.float32)
    tight = np.asarray(a.filter(ImageFilter.GaussianBlur(12)), np.float32)
    glow = np.clip(wide * 1.7 + tight * 0.8, 0, 255)
    white = np.full_like(glow, 255)
    glow_path = os.path.join(SCREEN_DIR, 'TitleGlow.png')
    Image.fromarray(np.dstack([white, white, white, glow]).astype(np.uint8), 'RGBA').save(glow_path, optimize=True)
    ensure_meta(glow_path, META_TEMPLATE, sprite_id=uuid.uuid4().hex)

    title_full = Image.open(TITLE_FULL_PATH)
    layout = {
        'x': fx - pad * scale, 'y': fy - pad * scale,
        'width': crop.width * scale, 'height': crop.height * scale,
        'sourceWidth': title_full.width, 'sourceHeight': title_full.height,
    }
    layout_path = os.path.join(SCREEN_DIR, 'title_logo.json')
    with open(layout_path, 'w', encoding='utf-8') as f:
        json.dump(layout, f, indent=2)
    ensure_meta(layout_path, TEXT_META_TEMPLATE)
    print('title logo: %s' % layout)


def main():
    build_character()
    build_title_logo()
    import build_title_gesture_layers
    build_title_gesture_layers.main()


if __name__ == '__main__':
    main()
