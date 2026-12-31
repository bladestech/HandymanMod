"""Painted markings and riveted plates, projected onto a model before it is weathered, so they chip and fade with the coat.

MARKS[model] = [(kind, content, (x, y, z), (w, h), face, colour)] in Sculta millimetres. Faces: front, back, left, right, top.
"""
import numpy as np
from scipy import ndimage as ndi
from PIL import Image, ImageDraw, ImageFont

CREAM, INK, AMBER = (.80, .76, .64), (.05, .05, .05), (.80, .55, .08)
FACES = {'front': ((1, 0, 0), (0, 1, 0), (0, 0, 1)), 'back': ((-1, 0, 0), (0, 1, 0), (0, 0, -1)), 'right': ((0, 0, -1), (0, 1, 0), (1, 0, 0)),
         'array': ((1, 0, 0), (0, np.sin(np.radians(12.5)), -np.cos(np.radians(12.5))), (0, np.cos(np.radians(12.5)), np.sin(np.radians(12.5)))),   # The solar table's slope.
         'left': ((0, 0, 1), (0, 1, 0), (-1, 0, 0)), 'top': ((1, 0, 0), (0, 0, -1), (0, 1, 0))}   # glTF axes: right, up, outward
MARKS = {
    'HX9': [('stencil', 'HX-9', (965, -378, 1475), (300, 100), 'front', CREAM), ('stencil', 'ISOLATOR', (0, -378, 884), (230, 46), 'front', AMBER),
            ('stripes', '', (0, -350, 56), (2700, 76), 'front', AMBER), ('stencil', 'HX-9', (1436, 0, 560), (440, 150), 'right', CREAM), ('stencil', 'HX-9', (-1436, 0, 560), (440, 150), 'left', CREAM),
            ('stencil', '1', (-1130, -378, 1540), (40, 42), 'front', CREAM), ('stencil', '2', (-1130, -378, 1190), (40, 42), 'front', CREAM), ('stencil', '3', (-1130, -378, 840), (40, 42), 'front', CREAM), ('stencil', '4', (-800, -378, 1365), (40, 42), 'front', CREAM), ('stencil', '5', (-800, -378, 1015), (40, 42), 'front', CREAM), ('stencil', '6', (800, -378, 1365), (40, 42), 'front', CREAM), ('stencil', '7', (800, -378, 1015), (40, 42), 'front', CREAM), ('stencil', '8', (1130, -378, 1365), (40, 42), 'front', CREAM), ('stencil', '9', (1130, -378, 1015), (40, 42), 'front', CREAM)],
    'HB6': [('stencil', 'HB-6', (-250, -413, 1520), (130, 42), 'front', CREAM), ('stripes', '', (0, -390, 70), (820, 60), 'front', AMBER), ('stencil', 'HB-6', (0, 388, 1640), (420, 140), 'back', CREAM),
            ('stencil', 'CELL 1', (-203, -354, 276), (170, 34), 'front', CREAM), ('stencil', 'CELL 2', (203, -354, 276), (170, 34), 'front', CREAM), ('stencil', 'CELL 3', (-203, -354, 696), (170, 34), 'front', CREAM), ('stencil', 'CELL 4', (203, -354, 696), (170, 34), 'front', CREAM), ('stencil', 'CELL 5', (-203, -354, 1116), (170, 34), 'front', CREAM), ('stencil', 'CELL 6', (203, -354, 1116), (170, 34), 'front', CREAM)],
    'HP2': [('stencil', 'HOME', (-120, -152, 160), (90, 30), 'front', CREAM), ('stencil', 'GRID', (-120, -152, -306), (90, 30), 'front', CREAM), ('stripes', '', (90, -152, -306), (250, 26), 'front', AMBER)],
    'HP9': [('stripes', '', (92, -131, -316), (170, 26), 'front', AMBER)],
    'HM07': [('stencil', 'HM-07', (-22, -129, -140), (130, 34), 'front', CREAM)],
    'HC5': [('print', 'HANDYMAN', (-15, -434, 768), (236, 40), 'front', (.16, .17, .17)), ('print', 'HC-5', (434, -40, 770), (190, 80), 'right', (.16, .17, .17))],
    'HH7': [('print', 'HANDYMAN', (-300, -182, 1574), (200, 32), 'front', (.16, .17, .17)), ('print', 'HH-7', (385, -189, 640), (92, 40), 'front', (.16, .17, .17)), ('print', 'HEAT PUMP', (461, 30, 1200), (172, 27), 'right', CREAM)],
    'HR6': [('print', 'HR-6', (-20, -391, 1700), (120, 26), 'front', (.79, .76, .65)), ('print', 'HANDYMAN', (0, -387, 1240), (300, 44), 'front', (.16, .17, .17))],
    'HR4': [('print', 'HR-4', (-300, -315, 650), (130, 30), 'front', (.79, .76, .65)), ('print', 'HANDYMAN', (-190, -310, 480), (300, 46), 'front', (.16, .17, .17)), ('print', 'DEEP FREEZE', (-190, -310, 424), (220, 28), 'front', (.16, .17, .17))],
    'HF4': [('print', 'HANDYMAN', (0, -357, 886), (320, 46), 'front', CREAM), ('print', 'HF-4', (391, 80, 1350), (300, 120), 'right', CREAM), ('print', 'FORCED WARM AIR', (391, 110, 1240), (320, 34), 'right', CREAM), ('print', 'GASOLINE', (-388, 60, 1400), (170, 34), 'left', AMBER)],
    'HS6': [('cells', '', (x, y*np.cos(np.radians(12.5))-33*np.sin(np.radians(12.5)), 610+y*np.sin(np.radians(12.5))+33*np.cos(np.radians(12.5))), (850, 1196), 'array', None) for x in (-940, 0, 940) for y in (-650, 650)]
           +[('stencil', 'HS-6', (1050, 758, 505), (210, 70), 'front', CREAM)],
    'HT8': [('stencil', 'DANGER', (0, -262, 1945), (250, 66), 'front', INK), ('stencil', 'HIGH VOLTAGE', (0, -262, 1868), (270, 44), 'front', INK), ('stencil', 'HT-8', (0, -262, 2120), (200, 70), 'front', CREAM), ('stencil', '25 kVA', (0, 540, 5560), (190, 70), 'back', CREAM)],
    'HL3': [('stencil', 'HL-3', (0, -84, 610), (74, 34), 'front', CREAM)],
    'HG30': [('stencil', 'HG-30', (1090, -372, 760), (330, 105), 'front', CREAM), ('stencil', '30 kVA', (-190, -330, 306), (260, 62), 'front', CREAM),
             ('stencil', 'DIESEL', (-745, -330, 306), (250, 62), 'front', AMBER), ('stripes', '', (392, -330, 306), (420, 62), 'front', AMBER),
             ('stencil', 'HG-30', (1404, 0, 1300), (420, 130), 'right', CREAM)],
}

