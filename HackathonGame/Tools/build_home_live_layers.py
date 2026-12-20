#!/usr/bin/env python3
"""Build high-res layered sprites for the Home character live rig.

See-through PSDs are 768x768 (the 1080x1920 skin PNG scaled by 0.4 and centered on a square canvas).
Each layer is upscaled back to PNG resolution; wherever the layer is visible in the final image the
original PNG pixels are used, so the rest pose matches the existing sprite. Occluded (inpainted) parts
keep the upscaled See-through pixels, color-matched to the PNG.

Output: Assets/Resources/HomeCharacterLive/<Variant>/<layer>.png (+ .meta) and layout.json.

Usage (from HackathonGame/):
    python3 Tools/build_home_live_layers.py
"""
import json
import os
import re
import sys
import uuid

import cv2
import numpy as np
from PIL import Image, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from extract_psd_layers import read_psd_layers, sanitize  # noqa: E402

SRC_DIR = 'Assets/OutGame/Sprites/Character'
OUT_DIR = 'Assets/Resources/HomeCharacterLive'
VARIANTS = {
    'TopBlackBottomBlack': 'skin_topB_bottomB',
    'TopBlackBottomWhite': 'skin_topB_bottomW',
    'TopWhiteBottomBlack': 'skin_topW_bottomB',
    'TopWhiteBottomWhite': 'skin_topW_bottomW',
}
# See-through's depth order for facial parts is unreliable; they are re-stacked right above "face",
# while ears are placed right below "face" so they never overwrite the outer eye corners.
EARS_ORDER = ['ears-r', 'ears-l']
FACE_FEATURE_ORDER = [
    'eyewhite', 'eyewhite-r', 'eyewhite-l',
    'irides', 'irides-r', 'irides-l',
    'eyelash', 'eyelash-r', 'eyelash-l',
    'eyebrow', 'eyebrow-r', 'eyebrow-l',
    'nose', 'mouth',
]
PAD = 4
RESIDUAL_MIN_ALPHA = 0.08
RESIDUAL_MIN_PIXELS = 400
RESIDUAL_OPEN_SIZE = 9
RESIDUAL_SEARCH_RADIUS = 10
ARM_LAYERS = ('handwear-l', 'handwear-r')
# Normalized heights (along the opaque extent of a hanging arm) of shoulder, elbow and wrist.
ARM_JOINT_FRACTIONS = (0.03, 0.46, 0.86)


def canonical_order(records):
    ears = [r for name in EARS_ORDER for r in records if r['name'] == name]
    features = [r for name in FACE_FEATURE_ORDER for r in records if r['name'] == name]
    rest = [r for r in records if r['name'] not in EARS_ORDER and r['name'] not in FACE_FEATURE_ORDER]
    names = [r['name'] for r in rest]
    if 'face' not in names:
        return records
    i = names.index('face')
    return rest[:i] + ears + [rest[i]] + features + rest[i + 1:]


_TEMPLATE_EYE_RECORDS = None


def patch_missing_eye_records(records, canvas_lo):
    """Some See-through PSDs (e.g. skin_topW_*) name eyewhite-l as 'eyewhite' and omit eyewhite-r."""
    global _TEMPLATE_EYE_RECORDS
    for r in records:
        if r['name'] == 'eyewhite' and r['image'] is not None:
            left, _, right, _ = r['rect']
            r['name'] = 'eyewhite-l' if (left + right) * 0.5 >= canvas_lo * 0.5 else 'eyewhite-r'
    has_r = any(r['name'] == 'eyewhite-r' and r['image'] is not None and not r['hidden']
                and r['image'].getbbox() is not None for r in records)
    if not has_r:
        if _TEMPLATE_EYE_RECORDS is None:
            _, _, tpl = read_psd_layers(os.path.join(SRC_DIR, 'skin_topB_bottomB.psd'))
            _TEMPLATE_EYE_RECORDS = [r for r in tpl if r['name'] in ('eyewhite-r', 'eyewhite-l')]
        for tpl_rec in _TEMPLATE_EYE_RECORDS:
            if tpl_rec['name'] == 'eyewhite-r':
                records.append(dict(tpl_rec))


