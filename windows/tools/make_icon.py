#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-2.0-or-later
"""Generates windows/ClaudeUsageTray/app.ico: a usage gauge in the accent colour (no third-party logo)."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 256
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle((8, 8, S - 8, S - 8), radius=56, fill=(32, 32, 32, 255))
w = 26
box = (44, 44, S - 44, S - 44)
d.arc(box, 0, 360, fill=(70, 70, 70, 255), width=w)
d.arc(box, -90, -90 + 250, fill=(217, 119, 87, 255), width=w)
d.ellipse((S / 2 - 20, S / 2 - 20, S / 2 + 20, S / 2 + 20), fill=(217, 119, 87, 255))
out = Path(__file__).resolve().parent.parent / "ClaudeUsageTray" / "app.ico"
img.save(out, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print(out)
