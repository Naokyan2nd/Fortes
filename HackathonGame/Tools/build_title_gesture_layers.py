#!/usr/bin/env python3
"""Split the raised forearm + hand of the Title character into its own layer for big idle gestures, and the
ribbons out of bottomwear into ribbon_<n> layers so they can flutter.

Called at the end of build_title_live_layers.py (only once per fresh build). Reads Assets/Resources/TitleCharacterLive/Title/ (layout.json + PNGs),
cuts the forearm (lower half of the sleeve, shirt cuff and hand) out of every layer, writes it as `forearm`
(drawn on top so the hand can reach the hair in front of the face) and fills what was behind it with an
inpainted `forearm_fill` layer drawn right below it.

Usage (from HackathonGame/):
    python3 Tools/build_title_gesture_layers.py
"""
import json
import os
import sys
import uuid

import cv2
import numpy as np
from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build_home_live_layers import META_TEMPLATE, ensure_meta, upscale_layer  # noqa: E402
from extract_psd_layers import read_psd_layers  # noqa: E402

LAYER_DIR = 'Assets/Resources/TitleCharacterLive/Title'
PSD_PATH = 'Assets/OutGame/Sprites/TitleScene/seethrough_output.psd'
FOREARM_NAMES = ('forearm', 'forearm_fill')
TITLE_FULL_PATH = 'Assets/OutGame/Sprites/TitleScene/TITLE.png'
CUTOUT_PATH = 'Assets/OutGame/Sprites/TitleScene/CharacterTitle.png'
# Where CharacterTitle.png was cut from TITLE.png (top-left pixel).
CHARACTER_IN_TITLE = (444, 318)
# Layout-space area left of the body where loose hair strands blow over the background.
STRAY_HAIR_POLY = [(62, 80), (110, 64), (160, 42), (205, 22), (255, 20), (255, 118), (215, 128),
                   (128, 158), (112, 185), (62, 185)]
STRAY_HAIR_RGB = (228, 235, 244)

# Ribbon centre lines in bottomwear-layer pixels, attached end first. Each becomes ribbon_<n> with
# joints = [anchor x, anchor y, tip x, tip y] in layout pixels.
RIBBON_PATHS = [
    [(207, 66), (190, 69), (170, 69), (150, 65), (130, 56), (110, 47), (90, 38), (60, 27), (28, 22), (8, 24)],
    [(212, 128), (198, 160), (183, 188), (168, 206), (138, 240), (102, 290)],
    [(340, 108), (390, 105), (430, 95), (470, 100), (505, 122)],
    [(385, 135), (440, 155), (470, 172), (492, 205)],
    [(398, 262), (404, 292)],
]
# Paths crossing the white skirt, where the ribbon is darker than the bright-blue test.
RIBBON_OVER_SKIRT = (1,)

# Exact top and bottom edges of ribbon_1 in bottomwear coordinates so it never grabs the adjacent skirt lobe.
RIBBON1_EDGES = [
    (8,  20.0, 28.5), (16, 16.5, 29.0), (28, 15.5, 29.0), (40, 16.5, 30.0),
    (52, 18.5, 32.0), (64, 21.5, 35.5), (76, 25.5, 40.0), (88, 30.5, 43.5),
    (92, 32.5, 44.5), (96, 35.2, 45.3), (100, 37.5, 46.3), (104, 39.8, 48.0),
    (108, 42.0, 49.8), (112, 44.2, 51.6), (116, 46.4, 53.4), (120, 48.5, 55.2),
    (124, 50.5, 57.0), (128, 52.5, 58.8), (132, 54.4, 60.6), (136, 56.2, 62.5),
    (140, 57.4, 64.5), (144, 58.4, 66.5), (148, 59.4, 68.5), (152, 60.4, 69.8),
    (156, 61.4, 70.8), (160, 62.4, 71.8), (168, 63.4, 72.8), (176, 64.3, 73.5),
    (184, 64.3, 73.5), (192, 64.0, 72.8), (196, 63.2, 72.0), (200, 62.2, 71.0),
    (204, 62.0, 70.0), (209, 61.5, 69.2),
]

# Top contour of the billowing navy coat/skirt behind ribbon_1 in bottomwear coordinates.
RIBBON1_SKIRT_TOP = [
    (0, 120.0), (68, 75.0), (70, 70.0), (80, 58.0), (86, 54.0), (90, 51.5),
    (94, 48.5), (96, 47.0), (104, 43.0), (112, 39.0),
    (120, 36.8), (135, 35.0), (150, 37.0), (165, 44.0), (175, 47.0),
    (185, 57.0), (195, 59.0), (202, 61.0), (210, 63.0),
]

# Layout pixels (top-left origin). Lower half of the sleeve from the elbow to the shirt cuff.
SLEEVE_POLY = [(126, 172), (132, 164), (150, 162), (185, 160), (215, 158), (238, 157), (246, 161),
               (246, 199), (225, 200), (180, 202), (150, 201), (132, 194), (124, 182)]
# Shirt cuff and hand resting on the collar.
HAND_POLY = [(234, 160), (244, 157), (256, 155), (275, 150), (298, 145), (314, 147), (315, 152), (307, 156),
             (315, 161), (304, 167), (295, 171), (298, 178), (289, 184), (262, 186), (245, 185), (236, 179)]

# Inner solid contour of the silvery-white hair across shoulders and lapels (including the 1px crease connecting the shoulder wisps).
HAIR_SOLID_PTS = [
    (0, 195.0),
    (118, 175.0),
    (126, 162.0),
    (136, 159.5),
    (142, 157.5),
    (148, 153.5),
    (154, 149.0),
    (158, 147.0),
    (168, 146.5),
    (174, 145.0),
    (182, 142.5),
    (188, 140.5),
    (192, 138.5),
    (195, 135.5),
    (197, 134.0),
    (204, 132.0),
    (207, 126.5),
    (211, 122.0),
    (213, 120.5),
    (222, 120.8),
    (225, 132.0),
    (229, 138.0),
    (235, 141.5),
    (242, 141.5),
    (248, 138.5),
    (255, 137.5),
    (260, 131.0),
    (264, 118.0),
    (266, 102.0),
    (299, 106.0),
    (300, 131.0),
    (303, 134.0),
    (308, 136.0),
    (313, 140.0),
    (317, 142.0),
    (321, 145.0),
    (326, 146.5),
    (334, 149.5),
    (341, 148.5),
    (344, 146.0),
    (348, 130.0),
    (528, 210.0),
]

# Outer envelope of the curved hair wisps resting on the left shoulder (with dark navy blazer V-gaps between them).
HAIR_WISP_OUTER_PTS = [
    (0, 195.0),
    (148, 153.5),
    (156, 153.0),
    (166, 151.0),
    (178, 150.0),
    (190, 148.0),
    (204, 146.5),
    (212, 146.5),
    (218, 145.5),
    (221, 120.8),
    (528, 210.0),
]

# Dark left lapel tip visible inside the U-shaped hair curl.
UCURL_HOLE_POLY = [
    (226, 121), (251, 115), (249, 133), (229, 131),
]

# White shirt collar and bolo tie V-neck polygon (strictly inside the lapels).
COLLAR_POLY = [
    (265, 104), (296, 104), (299, 106), (300, 131), (303, 136), (302, 148),
    (272, 148), (263, 130), (261, 118),
]

# Full white shirt collar polygon including the right collar wing underneath the right shoulder hair lock.
FULL_COLLAR_POLY = [
    (265, 104), (299, 106), (304, 120), (302, 148), (272, 148), (263, 130), (261, 118),
]