def clean_face_eye_sockets(layers, hole_all, rect_top):
    """Cleans eye sockets and dark hair/brow bleed on face.png to smooth warm skin so
    neither closed-eye socket rings nor dark smudges appear when hair sways or eyes blink."""
    face_l = next((l for l in layers if l['rec']['name'] == 'face'), None)
    if face_l is None or not hole_all.any():
        return
    fx0, fy0 = face_l['x0'], face_l['y0']
    fh, fw = face_l['a'].shape
    hole_face = hole_all[fy0:fy0 + fh, fx0:fx0 + fw].copy()

    interior = cv2.erode((face_l['a'] > 0.5).astype(np.uint8), np.ones((3, 3), np.uint8))
    hole_face = cv2.dilate(hole_face, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))) & interior
    rgb8 = (np.clip(face_l['rgb'], 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    lum = rgb8.mean(axis=2)
    rmg = rgb8[..., 0].astype(int) - rgb8[..., 1].astype(int)
    bmr = rgb8[..., 2].astype(int) - rgb8[..., 0].astype(int)

    yy = np.arange(fh)[:, None] + fy0
    cheek_rows = (yy >= rect_top + 180) & (yy <= rect_top + 235)
    warm_skin = (face_l['a'] > 0.9) & cheek_rows & (hole_face == 0) & (rmg >= 8) & (lum >= 198) & (lum <= 206)
    if not warm_skin.any():
        warm_skin = (face_l['a'] > 0.9) & (hole_face == 0) & (rmg >= 8) & (lum >= 195) & (lum <= 207)
    skin_med = (np.median(face_l['rgb'][warm_skin], axis=0)
                if warm_skin.any() else np.array([211.0, 198.0, 201.0], dtype=np.float32) / 255.0)

    # Smoothly replace eye sockets and any dark/blue hair/eyebrow bleed on the upper face with warm skin,
    # while preserving natural bright forehead skin and highlights.
    upper_zone = np.clip(((rect_top + 180.0) - yy) / 8.0, 0.0, 1.0)
    dark_bleed_w = np.clip((193.0 - lum.astype(np.float32)) / 14.0, 0.0, 1.0)
    blue_bleed_w = np.clip((bmr.astype(np.float32) - 10.0) / 8.0, 0.0, 1.0)
    upper_w = upper_zone * np.maximum(dark_bleed_w, blue_bleed_w) * interior.astype(np.float32)
    eye_w = cv2.GaussianBlur(hole_face.astype(np.float32), (5, 5), 0) * interior.astype(np.float32)
    blend = np.maximum(upper_w, eye_w)[..., None]
    face_l['rgb'] = np.clip(skin_med * blend + face_l['rgb'] * (1.0 - blend), 0.0, 1.0)


def arm_joints(alpha):
    """Shoulder / elbow / wrist as [x0, y0, x1, y1, x2, y2] in the crop's pixel coordinates."""
    rows = np.nonzero(alpha.max(axis=1) > 0.5)[0]
    if len(rows) == 0:
        return None
    top, bottom = rows.min(), rows.max()
    joints = []
    for f in ARM_JOINT_FRACTIONS:
        r = int(top + (bottom - top) * f)
        xs = np.nonzero(alpha[r] > 0.5)[0]
        if len(xs) == 0:
            return None
        joints += [float(xs.min() + xs.max()) * 0.5, float(r)]
    return joints


def read_sprite_rect(meta_path):
    text = open(meta_path, encoding='utf-8').read()
    m = re.search(r'\n      rect:\s*\n\s*serializedVersion: 2\s*\n\s*x: (\d+)\s*\n\s*y: (\d+)\s*\n\s*width: (\d+)\s*\n\s*height: (\d+)', text)
    if not m:
        raise ValueError('sprite rect not found in ' + meta_path)
    return tuple(int(v) for v in m.groups())


def upscale_layer(rec, canvas_lo, scale, canvas_hi):
    """Returns straight-alpha RGB and alpha (float32, full hi-res canvas)."""
    left, top, right, bottom = rec['rect']
    arr = np.asarray(rec['image'], dtype=np.float32) / 255.0
    lo = np.zeros((canvas_lo, canvas_lo, 4), np.float32)
    x0, y0 = max(0, left), max(0, top)
    x1, y1 = min(canvas_lo, right), min(canvas_lo, bottom)
    lo[y0:y1, x0:x1] = arr[y0 - top:y1 - top, x0 - left:x1 - left]
    lo[..., :3] *= lo[..., 3:4]
    hi = np.zeros((canvas_hi, canvas_hi, 4), np.float32)
    for c in range(4):
        ch = Image.fromarray(lo[..., c], 'F').resize((canvas_hi, canvas_hi), Image.LANCZOS)
        hi[..., c] = np.asarray(ch)
    hi = np.clip(hi, 0.0, 1.0)
    a = hi[..., 3]
    rgb = np.where(a[..., None] > 1e-4, hi[..., :3] / np.maximum(a[..., None], 1e-4), 0.0)
    return np.clip(rgb, 0.0, 1.0), a


META_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 0
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 0
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 8
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData: 
    physicsShape: []
    bones: []
    spriteID: {sprite_id}
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""

TEXT_META_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
TextScriptImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""

FOLDER_META_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


def ensure_meta(path, template, **extra):
    meta = path + '.meta'
    if os.path.exists(meta):
        return
    with open(meta, 'w', encoding='utf-8') as f:
        f.write(template.format(guid=uuid.uuid4().hex, **extra))


def ensure_folder(path):
    os.makedirs(path, exist_ok=True)
    ensure_meta(path.rstrip('/'), FOLDER_META_TEMPLATE)


def alpha_bbox(alpha, limit):
    ys, xs = np.nonzero(alpha > 1.0 / 255.0)
    if len(xs) == 0:
        return None
    return (max(0, xs.min() - PAD), max(0, ys.min() - PAD),
            min(limit, xs.max() + 1 + PAD), min(limit, ys.max() + 1 + PAD))


def label_regions(mask, block):
    """8-connected labels computed on a block-downsampled grid, returned at full resolution."""
    h, w = mask.shape
    hb, wb = h // block, w // block
    small = mask[:hb * block, :wb * block].reshape(hb, block, wb, block).any(axis=(1, 3))
    labels_small = np.zeros((hb, wb), np.int32)
    count = 0
    for sy, sx in zip(*np.nonzero(small)):
        if labels_small[sy, sx]:
            continue
        count += 1
        labels_small[sy, sx] = count
        stack = [(sy, sx)]
        while stack:
            cy, cx = stack.pop()
            for ny in range(max(0, cy - 1), min(hb, cy + 2)):
                for nx in range(max(0, cx - 1), min(wb, cx + 2)):
                    if small[ny, nx] and not labels_small[ny, nx]:
                        labels_small[ny, nx] = count
                        stack.append((ny, nx))
    labels = np.zeros((h, w), np.int32)
    labels[:hb * block, :wb * block] = np.repeat(np.repeat(labels_small, block, axis=0), block, axis=1)
    return labels, count


def merge_residual(layers, ref_rgb, ref_a, coverage, uncovered, canvas_hi):
    """Adds solid PNG regions no layer covers (e.g. shoes See-through skipped) to the nearest layer."""
    residual = np.clip((ref_a - coverage) / np.maximum(uncovered, 1e-4), 0.0, 1.0)
    residual[residual < RESIDUAL_MIN_ALPHA] = 0.0
    # Thin edge slivers are left out; merged into a moving layer they would smear its outline.
    solid = Image.fromarray(((residual > 0.5) * 255).astype(np.uint8), 'L')
    solid = solid.filter(ImageFilter.MinFilter(RESIDUAL_OPEN_SIZE)).filter(ImageFilter.MaxFilter(RESIDUAL_OPEN_SIZE + 4))
    solid = solid.filter(ImageFilter.GaussianBlur(1.5))
    residual *= np.asarray(solid, dtype=np.float32) / 255.0
    residual[residual < RESIDUAL_MIN_ALPHA] = 0.0
    if np.count_nonzero(residual) < RESIDUAL_MIN_PIXELS:
        return

    best = np.zeros((canvas_hi, canvas_hi), np.float32)
    owner = np.full((canvas_hi, canvas_hi), -1, np.int32)
    margin = RESIDUAL_SEARCH_RADIUS * 3
    for index, layer in enumerate(layers):
        h, w = layer['a'].shape
        padded = np.zeros((h + margin * 2, w + margin * 2), np.float32)
        padded[margin:margin + h, margin:margin + w] = layer['a']
        padded_l = Image.fromarray((padded * 255.0 + 0.5).astype(np.uint8), 'L')
        blurred = np.asarray(padded_l.filter(ImageFilter.GaussianBlur(RESIDUAL_SEARCH_RADIUS)), dtype=np.float32) / 255.0
        gx0, gy0 = layer['x0'] - margin, layer['y0'] - margin
        cx0, cy0 = max(0, gx0), max(0, gy0)
        cx1, cy1 = min(canvas_hi, gx0 + padded.shape[1]), min(canvas_hi, gy0 + padded.shape[0])
        region = blurred[cy0 - gy0:cy1 - gy0, cx0 - gx0:cx1 - gx0]
        better = region > best[cy0:cy1, cx0:cx1]
        best[cy0:cy1, cx0:cx1][better] = region[better]
        owner[cy0:cy1, cx0:cx1][better] = index

    # Each connected region goes wholesale to the layer owning most of its pixels near layer edges.
    assign = np.full((canvas_hi, canvas_hi), -1, np.int32)
    labels, count = label_regions(residual > 0.0, 4)
    has_residual = residual > 0.0
    for region in range(1, count + 1):
        in_region = (labels == region) & has_residual
        owners = owner[in_region]
        owners = owners[owners >= 0]
        if len(owners) == 0:
            continue
        assign[in_region] = np.bincount(owners).argmax()

    for index, layer in enumerate(layers):
        mask = assign == index
        if not mask.any():
            continue
        ys, xs = np.nonzero(mask)
        h, w = layer['a'].shape
        nx0 = min(layer['x0'], max(0, xs.min() - PAD))
        ny0 = min(layer['y0'], max(0, ys.min() - PAD))
        nx1 = max(layer['x0'] + w, min(canvas_hi, xs.max() + 1 + PAD))
        ny1 = max(layer['y0'] + h, min(canvas_hi, ys.max() + 1 + PAD))
        a = np.zeros((ny1 - ny0, nx1 - nx0), np.float32)
        rgb = np.zeros((ny1 - ny0, nx1 - nx0, 3), np.float32)
        oy, ox = layer['y0'] - ny0, layer['x0'] - nx0
        a[oy:oy + h, ox:ox + w] = layer['a']
        rgb[oy:oy + h, ox:ox + w] = layer['rgb']

        res = np.where(mask, residual, 0.0)[ny0:ny1, nx0:nx1]
        res_rgb = ref_rgb[ny0:ny1, nx0:nx1]
        new_a = a + (1.0 - a) * res
        safe = np.maximum(new_a, 1e-4)[..., None]
        rgb = (rgb * a[..., None] + res_rgb * ((1.0 - a) * res)[..., None]) / safe
        layer.update({'x0': nx0, 'y0': ny0, 'a': new_a, 'rgb': np.clip(rgb, 0.0, 1.0)})
        print('  residual -> %s: %d px' % (layer['rec']['name'], len(xs)))


def build_variant(variant, stem):
    psd_path = os.path.join(SRC_DIR, stem + '.psd')
    png_path = os.path.join(SRC_DIR, stem + '.png')
    sx, sy_bottom, sw, sh = read_sprite_rect(png_path + '.meta')

    canvas_lo, _, records = read_psd_layers(psd_path)
    png = Image.open(png_path).convert('RGBA')
    pw, ph = png.size
    canvas_hi = ph
    scale = canvas_hi / canvas_lo
    offset_x = (canvas_hi - pw) // 2

    ref = np.zeros((canvas_hi, canvas_hi, 4), np.float32)
    ref[:, offset_x:offset_x + pw] = np.asarray(png, dtype=np.float32) / 255.0
    ref_rgb, ref_a = ref[..., :3], ref[..., 3]

    patch_missing_eye_records(records, canvas_lo)
    order = [r for r in canonical_order(records)
             if r['image'] is not None and not r['hidden'] and r['image'].getbbox() is not None]

    out_dir = os.path.join(OUT_DIR, variant)
    ensure_folder(out_dir)

    # Sprite rect in hi-res canvas coordinates (top-left origin).
    rect_left = offset_x + sx
    rect_top = ph - (sy_bottom + sh)

    above = np.ones((canvas_hi, canvas_hi), np.float32)
    ref_lum = ref_rgb.mean(axis=2) * 255.0
    r_minus_g = (ref_rgb[..., 0] - ref_rgb[..., 1]) * 255.0

    hole_sides = {}
    hole_blends = {}
    iris_sides = {}
    lash_union = np.zeros((canvas_hi, canvas_hi), np.float32)
    lower_eye_union = np.zeros((canvas_hi, canvas_hi), np.uint8)

    for side in ('-r', '-l'):
        raw_e = np.zeros((canvas_hi, canvas_hi), np.uint8)
        core_e = np.zeros((canvas_hi, canvas_hi), np.uint8)
        brow_e = np.zeros((canvas_hi, canvas_hi), np.uint8)
        iris_e = np.zeros((canvas_hi, canvas_hi), np.uint8)
        for r in order:
            n = r['name']
            if n == 'eyebrow' + side:
                _, ba = upscale_layer(r, canvas_lo, scale, canvas_hi)
                brow_e |= (ba > 0.12).astype(np.uint8)
            elif n in ('eyelash' + side, 'eyewhite' + side, 'irides' + side):
                _, a = upscale_layer(r, canvas_lo, scale, canvas_hi)
                if 'eyelash' in n:
                    raw_e |= (a > 0.10).astype(np.uint8)
                    near_l = cv2.dilate((a > 0.08).astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5)))
                    la = np.maximum(a, np.clip((155.0 - ref_lum) / 30.0, 0.0, 1.0) * near_l)
                    ys, _ = np.nonzero(la > 0.01)
                    if len(ys):
                        y_mid = 0.5 * (ys.min() + ys.max())
                        yy = np.arange(canvas_hi)[:, None]
                        lower_eye_union |= ((a > 0.05) & (yy > y_mid)).astype(np.uint8)
                        top_keep = np.clip((yy - (rect_top + 150.0)) / 2.0, 0.0, 1.0)
                        la = la * np.clip((135.0 - ref_lum) / 28.0, 0.0, 1.0) * top_keep * np.clip(((y_mid + 3.0) - yy) / 3.0, 0.0, 1.0)
                    lash_union = np.maximum(lash_union, la)
                else:
                    raw_e |= (a > 0.06).astype(np.uint8)
                    core_e |= (a > 0.2).astype(np.uint8)
                    if 'irides' in n:
                        iris_e |= (a > 0.65).astype(np.uint8)
        search = cv2.dilate(raw_e, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))) & (brow_e == 0)
        non_skin = (ref_lum < 193.0) | (ref_lum > 209.0) | (r_minus_g < 8.0) | (r_minus_g > 21.0)
        h_side = ((search > 0) & (non_skin | (core_e > 0))).astype(np.uint8)
        h_side = cv2.dilate(h_side, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3, 3))) & (brow_e == 0)
        hole_sides[side] = h_side
        hole_blends[side] = cv2.GaussianBlur(h_side.astype(np.float32), (5, 5), 0)
        iris_sides[side] = iris_e

    hole_all = hole_sides['-r'] | hole_sides['-l']

    yy_grid = np.arange(canvas_hi)[:, None]
    xx_grid = np.arange(canvas_hi)[None, :]
    b_minus_r = (ref_rgb[..., 2] - ref_rgb[..., 0]) * 255.0
    in_fh_zone = (
        (yy_grid >= rect_top + 98)
        & (yy_grid <= rect_top + 190)
        & (xx_grid >= rect_left + 250)
        & (xx_grid <= rect_left + 385)
    )

    layers = []
    for rec in reversed(order):
        rgb, a = upscale_layer(rec, canvas_lo, scale, canvas_hi)
        n = rec['name']
        if 'front hair' in n:
            in_eye_area_cut = cv2.dilate(hole_all, np.ones((5, 5), np.uint8)) > 0
            lash_cut = np.clip((138.0 - ref_lum) / 25.0, 0.0, 1.0) * np.clip(lash_union * 1.5, 0.0, 1.0)
            eye_faint_cut = (in_eye_area_cut & (a < 0.38)).astype(np.float32)
            # Smoothly cut front hair where the forehead skin openings or eyebrows are visible in the original sprite.
            in_fh_open_box = (
                ((yy_grid >= rect_top + 114) & (yy_grid <= rect_top + 148))
                & ((xx_grid >= rect_left + 264) & (xx_grid <= rect_left + 372))
            ).astype(np.float32)
            skin_open_w = np.clip((15.0 - b_minus_r) / 6.0, 0.0, 1.0) * np.clip((ref_lum - 165.0) / 20.0, 0.0, 1.0)
            in_brow_band = ((yy_grid >= rect_top + 137) & (yy_grid <= rect_top + 146)).astype(np.float32)
            brow_open_w = in_brow_band * np.clip((21.0 - b_minus_r) / 5.0, 0.0, 1.0) * np.clip((185.0 - ref_lum) / 20.0, 0.0, 1.0)
            forehead_cut = cv2.GaussianBlur(in_fh_open_box * np.maximum(skin_open_w, brow_open_w), (3, 3), 0)
            a = a * (1.0 - np.maximum(np.maximum(lash_cut, eye_faint_cut), forehead_cut))
        elif 'eyebrow' in n:
            near_brow = (
                (cv2.dilate((a > 0.05).astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))) > 0)
                & (yy_grid >= rect_top + 137)
                & (yy_grid <= rect_top + 146)
            )
            a = near_brow.astype(np.float32) * np.clip((195.0 - ref_lum) / 22.0, 0.0, 1.0) * np.clip((21.0 - b_minus_r) / 5.0, 0.0, 1.0)
        elif 'eyelash' in n:
            near_lash = cv2.dilate((a > 0.08).astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5)))
            solid_lash = np.clip((155.0 - ref_lum) / 30.0, 0.0, 1.0) * near_lash
            a = np.maximum(a, solid_lash)
            ys, xs = np.nonzero(a > 0.01)
            if len(ys):
                y_mid = 0.5 * (ys.min() + ys.max())
                yy = np.arange(canvas_hi)[:, None]
                top_keep = np.clip((yy - (rect_top + 150.0)) / 2.0, 0.0, 1.0)
                dark_weight = np.clip((135.0 - ref_lum) / 28.0, 0.0, 1.0)
                upper_keep = np.clip(((y_mid + 3.0) - yy) / 3.0, 0.0, 1.0)
                a = a * top_keep * dark_weight * upper_keep
        elif 'eyewhite' in n:
            side = '-l' if n.endswith('-l') else '-r'
            a = np.maximum(a, hole_blends[side])

        vis = above.copy()
        above *= 1.0 - a

        match = (vis > 0.95) & (a > 0.95) & (ref_a > 0.95)
        if match.sum() > 64:
            rgb = np.clip(rgb + (ref_rgb[match] - rgb[match]).mean(axis=0), 0.0, 1.0)

        if 'eyewhite' in n:
            side = '-l' if n.endswith('-l') else '-r'
            sclera_sample = (hole_sides[side] > 0) & (iris_sides[side] == 0) & (ref_lum >= 145.0) & (ref_lum <= 195.0)
            sclera_med = (np.median(ref_rgb[sclera_sample], axis=0)
                          if sclera_sample.any() else np.array([170.0, 169.0, 182.0]) / 255.0)
            under_iris = cv2.GaussianBlur(iris_sides[side].astype(np.float32), (3, 3), 0)
            out_rgb = ref_rgb * (1.0 - under_iris[..., None]) + sclera_med * under_iris[..., None]
            out_a = a - vis * np.maximum(0.0, a - ref_a)
        elif 'front hair' in n:
            in_eye_area = cv2.dilate(hole_all, np.ones((5, 5), np.uint8)) > 0
            a_opaque = np.where(
                in_eye_area,
                np.clip((a - 0.15) / 0.25, 0.0, 1.0) * (ref_lum >= 138.0).astype(np.float32),
                1.0,
            )
            w = np.clip(vis * 2.0, 0.0, 1.0) * a_opaque * np.clip(ref_a * 4.0, 0.0, 1.0)
            out_rgb = rgb * (1.0 - w[..., None]) + ref_rgb * w[..., None]
            out_a = a - vis * np.maximum(0.0, a - ref_a)
            in_eye = in_eye_area & (out_a > 0.02)
            hlum = out_rgb.mean(axis=2) * 255.0
            hbmr = (out_rgb[..., 2] - out_rgb[..., 0]) * 255.0
            bad_hair = in_eye & (hlum < 142.0)
            if bad_hair.any():
                good_hair = in_fh_zone & (~in_eye) & (out_a > 0.75) & (hbmr >= 25.0) & (hlum >= 165.0) & (hlum <= 200.0)
                hair_med = np.median(out_rgb[good_hair], axis=0) if good_hair.any() else np.array([156.0, 176.0, 196.0]) / 255.0
                out_rgb[bad_hair] = hair_med
        elif 'eyebrow' in n:
            out_rgb = ref_rgb.copy()
            out_a = a - vis * np.maximum(0.0, a - ref_a)
        elif 'face' in n:
            w = np.clip(vis * 2.0, 0.0, 1.0) * np.clip(ref_a * 4.0, 0.0, 1.0)
            out_rgb = rgb * (1.0 - w[..., None]) + ref_rgb * w[..., None]
            out_a = a - vis * np.maximum(0.0, a - ref_a)
        else:
            a_opaque = (np.clip((a - 0.35) / 0.30, 0.0, 1.0)
                        if ('eyelash' in n or 'irides' in n) else 1.0)
            w = vis * a_opaque * np.clip(ref_a * 4.0, 0.0, 1.0)
            out_rgb = rgb * (1.0 - w[..., None]) + ref_rgb * w[..., None]
            out_a = a - vis * np.maximum(0.0, a - ref_a)

        bbox = alpha_bbox(out_a, canvas_hi)
        if bbox is None:
            continue
        x0, y0, x1, y1 = bbox
        layers.append({
            'rec': rec,
            'x0': x0, 'y0': y0,
            'rgb': out_rgb[y0:y1, x0:x1].copy(),
            'a': out_a[y0:y1, x0:x1].copy(),
        })

    clean_face_eye_sockets(layers, hole_all, rect_top)
    merge_residual(layers, ref_rgb, ref_a, 1.0 - above, above, canvas_hi)

    entries = []
    used = set()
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
        entry = {
            'name': rec['name'],
            'sprite': fname,
            'x': int(x0 - rect_left),
            'y': int(y0 - rect_top),
            'width': int(w_),
            'height': int(h),
        }
        if rec['name'].strip().lower() in ARM_LAYERS:
            joints = arm_joints(layer['a'])
            if joints:
                entry['joints'] = [round(v + (x0 - rect_left if i % 2 == 0 else y0 - rect_top), 1)
                                   for i, v in enumerate(joints)]
        entries.append(entry)

    for name in os.listdir(out_dir):
        if name.endswith('.png') and name[:-4] not in used:
            os.remove(os.path.join(out_dir, name))
            meta = os.path.join(out_dir, name + '.meta')
            if os.path.exists(meta):
                os.remove(meta)

    entries.reverse()
    measure_gaze_limits(out_dir, entries, sw, sh)
    layout = {'width': sw, 'height': sh, 'layers': entries}
    layout_path = os.path.join(out_dir, 'layout.json')
    with open(layout_path, 'w', encoding='utf-8') as f:
        json.dump(layout, f, indent=2)
    ensure_meta(layout_path, TEXT_META_TEMPLATE)
    print('%s: %d layers' % (variant, len(entries)))


