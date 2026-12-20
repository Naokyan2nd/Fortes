#!/usr/bin/env python3
"""Extract layers of 8-bit RGB PSDs (e.g. See-through output) into per-layer PNGs + layout.json.

Usage:
    python3 extract_psd_layers.py <psd> <out_dir> [--scale N]

layout.json lists layers bottom-to-top with rects in canvas pixels (top-left origin, after scaling).
"""
import argparse
import json
import os
import struct

import numpy as np
from PIL import Image


def _packbits_decode(data, expected):
    out = bytearray()
    i = 0
    n = len(data)
    while i < n and len(out) < expected:
        h = data[i]
        i += 1
        if h < 128:
            out += data[i:i + h + 1]
            i += h + 1
        elif h > 128:
            out += bytes([data[i]]) * (257 - h)
            i += 1
    return bytes(out[:expected])


def _decode_channel(blob, width, height):
    comp, = struct.unpack('>H', blob[:2])
    body = blob[2:]
    if width <= 0 or height <= 0:
        return None
    if comp == 0:
        return np.frombuffer(body[:width * height], dtype=np.uint8).reshape(height, width)
    if comp == 1:
        counts = struct.unpack('>%dH' % height, body[:2 * height])
        p = 2 * height
        rows = []
        for c in counts:
            rows.append(_packbits_decode(body[p:p + c], width))
            p += c
        return np.frombuffer(b''.join(rows), dtype=np.uint8).reshape(height, width)
    raise ValueError('Unsupported channel compression %d' % comp)


def read_psd_layers(path):
    with open(path, 'rb') as f:
        d = f.read()
    if d[:4] != b'8BPS':
        raise ValueError('Not a PSD')
    version, = struct.unpack('>H', d[4:6])
    _, canvas_h, canvas_w, depth, mode = struct.unpack('>HIIHH', d[12:26])
    if version != 1 or depth != 8 or mode != 3:
        raise ValueError('Only 8-bit RGB PSD v1 is supported')

    p = 26
    length, = struct.unpack('>I', d[p:p + 4])
    p += 4 + length
    length, = struct.unpack('>I', d[p:p + 4])
    p += 4 + length
    p += 4
    p += 4
    count, = struct.unpack('>h', d[p:p + 2])
    p += 2

    records = []
    for _ in range(abs(count)):
        top, left, bottom, right = struct.unpack('>iiii', d[p:p + 16])
        p += 16
        nch, = struct.unpack('>H', d[p:p + 2])
        p += 2
        channels = []
        for _ in range(nch):
            cid, clen = struct.unpack('>hI', d[p:p + 6])
            channels.append((cid, clen))
            p += 6
        p += 8
        opacity = d[p]
        flags = d[p + 2]
        p += 4
        extra_len, = struct.unpack('>I', d[p:p + 4])
        p += 4
        e = p
        p += extra_len
        mask_len, = struct.unpack('>I', d[e:e + 4])
        e += 4 + mask_len
        blend_len, = struct.unpack('>I', d[e:e + 4])
        e += 4 + blend_len
        name_len = d[e]
        name = d[e + 1:e + 1 + name_len].decode('utf-8', 'replace')
        records.append({
            'name': name,
            'rect': (left, top, right, bottom),
            'channels': channels,
            'opacity': opacity,
            'hidden': bool(flags & 2),
        })

    for rec in records:
        left, top, right, bottom = rec['rect']
        w, h = right - left, bottom - top
        planes = {}
        for cid, clen in rec['channels']:
            blob = d[p:p + clen]
            p += clen
            if cid in (-1, 0, 1, 2):
                planes[cid] = _decode_channel(blob, w, h)
        if w <= 0 or h <= 0:
            rec['image'] = None
            continue
        alpha = planes.get(-1)
        if alpha is None:
            alpha = np.full((h, w), 255, np.uint8)
        if rec['opacity'] < 255:
            alpha = (alpha.astype(np.uint16) * rec['opacity'] // 255).astype(np.uint8)
        rgba = np.dstack([planes[0], planes[1], planes[2], alpha])
        rec['image'] = Image.fromarray(rgba, 'RGBA')
    return canvas_w, canvas_h, records


def sanitize(name):
    return ''.join(c if c.isalnum() or c in '-_' else '_' for c in name.strip())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('psd')
    ap.add_argument('out_dir')
    ap.add_argument('--scale', type=float, default=1.0, help='Upscale factor (LANCZOS).')
    ap.add_argument('--pad', type=int, default=2, help='Transparent padding (px, after scale) around each layer.')
    args = ap.parse_args()

    canvas_w, canvas_h, records = read_psd_layers(args.psd)
    os.makedirs(args.out_dir, exist_ok=True)
    s = args.scale
    layout = {'canvasWidth': round(canvas_w * s), 'canvasHeight': round(canvas_h * s), 'layers': []}
    used = set()
    for rec in records:
        img = rec['image']
        if img is None or rec['hidden'] or img.getbbox() is None:
            continue
        left, top, _, _ = rec['rect']
        if s != 1.0:
            img = img.resize((max(1, round(img.width * s)), max(1, round(img.height * s))), Image.LANCZOS)
        pad = args.pad
        if pad > 0:
            padded = Image.new('RGBA', (img.width + pad * 2, img.height + pad * 2), (0, 0, 0, 0))
            padded.paste(img, (pad, pad))
            img = padded
        x = round(left * s) - pad
        y = round(top * s) - pad
        base = sanitize(rec['name'])
        fname = base
        i = 2
        while fname in used:
            fname = '%s_%d' % (base, i)
            i += 1
        used.add(fname)
        img.save(os.path.join(args.out_dir, fname + '.png'))
        layout['layers'].append({'name': rec['name'], 'file': fname, 'x': x, 'y': y, 'w': img.width, 'h': img.height})

    with open(os.path.join(args.out_dir, 'layout.json'), 'w') as f:
        json.dump(layout, f, indent=2)
    print('%s: %d layers -> %s' % (os.path.basename(args.psd), len(layout['layers']), args.out_dir))


if __name__ == '__main__':
    main()