def font(px, weight='Bold Condensed'):
    f = ImageFont.truetype('C:/Windows/Fonts/bahnschrift.ttf', int(px)); f.set_variation_by_name(weight); return f

def draw(kind, text, w, h, k=3):
    W, H = int(w*k), int(h*k); im = Image.new('L', (W, H), 0); d = ImageDraw.Draw(im)
    if kind == 'stripes':
        s = H*.75
        for i in range(-2, int(W/s)+2): d.polygon([(i*s*1.7, H), (i*s*1.7+s*.85, H), (i*s*1.7+s*.85+H*.7, 0), (i*s*1.7+H*.7, 0)], fill=255)
        return np.asarray(im, np.float32)/255
    px = H*1.25; f = font(px); b = d.textbbox((0, 0), text, font=f)
    while (b[2]-b[0] > W*.98 or b[3]-b[1] > H) and px > 8: px *= .96; f = font(px); b = d.textbbox((0, 0), text, font=f)
    x = (W-b[2]+b[0])/2-b[0]; y = (H-b[3]+b[1])/2-b[1]; d.text((x, y), text, font=f, fill=255)
    if kind == 'stencil':        # Bridges hold the loose centres of the plate's letters.
        for i, c in enumerate(text):
            if c in 'ABDOPQR0469e8': m = (d.textlength(text[:i], font=f)+d.textlength(text[:i+1], font=f))/2+x; d.rectangle([m-px*.026, 0, m+px*.026, H], fill=0)
    return np.asarray(im, np.float32)/255

def cells(P, N, col, at, w, h, face, nx=6, ny=10):
    """Monocrystalline cells: clipped corners, three busbars, fine fingers, each wafer a slightly different blue."""
    r, u, o = [np.array(v, float) for v in FACES[face]]; q = P-np.array([at[0], at[2], -at[1]])/1000; a = q@r*1000/w+.5; b = q@u*1000/h+.5
    m = (np.abs(a-.5) < .5) & (np.abs(b-.5) < .5) & (np.abs(q@o) < .012) & (N@o > .8); x = a[m]*nx; y = b[m]*ny; i = np.floor(x).astype(int); j = np.floor(y).astype(int); x = np.abs(x-i-.5); y = np.abs(y-j-.5)
    tone = np.random.default_rng(int(at[0]+at[1]*3) % 9999).random((nx+1, ny+1))[np.clip(i, 0, nx), np.clip(j, 0, ny)]
    wafer = np.clip((.485-np.maximum(x, y))/.012, 0, 1)*np.clip((.90-(x+y))/.016, 0, 1); f = (a[m]*nx-i); bus = np.clip(1-np.abs(np.abs(((f*3) % 1)-.5))/.050, 0, 1)
    blue = np.array([.020, .038, .098])*(.78+.55*tone)[:, None]+np.array([.004, .010, .030])*np.sin(b[m]*h*.9)[:, None]
    c = np.array([.42, .43, .44])*(1-wafer)[:, None]*.55+blue*wafer[:, None]; col[m] = c*(1-bus[:, None])+np.array([.62, .63, .64])*bus[:, None]

def paint(name, P, N, col, flat, fresh):
    """Lays markings over the coat. P and N are glTF metres. Returns coverage, so callers can treat fresh paint alike."""
    cover = np.zeros(len(P), np.float32)
    for kind, text, at, (w, h), face, colour in MARKS.get(name, []):
        if kind == 'cells': cells(P, N, col, at, w, h, face); continue
        r, u, o = [np.array(v, float) for v in FACES[face]]; c = np.array([at[0], at[2], -at[1]])/1000; q = P-c
        a, b, z = q@r*1000/w+.5, q@u*1000/h+.5, q@o
        m = (np.abs(a-.5) < .5) & (np.abs(b-.5) < .5) & (np.abs(z) < .05) & (N@o > .8) & flat
        if not m.any(): continue
        im = ndi.gaussian_filter(draw(kind, text, w, h), 1.1); s = ndi.map_coordinates(im, [(1-b[m])*im.shape[0]-.5, a[m]*im.shape[1]-.5], order=1, mode='constant')
        cover[m] = np.maximum(cover[m], s); ink = np.array(INK if fresh and colour == CREAM else colour); col[m] = col[m]*(1-s[:, None])+ink*s[:, None]
    return cover