def measure_gaze_limits(out_dir, entries, width, height):
    """瞳（irides-l/-r）が白目からはみ出さずに動ける量（px）を測って entry に書き込む。
    上はまつ毛（上まぶた）の線より上に出ないようにする。HomeCharacterLiveRig が瞳の動きをこの範囲に抑える。"""
    by_name = {e['name'].strip().lower(): e for e in entries}

    def alpha_canvas(entry):
        canvas = np.zeros((height, width), bool)
        a = np.array(Image.open(os.path.join(out_dir, entry['sprite'] + '.png')).convert('RGBA'))[..., 3] > 127
        x, y = entry['x'], entry['y']
        canvas[y:y + a.shape[0], x:x + a.shape[1]] = a[:max(0, height - y), :max(0, width - x)]
        return canvas

    for side in ('l', 'r'):
        iris = by_name.get('irides-' + side)
        white = by_name.get('eyewhite-' + side)
        lash = by_name.get('eyelash-' + side)
        if iris is None or white is None or lash is None:
            continue

        white_mask = alpha_canvas(white)
        lash_mask = alpha_canvas(lash)
        lid_mask = white_mask.copy()
        for x in range(width):
            column = lash_mask[:, x]
            if column.any():
                lid_mask[:np.argmax(column), x] = False

        iris_alpha = np.array(Image.open(os.path.join(out_dir, iris['sprite'] + '.png')).convert('RGBA'))[..., 3] > 127
        ix, iy = iris['x'], iris['y']
        total = max(1, int(iris_alpha.sum()))

        def exposed(dx, dy, valid):
            moved = np.zeros((height, width), bool)
            y0, x0 = iy - dy, ix + dx
            if y0 < 0 or x0 < 0 or y0 + iris_alpha.shape[0] > height or x0 + iris_alpha.shape[1] > width:
                return total
            moved[y0:y0 + iris_alpha.shape[0], x0:x0 + iris_alpha.shape[1]] = iris_alpha
            return int((moved & ~valid & ~lash_mask).sum())

        for key, (sx, sy) in (('gazeRight', (1, 0)), ('gazeLeft', (-1, 0)), ('gazeUp', (0, 1)), ('gazeDown', (0, -1))):
            valid = lid_mask if key == 'gazeUp' else white_mask
            base = exposed(0, 0, valid)
            step = 0
            while step < 12 and exposed(sx * (step + 1), sy * (step + 1), valid) - base <= total * 0.015:
                step += 1
            iris[key] = step


def main():
    ensure_folder(OUT_DIR)
    for variant, stem in VARIANTS.items():
        build_variant(variant, stem)


if __name__ == '__main__':
    main()
