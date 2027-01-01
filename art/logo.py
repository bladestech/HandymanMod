"""The Handyman logo: an H that turns from one machine into the next, and the rest of the name in steel plate.

The H is LG1.sculta. The other letters are LG2.sculta, which this script writes. Both are weathered like every other
model and photographed by the game engine.

  python art/logo.py letters                         writes art/LG2.sculta
  .\\art\\models.ps1 -Only LG1,LG2                     builds and paints both
  .\\test-mod.ps1 -Trial icons1 -Suite Icons -Graphics
  python art/logo.py run/icons1/data/Mods/Z_Lab      writes art/logo, the website images and the app icon
"""
import sys
from pathlib import Path

# Outline, holes, bolts and width of each letter, 1000 mm tall with a 240 mm stroke.
LETTERS = {
    'A': ([(0, 0), (0, 860), (140, 1000), (500, 1000), (640, 860), (640, 0), (400, 0), (400, 240), (240, 240), (240, 0)],
          [[(240, 450), (400, 450), (400, 780), (240, 780)]], [(120, 90), (520, 90), (120, 830), (520, 830), (120, 345), (520, 345)], 640),
    'N': ([(0, 0), (0, 1000), (240, 1000), (450, 520), (450, 1000), (690, 1000), (690, 0), (450, 0), (240, 480), (240, 0)],
          [], [(120, 90), (570, 90), (120, 910), (570, 910)], 690),
    'D': ([(0, 0), (0, 1000), (500, 1000), (640, 860), (640, 140), (500, 0)],
          [[(240, 220), (400, 220), (400, 780), (240, 780)]], [(120, 110), (120, 890), (520, 170), (520, 830), (120, 500), (520, 500)], 640),
    'Y': ([(225, 0), (225, 400), (0, 1000), (250, 1000), (345, 690), (440, 1000), (690, 1000), (465, 400), (465, 0)],
          [], [(345, 90), (345, 440), (130, 910), (560, 910)], 690),
    'M': ([(0, 0), (0, 1000), (240, 1000), (440, 600), (640, 1000), (880, 1000), (880, 0), (640, 0), (640, 480), (510, 200), (370, 200), (240, 480), (240, 0)],
          [], [(120, 90), (760, 90), (120, 910), (760, 910), (440, 300)], 880)}


def area(q): return sum(a[0]*b[1]-b[0]*a[1] for a, b in zip(q, q[1:]+q[:1]))
def grow(q, d):
    """Moves every edge outward by d, keeping the corners sharp."""
    q = q if area(q) > 0 else q[::-1]; out = []
    def normal(u, v):
        x, y = v[0]-u[0], v[1]-u[1]; n = (x*x+y*y)**.5; return y/n, -x/n
    for k, b in enumerate(q):
        m, n = normal(q[k-1], b), normal(b, q[(k+1) % len(q)]); s = d/(1+m[0]*n[0]+m[1]*n[1])
        out.append((b[0]+s*(m[0]+n[0]), b[1]+s*(m[1]+n[1])))
    return out


def letters(path, start=640, space=90):
    o = ['# The rest of the name, for the logo only: A N D Y M A N cut from heavy plate and bolted to two rails.', '# Written by art/logo.py.',
         'units("mm")', 'def front(pts,y0,y1) = extrude2d(pts,-y1,-y0) | rot(90,0,0)']
    x = start
    for i, ch in enumerate('ANDYMAN'):
        outline, holes, bolts, width = LETTERS[ch]
        text = lambda q: '['+','.join('(%d,%d)' % (a+x, b) for a, b in q)+']'
        def plate(d, y0, y1, edge):
            cuts = ''.join(' | cut(front(%s,-400,400))' % text(grow(h, -d)) for h in holes)
            return 'front(%s,%d,%d)%s | bevel(all,%d,2)' % (text(grow(outline, d)), y0, y1, cuts, edge)
        o += ['Back%d%s = %s | black()' % (i, ch, plate(0, -90, 110, 8)), 'Face%d%s = %s | cream()' % (i, ch, plate(-22, -122, -70, 9)),
              'Bolts%d%s = [cyl(21,16,6,axis="y",at=(x,-128,z)) for (x,z) in %s] | steel()' % (i, ch, text(bolts)),
              'Washers%d%s = [cyl(31,6,20,axis="y",at=(x,-123,z)) for (x,z) in %s] | steel()' % (i, ch, text(bolts))]
        x += width+space
    end = x-space
    o.append('Rails = [box(%d,60,70) | bevel(all,6) | move(%g,140,z) for z in [180,820]] | galv()' % (end-300, (end+300)/2))
    path.write_text('\n'.join(o)+'\n', encoding='utf-8', newline='\n')