# Smooth anatomical top contour of the static blazer shoulders, lapels, and shirt collar underneath the hair.
CLOTH_TOP_PTS = [
    (0, 195.0), (118, 175.0), (126, 162.0), (136, 159.5), (145, 154.0), (154, 148.0),
    (168, 145.0), (182, 141.0), (195, 135.0), (206, 133.0), (220, 129.0), (235, 123.0),
    (250, 118.0), (261, 118.0), (265, 104.0), (288, 106.0), (299, 106.0), (305, 114.0),
    (315, 126.0), (326, 135.0), (338, 143.0), (348, 149.0), (528, 210.0),
]


def load_layers(layout):
    layers = []
    for entry in layout['layers']:
        if entry['name'] in FOREARM_NAMES:
            continue
        img = np.asarray(Image.open(os.path.join(LAYER_DIR, entry['sprite'] + '.png')).convert('RGBA'),
                         np.float32) / 255.0
        layers.append({'entry': entry, 'img': img})
    return layers


def composite(layers, w, h):
    out = np.zeros((h, w, 4), np.float32)
    for layer in layers:
        e, img = layer['entry'], layer['img']
        x, y = int(e['x']), int(e['y'])
        ih, iw = img.shape[:2]
        dst = out[y:y + ih, x:x + iw]
        src = img[:dst.shape[0], :dst.shape[1]]
        a = src[..., 3:]
        dst[..., :3] = src[..., :3] * a + dst[..., :3] * (1.0 - a)
        dst[..., 3:] = a + dst[..., 3:] * (1.0 - a)
    return out


def polygon_mask(polys, w, h, ss=4):
    big = Image.new('L', (w * ss, h * ss), 0)
    draw = ImageDraw.Draw(big)
    for poly in polys:
        draw.polygon([(x * ss, y * ss) for x, y in poly], fill=255)
    return np.asarray(big.resize((w, h), Image.LANCZOS), np.float32) / 255.0


def hand_mask(comp, w, h):
    """Skin pixels inside HAND_POLY (warm and bright; the collar is cool grey, the strap dark), plus the cuff."""
    poly = polygon_mask([HAND_POLY], w, h) > 0.5
    rgb = comp[..., :3]
    lum = rgb.mean(axis=2)
    skin = poly & (lum > 0.55) & (rgb[..., 0] >= rgb[..., 2] - 0.015)
    skin = cv2.morphologyEx(skin.astype(np.uint8), cv2.MORPH_CLOSE, np.ones((3, 3), np.uint8))
    count, labels, stats, _ = cv2.connectedComponentsWithStats(skin)
    if count > 1:
        biggest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
        skin = (labels == biggest).astype(np.uint8)
    flood = skin.copy()
    cv2.floodFill(flood, np.zeros((h + 2, w + 2), np.uint8), (0, 0), 1)
    skin = skin | (1 - flood)
    outline = cv2.dilate(skin, np.ones((3, 3), np.uint8)) & poly.astype(np.uint8)
    cuff = poly & (np.arange(w)[None, :] < 246)
    m = (outline | cuff).astype(np.float32)
    return cv2.GaussianBlur(m, (3, 3), 0) * poly


def psd_topwear(layout, w, h):
    """See-through's own topwear (chest inpainted behind the hand), upscaled into layout space."""
    canvas_lo, _, records = read_psd_layers(PSD_PATH)
    hi = layout.get('psdCanvas', 1647)
    ox, oy = layout.get('psdOffsetX', 554), layout.get('psdOffsetY', 475)
    for rec in records:
        if rec['name'] == 'topwear' and rec['image'] is not None and not rec['hidden']:
            rgb, a = upscale_layer(rec, canvas_lo, hi / canvas_lo, hi)
            return rgb[oy:oy + h, ox:ox + w], a[oy:oy + h, ox:ox + w]
    return None, None


def ribbon1_curves(bw_h, bw_w):
    r1_arr = np.array(RIBBON1_EDGES, dtype=np.float32)
    st_arr = np.array(RIBBON1_SKIRT_TOP, dtype=np.float32)
    bx_row = np.arange(bw_w, dtype=np.float32)
    y_r1_top = np.interp(bx_row, r1_arr[:, 0], r1_arr[:, 1])[None, :]
    y_r1_bot = np.interp(bx_row, r1_arr[:, 0], r1_arr[:, 2])[None, :]
    y_skirt_top = np.interp(bx_row, st_arr[:, 0], st_arr[:, 1])[None, :]
    return y_r1_top, y_r1_bot, y_skirt_top


def ribbon_masks(img8):
    """Masks (bottomwear-layer pixels) of each ribbon: bright saturated blue inside a corridor along its path."""
    hsv = cv2.cvtColor(np.ascontiguousarray(img8[..., :3]), cv2.COLOR_RGB2HSV)
    hue, sat, val = [hsv[..., i].astype(int) for i in range(3)]
    alpha = img8[..., 3]
    bw_h, bw_w = alpha.shape
    yy, xx = np.mgrid[0:bw_h, 0:bw_w]

    bright = ((alpha > 40) & (hue >= 98) & (hue <= 130) & (sat >= 35) & (val >= 72)).astype(np.uint8)
    bright = cv2.morphologyEx(bright, cv2.MORPH_CLOSE, np.ones((7, 7), np.uint8))
    dark = ((alpha > 40) & (val < 150) & (hue >= 95) & (hue <= 135) & (sat >= 20)).astype(np.uint8)
    masks = []
    for i, pts in enumerate(RIBBON_PATHS):
        if i == 0:
            y_r1_top, y_r1_bot, y_skirt_top = ribbon1_curves(bw_h, bw_w)
            top_pad = np.where((xx < 92) | (yy < y_skirt_top - 2.0), 1.2, 0.0)
            bot_pad = np.where(xx < 92, 1.2, 0.0)
            top_edge = y_r1_top - top_pad
            bot_edge = y_r1_bot + bot_pad
            band_w = np.clip((yy - (top_edge - 0.4)) / 0.9, 0.0, 1.0) * np.clip(((bot_edge + 0.4) - yy) / 0.9, 0.0, 1.0)
            x_taper = np.clip((xx - 6.0) / 2.0, 0.0, 1.0) * np.clip((209.5 - xx) / 3.5, 0.0, 1.0)
            m1_f = band_w * x_taper * (alpha > 0).astype(np.float32)
            pure_open_air = ((xx >= 6) & (xx <= 110) & (yy < y_skirt_top - 1.2)
                             & (yy >= y_r1_top - 2.0) & (yy <= y_r1_bot + 0.6) & (alpha > 0))
            m1_f = np.where(pure_open_air, 1.0, m1_f).astype(np.float32)
            masks.append(m1_f)
            continue

        corridor = np.zeros(alpha.shape, np.uint8)
        cv2.polylines(corridor, [np.int32(pts)], False, 1, 18)
        m = bright & corridor
        if i in RIBBON_OVER_SKIRT:
            core = np.zeros(alpha.shape, np.uint8)
            cv2.polylines(core, [np.int32(pts)], False, 1, 12)
            m |= core & dark
        m = cv2.dilate(m, np.ones((3, 3), np.uint8)) & corridor & (alpha > 20).astype(np.uint8)
        masks.append(cv2.GaussianBlur(m.astype(np.float32), (3, 3), 0) * corridor)
    return masks


