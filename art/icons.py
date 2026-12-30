"""Turns the icon photographs into 160 px inventory icons.

First: .\\test-mod.ps1 -Trial icons1 -Suite Icons -Graphics
Then:  python art/icons.py run/icons1/data/Mods/Z_Lab Handyman/UIAtlases/ItemIconAtlas
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter

src, dst = map(Path, sys.argv[1:3]); dst.mkdir(parents=True, exist_ok=True)
for f in sorted(src.glob('*_b.png')):
    name = f.name[:-6]
    b, w = [np.asarray(Image.open(p).convert('RGB')).astype(float)/255 for p in (f, src/(name+'_w.png'))]
    a = np.clip(1-(w-b).max(2), 0, 1); a[a < .02] = 0
    rgb = b/np.maximum(a, .05)[..., None]
    rgb = np.clip(rgb, 0, 1)**.92                      # Lifted a little, because slots are dark.
    # Shrink with colour weighted by coverage, so edges pick up no dark fringe.
    small = lambda x: np.asarray(Image.fromarray(x.astype(np.float32)).resize((152, 152), Image.LANCZOS))
    A = np.clip(small(a), 0, 1); C = np.dstack([small(rgb[..., i]*a) for i in range(3)])/np.maximum(A, .02)[..., None]
    im = Image.fromarray((np.dstack([np.clip(C, 0, 1), A])*255+.5).astype(np.uint8))
    im = Image.merge('RGBA', (*im.convert('RGB').filter(ImageFilter.UnsharpMask(1, 60, 2)).split(), im.getchannel('A')))
    out = Image.new('RGBA', (160, 160)); out.paste(im, (4, 4)); out.save(dst/(name+'.png'), optimize=True)
    print(name, im.getbbox())