def cutout(src, name):
    """Two photographs, on black and on white, give clean transparency."""
    import numpy as np
    from PIL import Image
    b, w = [np.asarray(Image.open(src/f'{name}_{c}.png').convert('RGB')).astype(np.float32)/255 for c in ('black', 'white')]
    a = np.clip(1-(w-b).max(2), 0, 1); a[a < .02] = 0
    rgb = np.clip(b/np.maximum(a, .05)[..., None], 0, 1)**.86      # Lifted, because logos sit on dark pages.
    return Image.fromarray((np.dstack([rgb, a])*255+.5).astype(np.uint8), 'RGBA')


def crop(im): return im.crop(im.getchannel('A').getbbox())


def fit(im, w, h=None, room=0.):
    """Shrinks with colour weighted by coverage, so edges pick up no dark fringe. With h, centres it on a w by h canvas."""
    from PIL import Image
    k = w/im.width if h is None else min(w/im.width, h/im.height)*(1-room)
    small = im.convert('RGBa').resize((max(1, round(im.width*k)), max(1, round(im.height*k))), Image.LANCZOS).convert('RGBA')
    if h is None: return small
    out = Image.new('RGBA', (w, h)); out.paste(small, ((w-small.width)//2, (h-small.height)//2)); return out


def finish(src, out):
    from PIL import Image, ImageFilter
    out.mkdir(parents=True, exist_ok=True); media = Path('docs/media')
    mark, name, flat = crop(cutout(src, 'logo_mark')), cutout(src, 'logo_name'), cutout(src, 'logo_flat')
    # The H keeps its cast shadows. The join sits on the bare rails just after it.
    left, top, right, bottom = name.getchannel('A').getbbox(); cut = left+round((right-left)*.1745)
    flat.paste(name.crop((0, 0, cut, name.height)), (0, 0)); name = crop(flat)
    fit(mark, 1024, 1024, .04).save(out/'mark.png', optimize=True)
    fit(name, 2400).save(out/'name.png', optimize=True)
    fit(mark, 192, 192).save(media/'icon.png', optimize=True)
    fit(name, 640).save(media/'name.webp', quality=90)
    sharp = lambda z: fit(mark, z, z).filter(ImageFilter.UnsharpMask(.6, 70, 0)) if z < 64 else fit(mark, z, z)
    sizes = [256, 128, 64, 48, 32, 24, 16]; icons = [sharp(z) for z in sizes]
    icons[0].save('app/app.ico', sizes=[(z, z) for z in sizes], append_images=icons[1:])
    # The card shown when a link is shared: the name on a dark band over a real in-game photo.
    photo = Image.open(media/'gate_night.webp').convert('RGB'); photo = photo.resize((1280, round(photo.height*1280/photo.width)), Image.LANCZOS)
    card = Image.new('RGB', (1280, 640), '#10110f'); card.paste(photo.crop((0, 120, 1280, 510)), (0, 250))
    top = fit(name, 1130); card.paste(top, ((1280-top.width)//2, (250-top.height)//2), top); card.save(media/'share.jpg', quality=90)
    print('mark', mark.size, 'name', name.size)


if __name__ == '__main__':
    if sys.argv[1] == 'letters': letters(Path('art/LG2.sculta'))
    else: finish(Path(sys.argv[1]), Path('art/logo'))