def move_thighs_to_legwear(layout, w, h):
    """bottomwear holds the visible thighs below the hem; move them into legwear so the skirt sway doesn't cut
    the legs, and split the back skirt pleats / belt below the front hem into bottomwear_back (drawn behind
    legwear with identical skirt bounding box so it sways in lockstep behind the legs)."""
    entries = {e['name']: e for e in layout['layers']}
    canvases = {}
    for name in ('bottomwear', 'legwear'):
        e = entries[name]
        img = np.asarray(Image.open(os.path.join(LAYER_DIR, e['sprite'] + '.png')).convert('RGBA'),
                         np.float32) / 255.0
        c = np.zeros((h, w, 4), np.float32)
        x, y = int(e['x']), int(e['y'])
        c[y:y + img.shape[0], x:x + img.shape[1]] = img[:h - y, :w - x]
        canvases[name] = c
    bw, lg = canvases['bottomwear'], canvases['legwear']
    yy, xx = np.mgrid[0:h, 0:w]

    bw_a = bw[..., 3:4]
    lg_a = lg[..., 3:4]
    comp_a = bw_a + lg_a * (1.0 - bw_a)
    comp_rgb = np.where(comp_a > 1e-4,
                        (bw[..., :3] * bw_a + lg[..., :3] * lg_a * (1.0 - bw_a)) / np.maximum(comp_a, 1e-4),
                        bw[..., :3])
    lum = comp_rgb.mean(axis=2) * 255.0

    lg_support = cv2.dilate((lg[..., 3] > 0.02).astype(np.uint8),
                            cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7))) > 0
    left_lit = (xx >= 200) & (xx <= 264) & (yy >= 477) & lg_support & (lum >= 162)
    right_lit = (xx >= 324) & (xx <= 372) & (yy >= 438) & lg_support & (lum >= 165)
    lit_stocking = (left_lit | right_lit).astype(np.uint8)
    lit_stocking = cv2.morphologyEx(lit_stocking, cv2.MORPH_CLOSE,
                                    cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7)))
    flood = lit_stocking.copy()
    cv2.floodFill(flood, np.zeros((h + 2, w + 2), np.uint8), (0, 0), 1)
    lit_stocking = lit_stocking | (1 - flood)
    lit_dil = cv2.dilate(lit_stocking, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))) > 0
    below_lit_hem = ((xx < 295) & (yy >= 481)) | ((xx >= 295) & (yy >= 446))
    lit_thigh = (lit_stocking > 0) | (lit_dil & below_lit_hem & ((lg[..., 3] > 0.05) | (lum >= 145)) & (lum >= 110))
    lit_thigh |= ((xx < 266) & (yy >= 505) & (lg[..., 3] > 0.05)) | (
        (xx >= 325) & (xx <= 372) & (yy >= 485) & (lg[..., 3] > 0.05))

    y_lace_L = 468.0 - 0.35 * np.clip(xx - 222, 0, 45)
    y_lace_R = 408.0 - 0.25 * np.abs(xx - 338)
    left_upper = (xx >= 224) & (xx <= 263) & (yy >= y_lace_L) & (yy <= 483) & (~((yy <= y_lace_L + 3) & (lum >= 175)))
    right_upper = (xx >= 325) & (xx <= 369) & (yy >= y_lace_R) & (yy <= 456) & (~((yy <= y_lace_R + 3) & (lum >= 175)))
    full_thigh = lit_thigh | left_upper | right_upper

    move = cv2.GaussianBlur(full_thigh.astype(np.float32), (3, 3), 0)
    move = np.maximum(move, full_thigh.astype(np.float32))

    a_bw_new = bw[..., 3] * (1.0 - move)
    a_lg_new = np.where(move > 1e-4, (comp_a[..., 0] - a_bw_new) / np.maximum(1.0 - a_bw_new, 1e-5), lg[..., 3])
    bw[..., 3] = a_bw_new
    lg[..., 3] = np.clip(a_lg_new, 0.0, 1.0)
    lg[..., :3] = np.where((move > 1e-4)[..., None], comp_rgb, lg[..., :3])

    y_lace = np.where(xx < 295, y_lace_L, y_lace_R)
    in_corridor = ((xx >= 224) & (xx <= 263)) | ((xx >= 325) & (xx <= 369))
    corridor_w = cv2.GaussianBlur(in_corridor.astype(np.float32), (5, 5), 0)
    vert_fade = np.clip(1.0 - (y_lace - yy) / 18.0, 0.0, 1.0)
    upper_cap = np.where(move > 0.01, 1.0, corridor_w * vert_fade)
    reduce_lg = (move <= 0.01) & (yy < 515) & (lg[..., 3] > upper_cap)
    a_bw_adj = (comp_a[..., 0] - upper_cap) / np.maximum(1.0 - upper_cap, 1e-5)
    bw[..., :3] = np.where(reduce_lg[..., None], comp_rgb, bw[..., :3])
    bw[..., 3] = np.where(reduce_lg, np.clip(a_bw_adj, 0.0, 1.0), bw[..., 3])
    lg[..., 3] = np.where(reduce_lg, upper_cap, lg[..., 3])

    y_split = np.where(xx < 265, y_lace_L, np.where(xx < 325, 450.0, y_lace_R))
    y_split_smooth = cv2.GaussianBlur(y_split.astype(np.float32), (11, 1), 0)
    in_leg_x = np.clip((xx - 175.0) / 10.0, 0.0, 1.0) * np.clip((390.0 - xx) / 10.0, 0.0, 1.0)
    back_w = np.clip((yy - y_split_smooth) / 2.5, 0.0, 1.0) * in_leg_x

    bw_front = bw.copy()
    bw_back = bw.copy()
    af = bw[..., 3] * (1.0 - back_w)
    ab = (bw[..., 3] - af) / np.maximum(1.0 - af, 1e-5)
    bw_front[..., 3] = af
    bw_back[..., 3] = np.clip(ab, 0.0, 1.0)
    overlap_bl = (bw_back[..., 3] > 0.01) & (lg[..., 3] > 0.01)
    bw_back[..., :3] = np.where(overlap_bl[..., None], comp_rgb, bw_back[..., :3])

    back_hole = (full_thigh & (lg[..., 3] > 0.99) & (yy > y_split_smooth + 2) & (yy < 528) & (
        (xx < 268) | (xx < 345))).astype(np.uint8) * 255
    bw_back_rgb8 = (np.clip(bw_back[..., :3], 0, 1) * 255).astype(np.uint8)
    bw_back_a8 = (np.clip(bw_back[..., 3], 0, 1) * 255).astype(np.uint8)
    valid_back = (bw_back_a8 > 80) & (back_hole == 0)
    bw_back_rgb_ext = cv2.inpaint(bw_back_rgb8, (~valid_back).astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA)
    bw_back_a_fill = cv2.inpaint(bw_back_a8, back_hole, 9, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    hole_blur = cv2.GaussianBlur((back_hole > 0).astype(np.float32), (5, 5), 0) * (lg[..., 3] > 0.995)
    bw_back[..., :3] = (bw_back_rgb_ext.astype(np.float32) / 255.0) * hole_blur[..., None] + bw_back[..., :3] * (
        1.0 - hole_blur[..., None])
    bw_back[..., 3] = np.maximum(bw_back[..., 3], bw_back_a_fill * hole_blur)

    hidden_lg = ((bw_front[..., 3] > 0.98) & (~full_thigh) & (lg[..., 3] > 0.01)).astype(np.uint8) * 255
    lg_rgb8 = (np.clip(lg[..., :3], 0, 1) * 255).astype(np.uint8)
    vis_lg = (lg[..., 3] > 0.8) & (hidden_lg == 0)
    lg_inp = cv2.inpaint(lg_rgb8, (~vis_lg).astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    hid_w = (bw_front[..., 3] > 0.99) & (~full_thigh)
    lg[..., :3] = np.where(hid_w[..., None], lg_inp, lg[..., :3])

    for name, c in (('bottomwear', bw_front), ('legwear', lg)):
        e = entries[name]
        x, y = int(e['x']), int(e['y'])
        save_png(e['sprite'], c[y:y + int(e['height']), x:x + int(e['width'])])

    e_bw = entries['bottomwear']
    xb, yb, wb, hb = int(e_bw['x']), int(e_bw['y']), int(e_bw['width']), int(e_bw['height'])
    save_png('bottomwear_back', bw_back[yb:yb + hb, xb:xb + wb])
    back_entry = {
        'name': 'bottomwear_back',
        'sprite': 'bottomwear_back',
        'x': xb,
        'y': yb,
        'width': wb,
        'height': hb,
    }
    layers_list = [l for l in layout['layers'] if l['name'] != 'bottomwear_back']
    lg_idx = next(i for i, l in enumerate(layers_list) if l['name'] == 'legwear')
    layout['layers'] = layers_list[:lg_idx] + [back_entry] + layers_list[lg_idx:]
    print('thighs moved to legwear: %d px (+ bottomwear_back behind legwear)' % int((move > 0.5).sum()))


def split_ribbons(layout, w, h):
    """Moves the ribbons out of bottomwear into ribbon_<n> layers and inpaints what was under them."""
    entries = layout['layers']
    index = next(i for i, e in enumerate(entries) if e['name'] == 'bottomwear')
    entry = entries[index]
    path = os.path.join(LAYER_DIR, entry['sprite'] + '.png')
    img8 = np.asarray(Image.open(path).convert('RGBA'))
    img = img8.astype(np.float32) / 255.0
    bx, by = int(entry['x']), int(entry['y'])
    bw_h, bw_w = img8.shape[:2]
    yy, xx = np.mgrid[0:bw_h, 0:bw_w]
    hsv = cv2.cvtColor(np.ascontiguousarray(img8[..., :3]), cv2.COLOR_RGB2HSV)
    sat, val = hsv[..., 1].astype(int), hsv[..., 2].astype(int)
    y_r1_top, y_r1_bot, y_skirt_top = ribbon1_curves(bw_h, bw_w)

    masks = ribbon_masks(img8)
    new_entries = []
    for n, (pts, m) in enumerate(zip(RIBBON_PATHS, masks), 1):
        ribbon = img.copy()
        if n == 1:
            r1_rgb8 = img8[..., :3].copy()
            bad_r1_px = ((xx >= 92) & (xx <= 210)
                         & ((sat < 96) | (val < 65) | (yy >= y_r1_bot - 0.8) | (yy <= y_r1_top + 0.8)))
            r1_rgb8 = cv2.inpaint(r1_rgb8, bad_r1_px.astype(np.uint8) * 255, 3, cv2.INPAINT_TELEA)
            on_edge = np.clip((xx - 90.0) / 4.0, 0.0, 1.0) * np.maximum(
                np.clip(1.0 - (yy - y_r1_top) / 1.8, 0.0, 1.0),
                np.clip(1.0 - (y_r1_bot - yy) / 1.8, 0.0, 1.0),
            )
            ribbon[..., :3] = ((r1_rgb8.astype(np.float32) / 255.0) * on_edge[..., None]
                               + ribbon[..., :3] * (1.0 - on_edge[..., None]))
        ribbon[..., 3] *= m
        name = 'ribbon_%d' % n
        e, crop = crop_entry(name, ribbon, img.shape[1], img.shape[0])
        e['x'] += bx
        e['y'] += by
        e['joints'] = [float(pts[0][0] + bx), float(pts[0][1] + by), float(pts[-1][0] + bx), float(pts[-1][1] + by)]
        save_png(name, crop)
        new_entries.append(e)

    # First inpaint ribbons 2..5
    union_other = np.max(np.stack(masks[1:]), axis=0)
    hole = cv2.dilate((union_other > 0.02).astype(np.uint8) * 255, np.ones((3, 3), np.uint8))
    rgb8 = img8[..., :3].copy()
    unknown = (img8[..., 3] < 128).astype(np.uint8) * 255
    rgb8 = cv2.inpaint(rgb8, unknown, 3, cv2.INPAINT_TELEA)
    fill_rgb = cv2.inpaint(rgb8, hole, 5, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    fill_a = cv2.inpaint(img8[..., 3].copy(), hole, 5, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    use = (hole > 0)[..., None]
    out = np.where(use, np.dstack([fill_rgb, fill_a]), img)

    # Then cleanly reconstruct the upper-left skirt lobe and open air for ribbon_1
    c_upper_1d = np.zeros((bw_w, 3), dtype=np.float32)
    c_lower_1d = np.zeros((bw_w, 3), dtype=np.float32)
    c_rim_1d = np.zeros((bw_w, 3), dtype=np.float32)
    c_edge_1d = np.zeros((bw_w, 3), dtype=np.float32)
    for col in range(bw_w):
        yt = float(y_r1_top[0, col])
        yb = float(y_r1_bot[0, col])
        yst = float(y_skirt_top[0, col])
        if 118 <= col <= 180:
            ya = int(np.clip(round(yt - 4.5), round(yst + 3.0), bw_h - 1))
            c_upper_1d[col] = img[ya, col, :3]
        elif col < 118:
            yb_s = int(np.clip(round(max(yst + 5.0, yb + 4.5)), 0, bw_h - 1))
            c_upper_1d[col] = img[yb_s, col, :3]
        else:
            c_upper_1d[col] = img[int(round(y_r1_top[0, 178] - 4.5)), 178, :3]

        yb_l = int(np.clip(round(yb + 4.5), 0, bw_h - 1))
        c_lower_1d[col] = img[yb_l, col, :3]

        col_ref = col if (col <= 93 or col >= 116) else (92 if col < 104 else 118)
        yst_ref = float(y_skirt_top[0, col_ref])
        c_rim_1d[col] = img[int(np.clip(round(yst_ref + 2.0), 0, bw_h - 1)), col_ref, :3]
        c_edge_1d[col] = img[int(np.clip(round(yst_ref + 0.5), 0, bw_h - 1)), col_ref, :3]

    c_upper_1d = cv2.GaussianBlur(c_upper_1d[None, :, :], (25, 1), 6.0)[0]
    c_lower_1d = cv2.GaussianBlur(c_lower_1d[None, :, :], (25, 1), 6.0)[0]
    c_rim_1d = cv2.GaussianBlur(c_rim_1d[None, :, :], (19, 1), 5.0)[0]
    c_edge_1d = cv2.GaussianBlur(c_edge_1d[None, :, :], (19, 1), 5.0)[0]

    dy_from_top = yy - y_skirt_top
    w_edge = np.clip(1.0 - dy_from_top / 1.2, 0.0, 1.0)[..., None]
    w_rim = (np.clip(dy_from_top / 1.2, 0.0, 1.0) * np.clip((4.0 - dy_from_top) / 2.8, 0.0, 1.0))[..., None]
    w_low = np.clip((yy - (y_r1_bot - 1.0)) / 4.0, 0.0, 1.0)
    w_low = (w_low * w_low * (3.0 - 2.0 * w_low))[..., None]

    synth_rgb = c_upper_1d[None, :, :] * (1.0 - w_low) + c_lower_1d[None, :, :] * w_low
    synth_rgb = synth_rgb * (1.0 - w_rim) + c_rim_1d[None, :, :] * w_rim
    synth_rgb = synth_rgb * (1.0 - w_edge) + c_edge_1d[None, :, :] * w_edge

    w_hole = np.clip((yy - (y_r1_top - 4.0)) / 2.2, 0.0, 1.0) * np.clip(((y_r1_bot + 4.0) - yy) / 2.2, 0.0, 1.0)
    w_hole *= np.clip((xx - 5.0) / 2.0, 0.0, 1.0) * np.clip((210.5 - xx) / 3.0, 0.0, 1.0)
    skirt_edge_a = np.clip((yy - (y_skirt_top - 0.5)) / 1.2, 0.0, 1.0)
    open_air_corridor = ((xx >= 6) & (xx <= 112) & (yy < y_skirt_top - 0.5)
                         & (yy >= y_r1_top - 3.5) & (yy <= y_r1_bot + 3.0))
    out[..., :3] = synth_rgb * w_hole[..., None] + out[..., :3] * (1.0 - w_hole[..., None])
    out[..., 3] = skirt_edge_a * w_hole + out[..., 3] * (1.0 - w_hole)
    out[open_air_corridor, 3] = 0.0
    out[open_air_corridor, :3] = 0.0
    save_png(entry['sprite'], out)

    layout['layers'] = entries[:index + 1] + new_entries + entries[index + 1:]


def crop_entry(name, rgba, w, h):
    ys, xs = np.nonzero(rgba[..., 3] > 0.004)
    x0, x1 = max(0, xs.min() - 2), min(w, xs.max() + 3)
    y0, y1 = max(0, ys.min() - 2), min(h, ys.max() + 3)
    return {'name': name, 'sprite': name, 'x': int(x0), 'y': int(y0),
            'width': int(x1 - x0), 'height': int(y1 - y0)}, rgba[y0:y1, x0:x1]


def save_png(name, rgba):
    rgba = rgba.copy()
    rgba[..., :3] *= rgba[..., 3:4] > 0
    path = os.path.join(LAYER_DIR, name + '.png')
    Image.fromarray((np.clip(rgba, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(path)
    ensure_meta(path, META_TEMPLATE, sprite_id=uuid.uuid4().hex)


def stray_hair_from_title(w, h):
    """Wind-blown hair strands that CharacterTitle.png's cutout dropped, matted out of TITLE.png against an
    inpainted estimate of the blurred city background. Returns layout-space RGBA (only outside the cutout)."""
    if not (os.path.exists(TITLE_FULL_PATH) and os.path.exists(CUTOUT_PATH)):
        return None
    title = np.asarray(Image.open(TITLE_FULL_PATH).convert('RGB'))
    cut = np.asarray(Image.open(CUTOUT_PATH).convert('RGBA'))
    if cut.shape[:2] != (h, w):
        return None
    ox, oy = CHARACTER_IN_TITLE
    tc = np.ascontiguousarray(title[oy:oy + h, ox:ox + w])
    tf = tc.astype(np.float32)
    cut_a = cut[..., 3].astype(np.float32) / 255.0
    lum = tf.mean(axis=2)
    r, g, b = tf[..., 0], tf[..., 1], tf[..., 2]

    region = polygon_mask([STRAY_HAIR_POLY], w, h) > 0.5
    cool = (b >= r + 2) & (np.abs(g - (r + b) / 2) < 14)
    cand = region & (cut_a < 0.98) & (lum > 100) & cool
    hole = (cv2.dilate(cand.astype(np.uint8), np.ones((5, 5), np.uint8)) > 0) | (cut_a > 0.02)
    bg = cv2.inpaint(tc, hole.astype(np.uint8) * 255, 9, cv2.INPAINT_TELEA)
    bg = cv2.GaussianBlur(bg, (9, 9), 0).astype(np.float32)

    hair_c = np.array(STRAY_HAIR_RGB, np.float32)
    a = np.clip(((tf - bg) * (hair_c - bg)).sum(axis=2) / (((hair_c - bg) ** 2).sum(axis=2) + 1e-3), 0.0, 1.0)
    a *= region * np.clip((b - r + 4) / 8, 0.0, 1.0) * np.clip((16 - np.abs(g - (r + b) / 2)) / 6, 0.0, 1.0)
    a = cv2.medianBlur((a * 255).astype(np.uint8), 3).astype(np.float32) / 255.0
    # The painted strands are opaque; matting only loses coverage where the background is bright.
    a = np.clip((a - 0.18) / 0.37, 0.0, 1.0)
    a = a * a * (3.0 - 2.0 * a)

    count, labels, stats, _ = cv2.connectedComponentsWithStats((a > 0.3).astype(np.uint8), connectivity=8)
    keep = np.zeros((h, w), bool)
    for i in range(1, count):
        cw, ch, area = stats[i, cv2.CC_STAT_WIDTH], stats[i, cv2.CC_STAT_HEIGHT], stats[i, cv2.CC_STAT_AREA]
        if area >= 15 and not (cw <= 6 and ch >= 15):  # building edges in the background are thin vertical bars
            keep |= labels == i
    keep = cv2.dilate(keep.astype(np.uint8), np.ones((3, 3), np.uint8)) > 0
    a = cv2.GaussianBlur((a * keep).astype(np.float32), (3, 3), 0)

    fg = np.clip(bg + (tf - bg) / np.maximum(a, 0.25)[..., None], 0.0, 255.0)
    shade = np.clip(fg.mean(axis=2) / hair_c.mean(), 0.45, 1.05)
    rgb = np.clip(hair_c[None, None, :] * shade[..., None], 0.0, 255.0) / 255.0
    return np.dstack([rgb, a * (1.0 - cut_a)]).astype(np.float32)


def separate_hair_from_clothes(layout, layers, w, h):
    """Peel the silvery-white hair cleanly away from the head, neck, collar, and dark navy blazer shoulders."""
    by_name = {l['entry']['name']: l for l in layers}
    if not all(k in by_name for k in ('back hair', 'front hair', 'handwear-l', 'topwear', 'face', 'neck', 'ears-r', 'ears-l')):
        return

    comp_f = composite(layers, w, h)
    comp8 = (np.clip(comp_f, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    lum = comp8[..., :3].mean(axis=2)
    rb = (comp_f[..., 0] - comp_f[..., 2]) * 255.0
    alpha = comp_f[..., 3]
    yy, xx = np.mgrid[0:h, 0:w]

    def place_full(name):
        l = by_name[name]
        e, im = l['entry'], l['img']
        c = np.zeros((h, w, 4), dtype=np.float32)
        x, y = int(e['x']), int(e['y'])
        ih, iw = im.shape[:2]
        c[y:y + ih, x:x + iw] = im
        return c

    hw = place_full('handwear-l')
    tw = place_full('topwear')

    canvas_lo, _, records = read_psd_layers(PSD_PATH)
    canvas_hi = int(layout['psdCanvas'])
    ox, oy = int(layout['psdOffsetX']), int(layout['psdOffsetY'])
    psd_by_name = {r['name']: r for r in records}

    def psd_layer(name):
        rec = psd_by_name.get(name)
        if rec is None or rec['image'] is None:
            return np.zeros((h, w, 3), np.float32), np.zeros((h, w), np.float32)
        rgb, a = upscale_layer(rec, canvas_lo, canvas_hi / canvas_lo, canvas_hi)
        return rgb[oy:oy + h, ox:ox + w], a[oy:oy + h, ox:ox + w]

    fc_rgb, fc_a = psd_layer('face')
    fh_rgb, fh_a = psd_layer('front hair')
    bh_rgb, bh_a = psd_layer('back hair')
    er_rgb, er_a = psd_layer('ears-r')
    el_rgb, el_a = psd_layer('ears-l')
    nk_rgb, nk_a = psd_layer('neck')

    def clean_psd_skin(rgb, a, ref_mask, min_lum=155.0):
        shift = (comp_f[..., :3][ref_mask] - rgb[ref_mask]).mean(axis=0)
        c_rgb = np.clip(rgb + shift, 0.0, 1.0)
        rgb8 = (c_rgb * 255.0).astype(np.uint8)
        valid = (a > 0.65) & (rgb8.mean(axis=2) >= min_lum)
        inp = cv2.inpaint(rgb8, (~valid).astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA)
        inp = cv2.GaussianBlur(inp, (3, 3), 0).astype(np.float32) / 255.0
        return np.where(valid[..., None], c_rgb, inp)

    skin_ref = (fc_a > 0.8) & (fh_a < 0.05) & (rb > -4.0) & (lum > 150) & (yy >= 75) & (yy <= 112)
    clean_fc_rgb = clean_psd_skin(fc_rgb, fc_a, skin_ref, 165.0)
    clean_er_rgb = clean_psd_skin(er_rgb, er_a, (er_a > 0.5) & (rb > -4.0) & (lum > 140), 150.0)
    clean_el_rgb = clean_psd_skin(el_rgb, el_a, (el_a > 0.5) & (rb > -4.0) & (lum > 140), 150.0)
    clean_nk_rgb = clean_psd_skin(nk_rgb, nk_a, (nk_a > 0.7) & (rb > -4.0) & (lum > 140) & (yy >= 98) & (yy <= 122), 155.0)

    # 1. Clean face, ears, and neck (zero hair streaks, zero dark border halo)
    cranium_top = 42.0 + 0.022 * ((xx - 291.0) ** 2)
    jaw_r_pts = np.array([(0, 318.0), (55, 320.0), (75, 321.0), (92, 318.5), (98, 316.0), (104, 312.5), (110, 306.5), (116, 299.5), (121, 293.5), (200, 293.5)], dtype=np.float32)
    jaw_l_pts = np.array([(0, 260.0), (60, 258.0), (75, 256.5), (90, 258.0), (96, 265.0), (100, 268.0), (108, 274.5), (116, 284.5), (121, 290.0), (200, 290.0)], dtype=np.float32)
    x_jaw_r = np.interp(np.arange(h, dtype=np.float32), jaw_r_pts[:, 0], jaw_r_pts[:, 1])[:, None]
    x_jaw_l = np.interp(np.arange(h, dtype=np.float32), jaw_l_pts[:, 0], jaw_l_pts[:, 1])[:, None]
    fc_skull_mask = np.clip((x_jaw_r + 0.5 - xx) / 1.2, 0.0, 1.0) * np.clip((xx - (x_jaw_l - 0.5)) / 1.2, 0.0, 1.0) * np.clip((yy - cranium_top) / 2.5, 0.0, 1.0)
    temple_bridge = np.clip((xx - (x_jaw_l - 0.5)) / 1.2, 0.0, 1.0) * np.clip((269.0 - xx) / 1.2, 0.0, 1.0) * np.clip((yy - 68.0) / 2.0, 0.0, 1.0) * np.clip((96.0 - yy) / 2.0, 0.0, 1.0)
    clean_fc_a = np.maximum(fc_a * fc_skull_mask, temple_bridge * fc_skull_mask)
    clean_fc_a = np.where(clean_fc_a > 0.15, clean_fc_a, 0.0)

    eye_r_box = (xx >= 269) & (xx <= 295) & (yy >= 68) & (yy <= 83)
    eye_l_box = (xx >= 305) & (xx <= 325) & (yy >= 74) & (yy <= 89)
    nose_mouth_box = (xx >= 285) & (xx <= 308) & (yy >= 85) & (yy <= 108)
    features_guard = eye_r_box | eye_l_box | nose_mouth_box

    hair_on_fc = (clean_fc_a > 0.01) & (~features_guard) & ((fh_a > 0.15) | (rb < -5.5) | (lum < 145) | (yy < 68) | (clean_fc_a < 0.85) | (xx <= 268))
    hair_on_fc_w = cv2.GaussianBlur(cv2.dilate(hair_on_fc.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(np.float32), (5, 5), 0)
    final_fc_rgb = clean_fc_rgb * hair_on_fc_w[..., None] + comp_f[..., :3] * (1.0 - hair_on_fc_w[..., None])

    clean_er_a = er_a * np.clip((260.0 - xx) / 1.2, 0.0, 1.0) * np.clip((yy - 72.0) / 2.0, 0.0, 1.0)
    clean_er_a = np.where(clean_er_a > 0.25, clean_er_a, 0.0)
    hair_on_er = (clean_er_a > 0.01) & ((rb < -5.0) | (lum < 145) | (xx >= 255) | (clean_er_a < 0.8))
    hair_on_er_w = cv2.GaussianBlur(cv2.dilate(hair_on_er.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(np.float32), (3, 3), 0)
    final_er_rgb = clean_er_rgb * hair_on_er_w[..., None] + comp_f[..., :3] * (1.0 - hair_on_er_w[..., None])

    clean_el_a = el_a * np.clip((323.5 - xx) / 1.2, 0.0, 1.0) * np.clip((yy - 74.0) / 2.0, 0.0, 1.0)
    clean_el_a = np.where(clean_el_a > 0.25, clean_el_a, 0.0)
    hair_on_el = (clean_el_a > 0.01) & ((rb < -5.0) | (lum < 145) | (clean_el_a < 0.8))
    hair_on_el_w = cv2.GaussianBlur(cv2.dilate(hair_on_el.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(np.float32), (3, 3), 0)
    final_el_rgb = clean_el_rgb * hair_on_el_w[..., None] + comp_f[..., :3] * (1.0 - hair_on_el_w[..., None])

    nk_bot_pts = np.array([(0, 102.0), (265, 104.0), (275, 118.0), (288, 128.0), (298, 106.0), (528, 106.0)], dtype=np.float32)
    y_nk_bot = np.interp(np.arange(w, dtype=np.float32), nk_bot_pts[:, 0], nk_bot_pts[:, 1])[None, :]
    nk_right_pts = np.array([(0, 298.0), (108, 297.5), (118, 294.0), (128, 290.0), (200, 290.0)], dtype=np.float32)
    x_nk_r = np.interp(np.arange(h, dtype=np.float32), nk_right_pts[:, 0], nk_right_pts[:, 1])[:, None]
    clean_nk_a = np.maximum(nk_a, ((xx >= 265) & (xx <= x_nk_r) & (yy >= 96) & (yy <= y_nk_bot)).astype(np.float32))
    clean_nk_a *= np.clip((xx - 265.0) / 1.5, 0.0, 1.0) * np.clip((x_nk_r + 0.5 - xx) / 1.5, 0.0, 1.0) * np.clip((y_nk_bot + 0.5 - yy) / 1.8, 0.0, 1.0)
    clean_nk_a = np.where(clean_nk_a > 0.2, clean_nk_a, 0.0)
    hair_on_nk = (clean_nk_a > 0.01) & ((rb < -4.5) | (lum < 150) | (xx <= 272) | (clean_nk_a < 0.85))
    hair_on_nk_w = cv2.GaussianBlur(cv2.dilate(hair_on_nk.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(np.float32), (5, 5), 0)
    final_nk_rgb = clean_nk_rgb * hair_on_nk_w[..., None] + comp_f[..., :3] * (1.0 - hair_on_nk_w[..., None])

    fc_clean = np.dstack([final_fc_rgb, clean_fc_a])
    er_clean = np.dstack([final_er_rgb, clean_er_a])
    el_clean = np.dstack([final_el_rgb, clean_el_a])
    nk_clean = np.dstack([final_nk_rgb, clean_nk_a])

    # Remove any cool silvery-white hair fringe pixels baked into facial feature sprites (eyebrows/eyelashes/nose)
    for feat_name in ('eyebrow-r', 'eyebrow-l', 'eyelash-r', 'eyelash-l', 'nose'):
        if feat_name in by_name:
            f_full = place_full(feat_name)
            f_lum = f_full[..., :3].mean(axis=2) * 255.0
            f_rb = (f_full[..., 0] - f_full[..., 2]) * 255.0
            f_full[..., 3] *= np.where((f_lum > 158.0) & (f_rb < -5.5), 0.0, 1.0)
            layer = by_name[feat_name]
            sprite = layer['entry']['sprite']
            new_entry, crop = crop_entry(feat_name, f_full, w, h)
            new_entry['sprite'] = sprite
            layer['entry'].update(new_entry)
            layer['img'] = crop
            save_png(sprite, crop)

    # 2. Clean hair silhouette and blazer/collar separation
    hs_arr = np.array(HAIR_SOLID_PTS, dtype=np.float32)
    y_solid = np.interp(np.arange(w, dtype=np.float32), hs_arr[:, 0], hs_arr[:, 1])[None, :]
    hw_arr = np.array(HAIR_WISP_OUTER_PTS, dtype=np.float32)
    y_wisp = np.interp(np.arange(w, dtype=np.float32), hw_arr[:, 0], hw_arr[:, 1])[None, :]
    y_hair_bot = np.maximum(y_solid, np.where((xx >= 150) & (xx <= 221), y_wisp, y_solid))

    ct_arr = np.array(CLOTH_TOP_PTS, dtype=np.float32)
    y_cloth_top = np.interp(np.arange(w, dtype=np.float32), ct_arr[:, 0], ct_arr[:, 1])[None, :]

    collar_m = polygon_mask([COLLAR_POLY], w, h)
    full_collar_m = polygon_mask([FULL_COLLAR_POLY], w, h)
    ucurl_hole = polygon_mask([UCURL_HOLE_POLY], w, h) * np.clip((105.0 - lum) / 30.0, 0.0, 1.0)
    forearm_m = np.maximum(polygon_mask([SLEEVE_POLY], w, h), hand_mask(comp_f, w, h))
    is_hand_cuff = (xx >= 232) & (xx <= 316) & (yy >= 142) & (yy <= 205) & ((forearm_m > 0.05) | (yy >= 148))

    solid_a = np.clip(((y_solid + 0.5) - yy) / 1.2, 0.0, 1.0)
    in_wisp_env = np.clip(((y_wisp + 0.5) - yy) / 1.2, 0.0, 1.0) * ((xx >= 150) & (xx <= 221)).astype(np.float32)
    wisp_a = in_wisp_env * np.clip((lum - 84.0) / 42.0, 0.0, 1.0)

    hair_a = np.maximum(solid_a, wisp_a)
    hair_a *= (1.0 - ucurl_hole)
    hair_a *= (1.0 - collar_m * (yy >= 98).astype(np.float32))
    hair_a = np.where((xx > 348) & (yy > 128), 0.0, hair_a)
    hair_a = np.where(is_hand_cuff, 0.0, hair_a)
    near_cloth_edge = (yy >= 98) & ((yy >= y_solid - 2.5) | (ucurl_hole > 0.05) | (collar_m > 0.05) | ((xx >= 220) & (xx <= 264) & (yy >= 112)))
    hair_a = np.where(near_cloth_edge, hair_a * np.clip((lum - 105.0) / 38.0, 0.0, 1.0), hair_a)

    # De-halo hair pixels near clothing / face boundaries so ZERO dark blazer/outline pixels remain in hair layers
    valid_h_src = (comp8[..., 3] > 180) & (hair_a > 0.6) & (lum >= 145) & (rb < -4.0)
    h_inp = cv2.inpaint(comp8[..., :3].copy(), (~valid_h_src).astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    dehalo_w = np.where(yy >= 88, np.clip((148.0 - lum) / 28.0, 0.0, 1.0), np.clip((125.0 - lum) / 28.0, 0.0, 1.0))
    clean_hair_rgb = h_inp * dehalo_w[..., None] + comp_f[..., :3] * (1.0 - dehalo_w[..., None])

    raw_bh_rgb_shift = (comp_f[..., :3][valid_h_src] - bh_rgb[valid_h_src]).mean(axis=0)
    clean_psd_bh_rgb = np.clip(bh_rgb + raw_bh_rgb_shift, 0.0, 1.0)
    bh_psd8 = (clean_psd_bh_rgb * 255.0).astype(np.uint8)
    valid_bh_psd = (bh_a > 0.65) & (bh_psd8.mean(axis=2) >= 145.0)
    bh_psd_inp = cv2.inpaint(bh_psd8, (~valid_bh_psd).astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    clean_psd_bh_rgb = np.where(valid_bh_psd[..., None], clean_psd_bh_rgb, bh_psd_inp)

    # Split hair into front hair (bangs/sideburns over face & neck) and back hair (drawn over blazer shoulders, behind face/ears/neck)
    fh_env = np.maximum(
        fh_a,
        polygon_mask([
            [(246, 62), (269, 62), (266, 120), (260, 134), (246, 138)],
            [(312, 58), (342, 58), (342, 115), (316, 115)],
        ], w, h),
    )
    on_head_skin = (clean_fc_a > 0.3) | (clean_er_a > 0.3) | (clean_el_a > 0.3) | (clean_nk_a > 0.3)
    is_hair_over_skin = np.clip((-3.5 - rb) / 4.5, 0.0, 1.0) * np.clip((lum - 130.0) / 30.0, 0.0, 1.0)
    fh_vis_mask = np.where(on_head_skin, np.maximum(fh_a * np.clip((-2.5 - rb) / 4.5, 0.0, 1.0), is_hair_over_skin), 1.0)
    fh_vis_mask = np.where(features_guard, fh_vis_mask * np.clip((71.0 - yy) / 3.0, 0.0, 1.0), fh_vis_mask)
    final_fh_a = alpha * hair_a * np.clip(fh_env * 1.3, 0.0, 1.0) * fh_vis_mask
    final_fh_a = np.where(final_fh_a > 0.05, final_fh_a, 0.0)
    fh_clean = np.dstack([clean_hair_rgb, final_fh_a])

    # Because back hair is drawn BELOW neck/ears/face and ABOVE topwear/handwear-l, it can be 100% solid behind the head/neck!
    behind_skin = on_head_skin & (final_fh_a < 0.5)
    final_bh_rgb = np.where(behind_skin[..., None], clean_psd_bh_rgb, clean_hair_rgb)
    head_fill_a = polygon_mask([[(255, 38), (325, 38), (328, 108), (298, 128), (260, 125)]], w, h)
    final_bh_a = np.maximum(alpha * hair_a, head_fill_a * hair_a)
    bh_clean = np.dstack([final_bh_rgb, final_bh_a])

    stray = stray_hair_from_title(w, h)
    if stray is not None:
        sa = stray[..., 3:4]
        ba = bh_clean[..., 3:4]
        out_a = ba + sa * (1.0 - ba)
        bh_clean[..., :3] = np.where(
            out_a > 1e-4,
            (bh_clean[..., :3] * ba + stray[..., :3] * sa * (1.0 - ba)) / np.maximum(out_a, 1e-4),
            bh_clean[..., :3],
        )
        bh_clean[..., 3:4] = out_a

    # 3. Reconstruct continuous static blazer and shirt collar underneath the hair
    valid_b_src = (
        (comp8[..., 3] > 180)
        & (yy >= y_solid)
        & (yy <= 220)
        & (lum >= 38)
        & (lum < 72)
        & (collar_m < 0.05)
        & (~is_hand_cuff)
    ) | ((ucurl_hole > 0.3) & (lum < 85))
    b_inp = cv2.inpaint(comp8[..., :3].copy(), (~valid_b_src).astype(np.uint8) * 255, 9, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    b_smooth = cv2.GaussianBlur(b_inp, (5, 5), 0)

    valid_c_src = (comp8[..., 3] > 180) & (collar_m > 0.3) & (yy >= 102) & (yy <= 150) & ((lum >= 105) | ((xx >= 274) & (xx <= 296)))
    c_inp = cv2.inpaint(comp8[..., :3].copy(), (~valid_c_src).astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    collar_rgb = np.where(((collar_m > 0.2) & ((lum >= 105) | ((xx >= 274) & (xx <= 296))))[..., None], comp_f[..., :3], c_inp)

    shoulder_hair_remnant = (((xx >= 120) & (xx <= 272)) | ((xx >= 298) & (xx <= 355))) & (yy <= np.maximum(y_hair_bot + 3.0, y_cloth_top + 4.0)) & (lum >= 72) & (full_collar_m < 0.2)
    is_dark_outline = (yy >= y_solid - 1.5) & (yy <= y_hair_bot + 1.5) & (lum < 72) & (full_collar_m < 0.05)
    replace_blazer = ((hair_a > 0.02) | is_dark_outline | (yy < y_solid + 1.5) | shoulder_hair_remnant) & (full_collar_m < 0.5) & (yy <= np.maximum(y_hair_bot + 3.0, 148.0)) & (~is_hand_cuff)
    under_hair_w = cv2.GaussianBlur(replace_blazer.astype(np.float32), (3, 3), 0) * (1.0 - full_collar_m)
    cloth_target_rgb = b_smooth * under_hair_w[..., None] + comp_f[..., :3] * (1.0 - under_hair_w[..., None])
    cloth_target_rgb = collar_rgb * full_collar_m[..., None] + cloth_target_rgb * (1.0 - full_collar_m[..., None])

    cloth_edge_a = np.clip((yy - (y_cloth_top - 0.5)) / 1.5, 0.0, 1.0) * np.maximum(
        alpha, ((xx >= 210) & (xx <= 345) & (yy >= y_cloth_top) & (yy <= 165)).astype(np.float32)
    )
    w_tw_x = np.clip((xx - 204.0) / 8.0, 0.0, 1.0)
    w_hw_x = 1.0 - w_tw_x

    hw_clean = hw.copy()
    tw_clean = tw.copy()
    zone_bot = np.maximum(y_hair_bot + 3.5, 152.0)
    for arr, wx in ((hw_clean, w_hw_x), (tw_clean, w_tw_x)):
        above = (yy < y_cloth_top - 0.5) & (yy < 180)
        arr[above, 3] = 0.0
        arr[above, :3] = 0.0
        zone = (yy >= y_cloth_top - 0.5) & (yy <= zone_bot) & (xx >= 118) & (xx <= 355) & (~is_hand_cuff)
        new_a = cloth_edge_a * wx
        arr[..., 3] = np.where(zone, new_a, arr[..., 3])
        arr[..., :3] = np.where(zone[..., None], cloth_target_rgb, arr[..., :3])

    for name, full_rgba in (
        ('back hair', bh_clean),
        ('front hair', fh_clean),
        ('handwear-l', hw_clean),
        ('topwear', tw_clean),
        ('neck', nk_clean),
        ('ears-r', er_clean),
        ('ears-l', el_clean),
        ('face', fc_clean),
    ):
        layer = by_name[name]
        sprite = layer['entry']['sprite']
        new_entry, crop = crop_entry(name, full_rgba, w, h)
        new_entry['sprite'] = sprite
        layer['entry'].update(new_entry)
        layer['img'] = crop
        save_png(sprite, crop)


def main():
    layout_path = os.path.join(LAYER_DIR, 'layout.json')
    layout = json.load(open(layout_path))
    if any(l['name'] in FOREARM_NAMES or l['name'].startswith('ribbon_') for l in layout['layers']):
        print('forearm / ribbons already split; rerun build_title_live_layers.py to rebuild from scratch')
        return
    w, h = int(layout['width']), int(layout['height'])
    layers = load_layers(layout)

    full_comp = composite(layers, w, h)
    mask = np.maximum(polygon_mask([SLEEVE_POLY], w, h), hand_mask(full_comp, w, h))

    separate_hair_from_clothes(layout, layers, w, h)

    no_hair_layers = [l for l in layers if l['entry']['name'] not in ('back hair', 'front hair')]
    comp = composite(no_hair_layers, w, h)

    forearm = comp.copy()
    forearm[..., 3] *= mask

    for layer in layers:
        e, img = layer['entry'], layer['img']
        x, y = int(e['x']), int(e['y'])
        ih, iw = img.shape[:2]
        sub = mask[y:y + ih, x:x + iw]
        if sub.max() <= 0.0 or e['name'] not in ('topwear', 'handwear-l'):
            continue
        img[:sub.shape[0], :sub.shape[1], 3] *= 1.0 - sub
        save_png(e['sprite'], img)

    under = composite(no_hair_layers, w, h)
    hole = ((mask > 0.02) & (under[..., 3] < comp[..., 3] - 0.02)).astype(np.uint8) * 255
    hole = cv2.dilate(hole, np.ones((3, 3), np.uint8))
    rgb8 = (np.clip(under[..., :3], 0, 1) * 255).astype(np.uint8)
    a8 = (np.clip(under[..., 3], 0, 1) * 255).astype(np.uint8)
    known = a8 > 128
    # Smear colours outward first so transparent pixels don't inpaint as black.
    rgb_ext = rgb8.copy()
    unknown = (~known).astype(np.uint8) * 255
    rgb_ext = cv2.inpaint(rgb_ext, unknown, 3, cv2.INPAINT_TELEA)
    fill_rgb = cv2.inpaint(rgb_ext, hole, 7, cv2.INPAINT_TELEA).astype(np.float32) / 255.0
    fill_a = cv2.inpaint(a8, hole, 7, cv2.INPAINT_TELEA).astype(np.float32) / 255.0

    top_rgb, top_a = psd_topwear(layout, w, h)
    if top_rgb is not None:
        # Prevent any hair remnants in PSD topwear from entering forearm_fill
        top_lum = top_rgb.mean(axis=2) * 255.0
        collar_m = polygon_mask([COLLAR_POLY], w, h)
        hair_in_top = (top_lum > 105.0) & (collar_m < 0.2)
        top_rgb = np.where(hair_in_top[..., None], fill_rgb, top_rgb)
        ring = (cv2.dilate(hole, np.ones((9, 9), np.uint8)) > 0) & (hole == 0) & known & (top_a > 0.9)
        if ring.sum() > 32:
            top_rgb = np.clip(top_rgb + (under[..., :3][ring] - top_rgb[ring]).mean(axis=0), 0.0, 1.0)
        use = cv2.GaussianBlur(((top_a > 0.9) & (hole > 0)).astype(np.float32), (5, 5), 0)[..., None]
        fill_rgb = top_rgb * use + fill_rgb * (1.0 - use)
        fill_a = np.maximum(fill_a, top_a * use[..., 0])
    region = cv2.GaussianBlur(cv2.dilate((mask > 0.02).astype(np.uint8) * 255, np.ones((5, 5), np.uint8)),
                              (5, 5), 0).astype(np.float32) / 255.0
    fill = np.dstack([fill_rgb, fill_a * region])

    fill_entry, fill_crop = crop_entry('forearm_fill', fill, w, h)
    arm_entry, arm_crop = crop_entry('forearm', forearm, w, h)
    save_png('forearm_fill', fill_crop)
    save_png('forearm', arm_crop)

    bh_entry = next(l for l in layout['layers'] if l['name'] == 'back hair')
    fh_entry = next(l for l in layout['layers'] if l['name'] == 'front hair')
    base_entries = [l for l in layout['layers']
                    if l['name'] not in FOREARM_NAMES and l['name'] not in ('back hair', 'front hair')]
    tw_idx = next((i for i, l in enumerate(base_entries) if l['name'] == 'topwear'), len(base_entries) - 1)
    # Place back hair right after forearm_fill (above topwear/handwear-l so shoulder hair drapes over blazer,
    # and below neck/ears/face so solid hair behind the head never covers the face!), and front hair right before forearm!
    layout['layers'] = (base_entries[:tw_idx + 1]
                        + [fill_entry, bh_entry]
                        + base_entries[tw_idx + 1:] + [fh_entry, arm_entry])
    move_thighs_to_legwear(layout, w, h)
    split_ribbons(layout, w, h)
    with open(layout_path, 'w') as f:
        json.dump(layout, f, indent=2)
    print('forearm', arm_entry, 'fill', fill_entry)


if __name__ == '__main__':
    main()
