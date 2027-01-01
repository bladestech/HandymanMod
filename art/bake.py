"""Unwrap a Sculta GLB and bake weathered PBR maps from its real geometry.

Needs numpy, scipy and Pillow. Usage: bake.py in.glb outdir [size] [wall|floor|ceiling]
Writes NAME.glb (Body and moving parts with UVs, plus instruments, lamps and glass), NAME_albedo.jpg, NAME_normal.jpg and
NAME_surface.jpg (R roughness, G metal, B occlusion, the game's own order). All texture content is original.
"""
import sys, json, struct, os, time
import numpy as np
from scipy import ndimage as ndi
from scipy import spatial
from PIL import Image
import instruments, decals

# Base coat, metal under it, coat roughness, readiness to chip and rust.  Colours are sRGB.
PAINT = {  # name: (coat, coat_rough, coat_metal, chip, rust, bare_colour)
    'Enamel':   ((.440,.475,.385), .52, 0.0, 1.00, 1.00),
    'Safety':   ((.800,.560,.130), .50, 0.0, 1.00, 0.90),
    'Vermilion':((.600,.120,.085), .48, 0.0, 0.90, 0.70),
    'Toggle':   ((.620,.095,.070), .36, 0.0, 0.00, 0.00),
    'Iron':     ((.235,.232,.225), .58, 0.35, 0.80, 0.90),
    'Steel':    ((.720,.715,.695), .40, 1.0, 0.00, 0.50),
    'Pewter':   ((.640,.620,.570), .46, 1.0, 0.00, 0.55),
    'Almond':   ((.640,.625,.565), .30, 0.12, 1.00, 0.85),
    'Slate':    ((.285,.335,.365), .30, 0.15, 1.00, 0.80),
    'Galv':     ((.690,.700,.705), .31, 0.95, 0.00, 0.30),
    'Foam':     ((.090,.088,.085), .94, 0.0, 0.00, 0.00),
    'Plastic':  ((.200,.205,.210), .52, 0.0, 0.00, 0.00),
    'Copper':   ((.800,.500,.350), .40, 1.0, 0.00, 0.00),
    'Oxide':    ((.400,.250,.170), .82, 0.15, 0.00, 1.60),
    'Ivory':    ((.800,.755,.620), .42, 0.0, 0.15, 0.05),
    'Rubber':   ((.125,.123,.120), .78, 0.0, 0.00, 0.00),
    'Concrete': ((.470,.455,.425), .93, 0.0, 0.00, 0.00),
    'Porcelain':((.300,.135,.085), .12, 0.0, 0.00, 0.00),
    'CastYellow':((.640,.440,.120), .50, 0.0, .80, 0.85),
    'Black':    ((.105,.106,.108), .42, 0.0, .85, 0.75),
    'Alloy':    ((.600,.600,.590), .44, .95, 0.00, 0.10),
    'CellGlass':((.020,.030,.060), .10, 0.0, 0.00, 0.00),
    'Cream':    ((.830,.770,.615), .46, 0.0, 1.00, 0.95),      # The logo's letters
    'Cell':     ((.045,.085,.200), .13, 0.35, 0.00, 0.00),
}
# Factory finish: today's colours for the same parts. The shape and its texture layout stay the same.
FRESH = {'Enamel': ((.655,.680,.675), .40, 0.0), 'Iron': ((.165,.170,.178), .46, 0.10), 'Safety': ((.905,.655,.060), .34, 0.0), 'Vermilion': ((.700,.085,.060), .32, 0.0),
         'Toggle': ((.720,.060,.045), .28, 0.0), 'Steel': ((.800,.800,.795), .27, 1.0), 'Pewter': ((.740,.735,.715), .32, 1.0), 'Almond': ((.800,.785,.735), .27, 0.0),
         'Slate': ((.330,.385,.420), .28, 0.10), 'Galv': ((.780,.790,.800), .27, 1.0), 'Oxide': ((.600,.585,.560), .40, .95), 'Ivory': ((.890,.875,.810), .34, 0.0),
         'Rubber': ((.060,.060,.062), .62, 0.0), 'Copper': ((.900,.560,.400), .24, 1.0), 'Concrete': ((.600,.595,.575), .88, 0.0), 'Plastic': ((.115,.118,.122), .44, 0.0),
         'CastYellow': ((.880,.600,.045), .36, 0.0), 'Black': ((.055,.056,.060), .34, 0.0), 'Porcelain': ((.330,.140,.085), .08, 0.0), 'Alloy': ((.740,.740,.735), .36, 1.0)}
ROUGHCAST = ('CastYellow', 'Alloy')
REWORKED = ('HG30', 'HS6', 'HT8', 'HL1', 'HL2', 'HL3', 'HC5', 'HH7', 'HF4', 'HV2', 'TH1', 'HX9', 'HB6', 'HP9', 'HP2', 'HM07', 'HR6', 'HR4', 'HW1', 'LG1', 'LG2')      # Built to the second standard: causes for every stain, painted marks and finer texels.
# Stories the geometry cannot tell: (what, centre in Sculta mm, reach in mm, strength).
SPOTS = {'HR6': [('hand', (-322, -400, 1060), 190, .7), ('hand', (-322, -400, 1560), 150, .6), ('oil', (-90, 300, 150), 160, .6)], 'HR4': [('hand', (0, -330, 830), 220, .6), ('oil', (-390, -310, 100), 90, .4)], 'HW1': [('soot', (46, -74, 40), 34, .7)],
         'HX9': [('hand', (0, -440, 700), 230, .8), ('hand', (-567, -380, 1060), 130, .8), ('hand', (388, -380, 700), 130, .8), ('hand', (1343, -380, 640), 130, .8), ('soot', (800, -400, 855), 190, .75), ('oil', (0, -300, 200), 200, .6)],
         'HB6': [('hand', (318, -420, 1690), 110, .7), ('hand', (-203, -350, 354), 120, .7), ('hand', (203, -350, 774), 120, .7), ('soot', (-203, -300, 1320), 200, .5)],
         'HP2': [('hand', (-60, -330, 60), 170, .8), ('hand', (280, -140, 120), 100, .8), ('soot', (-60, -170, -200), 130, .6)], 'HP9': [('hand', (-105, -150, 0), 170, .5), ('soot', (105, -140, 45), 110, .8)], 'HM07': [('hand', (-144, -120, -88), 70, .8)],
         'HF4': [('soot', (0, -390, 800), 330, .5), ('soot', (268, 220, 1940), 150, .6), ('hand', (334, -370, 540), 90, .6), ('hand', (334, -370, 1180), 90, .6), ('oil', (-418, -30, 800), 120, .5)],
         'HC5': [('hand', (426, -190, 650), 110, .5)], 'HH7': [('hand', (457, 30, 1500), 150, .4), ('hand', (385, -188, 752), 80, .4)],
         'HG30': [('soot', (100, 300, 1960), 330, .9), ('soot', (100, 300, 1480), 260, .5), ('oil', (-600, -200, 520), 380, .7), ('oil', (-1080, -250, 400), 260, .8), ('oil', (-930, -300, 420), 230, .8), ('hand', (1090, -400, 950), 150, .8), ('hand', (1330, -370, 960), 110, .7)]}
GLOW = ('Signal', 'Lamp')
PLAIN = {  # Unweathered instrument materials: linear colour, metal, roughness, glow
    'Dial': ((1, 1, 1), 0, .62, (0, 0, 0)), 'Glass': ((1, 1, 1), 0, .05, (0, 0, 0)), 'Needle': ((.012, .011, .010), 0, .45, (0, 0, 0)),
    'NeedleLight': ((.78, .16, .03), 0, .5, (0, 0, 0)), 'Disc': ((.72, .73, .75), 1, .28, (0, 0, 0)),
    'DialC': ((1, 1, 1), 0, .62, (0, 0, 0)), 'DialT': ((1, 1, 1), 0, .62, (0, 0, 0)), 'NeedleRed': ((.42, .02, .012), 0, .45, (0, 0, 0)), 'LitBlue': ((.02, .10, .24), 0, .25, (.12, .55, 1.)),
    'Screen': ((.004, .005, .006), 0, .10, (0, 0, 0)), 'Flame': ((.30, .09, .01), 0, .6, (1., .36, .04)), 'FlameCore': ((.10, .16, .35), 0, .6, (.45, .70, 1.)),
    'LitGreen': ((.02, .17, .04), 0, .25, (.10, 1., .22)), 'LitAmber': ((.30, .13, .01), 0, .25, (1., .42, .03)),
    'LitRed': ((.24, .015, .01), 0, .25, (1., .05, .025)), 'LitWhite': ((.36, .35, .30), 0, .25, (1., .88, .66)),
}

def load(path):
    b = open(path, 'rb').read(); n = struct.unpack('<I', b[12:16])[0]
    j = json.loads(b[20:20+n]); data = b[28+n:]
    def acc(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]
        k = {'VEC3': 3, 'SCALAR': 1}[a['type']]; t = {5126: '<f4', 5123: '<u2', 5125: '<u4', 5121: 'u1'}[a['componentType']]
        r = np.frombuffer(data, t, a['count']*k, v.get('byteOffset', 0)+a.get('byteOffset', 0))
        return r.reshape(-1, 3).astype(float) if k == 3 else r.astype(int)
    out = []
    def walk(i, M):
        nd = j['nodes'][i]; L = np.eye(4)
        if 'matrix' in nd: L = np.array(nd['matrix']).reshape(4, 4).T
        else:
            x, y, z, w = nd.get('rotation', (0, 0, 0, 1)); s = nd.get('scale', (1, 1, 1))
            L[:3, :3] = np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])*np.array(s)
            L[:3, 3] = nd.get('translation', (0, 0, 0))
        M = M@L
        if 'mesh' in nd:
            for p in j['meshes'][nd['mesh']]['primitives']:
                P = acc(p['attributes']['POSITION'])@M[:3, :3].T+M[:3, 3]
                N = acc(p['attributes']['NORMAL'])@np.linalg.inv(M[:3, :3]); N /= np.linalg.norm(N, axis=1)[:, None]+1e-12
                F = acc(p['indices']).reshape(-1, 3)
                if np.linalg.det(M[:3, :3]) < 0: F = F[:, ::-1]
                out.append((nd.get('name', ''), j['materials'][p['material']]['name'], P, N, F))
        for c in nd.get('children', []): walk(c, M)
    for r in j['scenes'][j.get('scene', 0)]['nodes']: walk(r, np.eye(4))
    return out

def charts_of(P, N, F):
    """Split one part into flat-ish charts. Returns faces per chart and sharp edges per chart."""
    key = np.round(P*1e5).astype(np.int64)
    _, w = np.unique(key, axis=0, return_inverse=True); w = w.ravel()
    A, B, C = P[F[:, 0]], P[F[:, 1]], P[F[:, 2]]
    fn = np.cross(B-A, C-A); ln = np.linalg.norm(fn, axis=1); good = ln > 1e-14; fn /= ln[:, None]+1e-20
    ax = np.abs(fn).argmax(1); side = ax*2+(fn[np.arange(len(F)), ax] > 0)
    cen = (A+B+C)/3; edges = {}
    for f in range(len(F)):
        if not good[f]: continue
        for k in range(3):
            a, b = F[f, k], F[f, (k+1) % 3]
            edges.setdefault((min(w[a], w[b]), max(w[a], w[b])), []).append((f, a, b))
    link = [[] for _ in F]; sharp = [[] for _ in F]
    for e in edges.values():
        if len(e) == 2:
            (f, a, b), (g, c, d) = e
            flat = fn[f]@fn[g]
            # Shared smooth normals mark a curved surface. Everything else past 25 degrees is a real edge.
            smooth = flat > .9 or (flat > .5 and N[a]@N[d] > .985 and N[b]@N[c] > .985)
            if smooth and side[f] == side[g]: link[f].append(g); link[g].append(f)
            if not smooth:
                convex = (cen[g]-P[a])@fn[f] < 0
                sharp[f].append((a, b, convex)); sharp[g].append((c, d, convex))
        else:
            for f, a, b in e: sharp[f].append((a, b, True))
    seen = np.zeros(len(F), bool); res = []
    for s in range(len(F)):
        if seen[s] or not good[s]: continue
        seen[s] = True; q = [s]; group = []
        while q:
            f = q.pop(); group.append(f)
            for g in link[f]:
                if not seen[g]: seen[g] = True; q.append(g)
        res.append((group, side[s]//2, [x for f in group for x in sharp[f]]))
    return res

def pack(sizes, size, pad):
    """Largest scale at which shelf packing fits."""
    order = np.lexsort((-sizes[:, 0], -sizes[:, 1])); lo, hi, best = 10., 6000., None
    for _ in range(26):
        s = (lo*hi)**.5; x = y = h = 0; at = np.zeros((len(sizes), 2), int); ok = True
        px = np.ceil(sizes*s).astype(int)+1+2*pad
        for i in order:
            if px[i, 0] > size: ok = False; break
            if x+px[i, 0] > size: x = 0; y += h; h = 0
            if y+px[i, 1] > size: ok = False; break
            at[i] = (x, y); x += px[i, 0]; h = max(h, px[i, 1])
        if ok: lo, best = s, (s, at.copy())
        else: hi = s
    return best

class Noise:
    def __init__(self, seed=5, n=96):
        r = np.random.default_rng(seed); self.n = n
        self.v = [r.random((n, n, n)).astype(np.float32) for _ in range(3)]
    def __call__(self, p, freq, octaves=4, which=0, gain=.55):
        s = np.zeros(len(p), np.float32); amp = 1; tot = 0
        for o in range(octaves):
            s += amp*ndi.map_coordinates(self.v[(which+o) % 3], (p*freq*2**o+17.3*o).T, order=1, mode='grid-wrap'); tot += amp; amp *= gain
        s /= tot
        return np.clip((s-.5)*(1.9+.25*octaves)+.5, 0, 1)

def ss(x, a, b):
    t = np.clip((x-a)/(b-a), 0, 1); return t*t*(3-2*t)

def lerp(a, b, t):
    return a+(b-a)*(t[:, None] if np.ndim(a) == 2 or np.ndim(b) == 2 or np.ndim(b) == 1 and len(b) == 3 else t)

def occlusion(P, N, tris, kind):
    lo = tris.reshape(-1, 3).min(0)-.35; hi = tris.reshape(-1, 3).max(0)+.35
    pad = min(.35, .12+.1*np.ptp(tris.reshape(-1, 3), axis=0).max()); lo += .35-pad; hi -= .35-pad
    cell = max(.003, (np.prod(hi-lo)/3e7)**(1/3)); dim = np.ceil((hi-lo)/cell).astype(int)
    vox = np.zeros(dim, bool)
    e = np.maximum(np.linalg.norm(tris[:, 1]-tris[:, 0], axis=1), np.linalg.norm(tris[:, 2]-tris[:, 0], axis=1))
    for t, L in zip(tris, e):
        k = max(1, int(L/cell*1.3)); a, b = np.mgrid[0:k+1, 0:k+1]; m = a+b <= k
        q = t[0]+(t[1]-t[0])*(a[m]/k)[:, None]+(t[2]-t[0])*(b[m]/k)[:, None]
        i = ((q-lo)/cell).astype(int); vox[i[:, 0], i[:, 1], i[:, 2]] = True
    vox = ndi.binary_fill_holes(vox)
    f = vox.astype(np.float32)
    if kind == 'floor': f[:, :max(1, int((0-lo[1])/cell)), :] = 1        # glTF is Y up
    if kind == 'wall': f[:, :, :max(1, int((0-lo[2])/cell))] = 1
    if kind == 'ceiling': f[:, min(dim[1]-1, int((0-lo[1])/cell)+1):, :] = 1
    ao = np.ones(len(P), np.float32)
    for r, k in ((.012, .55), (.04, .60), (.12, .50)):
        r = max(r, cell*1.2); g = ndi.gaussian_filter(f, r/cell, mode='nearest')
        o = ndi.map_coordinates(g, ((P+N*(r*1.25+cell*.8)-lo)/cell-.5).T, order=1, mode='nearest')
        ao *= 1-k*np.clip((o-.16)/.60, 0, 1)
    return np.clip(ao, 0, 1)

def ndi_max(mark, P, cell=.02):
    """Spreads a marking a little past its own edge, so chips do not outline the letters."""
    if not mark.any(): return mark
    lo = P.min(0)-cell; dim = np.ceil((P.max(0)-lo)/cell).astype(int)+2; i = ((P-lo)/cell).astype(int); V = np.zeros(dim, np.float32)
    np.maximum.at(V, (i[:, 0], i[:, 1], i[:, 2]), mark.astype(np.float32)); V = ndi.uniform_filter(ndi.maximum_filter(V, 3), 3)
    return ndi.map_coordinates(V, ((P-lo)/cell-.5).T, order=1, mode='nearest')

def runs(P, N, source, cell=.006, reach=.24):
    """How much rusty water passes each point: carry the source straight down through a coarse volume, a little weaker each step."""
    Q = P+N*cell*.8; lo = Q.min(0)-cell*2; dim = np.ceil((Q.max(0)-lo)/cell).astype(int)+3; i = ((Q-lo)/cell).astype(int); V = np.zeros(dim, np.float32)
    np.maximum.at(V, (i[:, 0], i[:, 1], i[:, 2]), np.clip(source, 0, 1).astype(np.float32)); k = np.exp(-cell/reach)
    for y in range(dim[1]-2, -1, -1): V[:, y] = np.maximum(V[:, y], V[:, y+1]*k)
    V = ndi.gaussian_filter1d(ndi.gaussian_filter1d(V, .6, axis=0), .6, axis=2)
    return np.clip(ndi.map_coordinates(V, ((Q-lo)/cell-.5).T, order=1, mode='nearest'), 0, 1)

def bake(src, out, size=2048, kind='floor', fresh=False):
    t0 = time.time(); name = os.path.splitext(os.path.basename(src))[0]; parts = load(src)
    modern = name == 'TH3'; fresh |= modern      # Only ever made new, so it owns its mesh.
    baked, plain = instruments.build(name); parts += baked
    solid = [p for p in parts if p[1] not in GLOW]; glow = [p for p in parts if p[1] in GLOW]
    alltris = np.concatenate([p[2][p[4]] for p in parts])
    base = alltris[..., 1].min() if kind == 'floor' else -9
    charts = []; dims = []
    for pi, (_, mat, P, N, F) in enumerate(solid):
        for group, ax, sharp in charts_of(P, N, F):
            u, v = [(2, 1), (0, 2), (0, 1)][ax]
            f = F[group]
            if ax == 1 and P[f][..., 1].max() < base+.002: continue        # resting on the ground
            if kind == 'wall' and ax == 2 and P[f][..., 2].max() < .002: continue  # against the wall
            q = P[f][:, :, [u, v]]; mn = q.reshape(-1, 2).min(0); d = q.reshape(-1, 2).max(0)-mn
            swap = d[1] > d[0]
            charts.append((pi, f, u, v, mn, swap, sharp)); dims.append(d[::-1] if swap else d)
    pad = 2; dims = np.array(dims); share = np.ones(len(charts))
    if name in ('HC5', 'HH7', 'HF4', 'HR6', 'HR4') or name in REWORKED:      # Hidden and inward faces get coarse texels so that the visible skin gets fine ones.
        mid0 = (alltris.reshape(-1, 3).min(0)+alltris.reshape(-1, 3).max(0))/2; q = []; n0 = []; own = []; area = []
        for i, c in enumerate(charts):
            t = solid[c[0]][2][c[1]]; g = np.cross(t[:, 1]-t[:, 0], t[:, 2]-t[:, 0]); L = np.linalg.norm(g, axis=1)
            q.append(t.mean(1)); n0.append(g/(L[:, None]+1e-20)); own.append(np.full(len(t), i)); area.append(L+1e-12)
        q = np.concatenate(q); n0 = np.concatenate(n0); own = np.concatenate(own); area = np.concatenate(area); o = occlusion(q, n0, alltris, kind)
        out_ = ((q-mid0)*n0).sum(1) > 0; seen = np.bincount(own, o*area*np.where(out_, 1, .3))/np.bincount(own, area); share = np.where(seen > .5, 1, np.where(seen > .28, .6, .3))
        if name in REWORKED and kind == 'floor': share = share*np.where(np.bincount(own, n0[:, 1]*area)/np.bincount(own, area) < -.7, .35, 1)      # Undersides
        share = share*np.where(np.array([solid[c[0]][1] == 'Cell' for c in charts]), 2, 1)      # Fine printing on the solar cells
    scale, at = pack(dims*share[:, None], size, pad); each = scale*share; grads = np.full((size, size), scale, np.float32)
    pos = np.zeros((size, size, 3), np.float32); nrm = np.zeros_like(pos); idx = np.full((size, size), -1, np.int32)
    cvx = np.full((size, size), 1., np.float32); ccv = cvx.copy()
    made = {}
    for ci, (pi, f, u, v, mn, swap, sharp) in enumerate(charts):
        P, N = solid[pi][2], solid[pi][3]; ox, oy = at[ci]; ox += pad; oy += pad
        def px(p):
            q = (p[..., [u, v]]-mn)*each[ci]; q = q[..., ::-1] if swap else q
            return q+np.array([ox+.5, oy+.5])
        ids, inv = np.unique(f, return_inverse=True); uvp = px(P[ids])
        g, pivot = instruments.group(name, solid[pi][0]); q = made.setdefault(g, ([], [], [], [], [0], pivot))
        q[0].append(P[ids]-pivot); q[1].append(N[ids]); q[2].append(uvp/size); q[3].append(inv.reshape(-1, 3)+q[4][0]); q[4][0] += len(ids)
        w, h = (np.ceil(np.array(dims[ci])*each[ci]).astype(int)+1)
        X, Y = np.meshgrid(np.arange(ox-pad, ox+w+pad), np.arange(oy-pad, oy+h+pad)); X = np.clip(X, 0, size-1); Y = np.clip(Y, 0, size-1)
        best = np.full(X.shape, -9.); grads[Y, X] = each[ci]
        for t in f:                       # Nearest triangle also fills the padding.
            a, b, c = px(P[t]); den = (b[0]-a[0])*(c[1]-a[1])-(c[0]-a[0])*(b[1]-a[1])
            if abs(den) < 1e-9: continue
            x0, x1 = min(a[0], b[0], c[0])-pad-1, max(a[0], b[0], c[0])+pad+1; y0, y1 = min(a[1], b[1], c[1])-pad-1, max(a[1], b[1], c[1])+pad+1
            i0, i1 = max(0, int(x0)-ox+pad), max(0, int(x1)-ox+pad+2); j0, j1 = max(0, int(y0)-oy+pad), max(0, int(y1)-oy+pad+2)
            sx, sy = X[j0:j1, i0:i1]+.5, Y[j0:j1, i0:i1]+.5
            if sx.size == 0: continue
            l1 = ((sx-a[0])*(c[1]-a[1])-(c[0]-a[0])*(sy-a[1]))/den; l2 = ((b[0]-a[0])*(sy-a[1])-(sx-a[0])*(b[1]-a[1]))/den; l0 = 1-l1-l2
            in_ = np.minimum(np.minimum(l0, l1), l2); m = in_ > best[j0:j1, i0:i1]; m &= in_ > -6
            best[j0:j1, i0:i1][m] = in_[m]; yy, xx = Y[j0:j1, i0:i1][m], X[j0:j1, i0:i1][m]
            L = np.stack([l0[m], l1[m], l2[m]], 1); L = np.clip(L, 0, 1); L /= L.sum(1)[:, None]
            pos[yy, xx] = L@P[t]; nrm[yy, xx] = L@N[t]; idx[yy, xx] = pi
        if sharp:
            q = pos[Y, X].reshape(-1, 3)
            for want, store in ((True, cvx), (False, ccv)):
                e = [(P[a], P[b]) for a, b, c in sharp if bool(c) == want]
                if not e: continue
                a = np.array([x[0] for x in e]); d = np.array([x[1] for x in e])-a; L2 = (d*d).sum(1)+1e-18; r = np.full(len(q), 1.)
                step = max(1, int(3e6//max(1, len(q))))
                for k in range(0, len(a), step):
                    qa = q[:, None]-a[None, k:k+step]; t = np.clip((qa*d[k:k+step]).sum(2)/L2[k:k+step], 0, 1)
                    r = np.minimum(r, np.sqrt(((qa-t[..., None]*d[k:k+step])**2).sum(2)).min(1))
                store[Y, X] = r.reshape(X.shape)
    M = idx >= 0; P = pos[M].astype(np.float64); N = nrm[M]; N /= np.linalg.norm(N, axis=1)[:, None]+1e-9
    mats = np.array([p[1] for p in solid], object)[idx[M]]; dv = cvx[M]; dc = ccv[M]
    print(name, 'charts', len(charts), 'texels/m', int(scale), 'fill %.2f' % M.mean(), 'unwrap %.0fs' % (time.time()-t0), flush=True)
    ao = occlusion(P, N, alltris, kind)
    # ---- weathering, all in model space so it crosses seams without a break
    # Household units saw a gentler life than plant machinery, and no two wear in the same places.
    home = name in ('HC5', 'HH7', 'HF4', 'HV2', 'TH1', 'TH3', 'HR6', 'HR4', 'HW1'); calm = .125 if home else 0
    nz = Noise(5 if not home else 20+sum(map(ord, name))); up = N[:, 1]; flat = np.abs(up); span = P[:, 1]-alltris[..., 1].min(); height = np.ptp(alltris[..., 1])
    big = nz(P, 2.3, 4, 0); mid = nz(P, 11, 4, 1); fine = nz(P, 70, 3, 2); grain = nz(P, 330, 2, 0)
    tall = P*np.array([1, .045, 1]); run = nz(tall, 26, 4, 1)*(1-ss(flat, .3, .75))
    low = 1-ss(span, .02, .32*max(height, .6)) if kind == 'floor' else np.zeros(len(P))
    col = np.zeros((len(P), 3), np.float32); rough = np.zeros(len(P)); metal = np.zeros(len(P)); chipk = np.zeros(len(P)); rustk = np.zeros(len(P))
    for m in set(mats):
        s = mats == m; c, r, me, ch, ru = PAINT[m]
        if fresh: (c, r, me), ch, ru = FRESH.get(m, (c, r, me)), 0, 0
        col[s] = c; rough[s] = r; metal[s] = me; chipk[s] = ch; rustk[s] = ru
    if fresh and name not in ('HM07', 'HB6'):      # Pale badges would vanish on today's light cabinets. The meter's and the battery's sit on black.
        col[np.array(['Badge' in p[0] for p in solid])[idx[M]]] = (.075, .080, .088)
    paint = chipk > .3
    mark = np.zeros(len(P))
    if name in REWORKED: mark = decals.paint(name, P, N, col, np.isin(mats, ('Enamel', 'Black', 'Iron', 'Almond', 'Slate', 'CastYellow', 'Safety', 'Cell', 'Cream')), fresh)
    # Hot-dip zinc freezes into flat crystals that each catch the light differently.
    zinc = mats == 'Galv'
    if zinc.any():
        cells = np.random.default_rng(3).random((26000, 3)); q = P[zinc]*np.array([1, 1, 1]); lo = P[zinc].min(0)-.01; sp = np.ptp(P[zinc], axis=0)+.02
        k = spatial.cKDTree(cells*sp+lo).query(q)[1]; tone = np.random.default_rng(4).random(26000)[k]
        col[zinc] *= (.97+.06*tone)[:, None]; rough[zinc] += (tone-.5)*.26
    # Sun-faded, uneven coat with fine handling scratches.
    keep = 0 if fresh else 1
    fade = (.985+.02*mid)[:, None] if fresh else ((.965+.05*mid+.06*(big-.5)) if home else (.90+.20*mid+.10*(big-.5)))[:, None]; col = col*fade
    sun = ss(up, .2, .9)*.16*(chipk > 0)*keep; col = lerp(col, col.mean(1)[:, None]*.5+col*.5+.05, sun)
    scr = np.maximum.reduce([ss(nz(P*np.array(a), 120, 2, k), .86, .93) for k, a in enumerate([(1, .05, 1), (.05, 1, 1), (1, 1, .05)])])*ss(mid, .45, .75)*(.35 if home else .22 if name in REWORKED else 1)*keep
    # Bare metal shows where edges get knocked, wider where the noise says so.
    reach = .0015+.011*ss(mid*.6+fine*.4, .42, .85)*(.5+big)
    if home: reach = .0008+(reach-.0015)*.42
    worn = (1-ss(dv, reach*.55, reach))*ss(fine*.55+mid*.45, .30, .52)
    again = name in REWORKED
    if again:      # Coats fail where water sits or metal gets knocked: near edges and seams, on ledges, close to the ground.
        need = np.clip(np.maximum.reduce([1-ss(dv, .004, .040), (1-ss(dc, .003, .035))*.9, ss(up, .7, .95)*.55, low*.55]), 0, 1); calm = calm+.085*(1-need)-.005*need+.045*ss(ndi_max(mark, P), .1, .6)      # Lettering wears, but stays readable.
    patch = ss(mid*.55+fine*.30+big*.35+low*.16+(1-ao)*.06, .80+calm, .825+calm)
    chip = np.clip(np.maximum(worn, patch), 0, 1)*np.clip(chipk*1.05, 0, 1)*(chipk > 0)
    # Rust starts in the exposed metal, spreads under the coat edge and bleeds down.
    around = ss(mid*.55+fine*.30+big*.35+low*.16, .715+calm, .81+calm)*np.clip(chipk, 0, 1)
    seam = (1-ss(dc, .002, .02))*.8+(1-ao)*.35
    rust = np.clip(chip*ss(big*.5+fine*.5+low*.35, .34, .56)+rustk*ss(seam*.55+low*.42+mid*.35+big*.18, .74, 1.0)*(.55+.45*fine), 0, 1)*np.clip(rustk*1.4, 0, 1)
    if home:      # Young damage: a bright rim of bare steel between the paint and the rust.
        core = ss(mid*.55+fine*.30+big*.35+low*.16+(1-ao)*.06, .85+calm, .90+calm); rust = np.where(chipk > .3, rust*np.clip(core+.75*ss(seam, .7, 1)*fine, 0, 1), rust)
    rust[mats == 'Oxide'] = (.55+.45*mid[mats == 'Oxide'])*keep
    bleed = np.clip(ss(run, .56, .86)*(.35+.65*ss(big+low*.3, .4, .7))*np.clip(rustk, 0, 1)*.50+around*.45*np.clip(rustk, 0, 1), 0, .75)*(1-chip)*(.45 if home else 1)
    if again and not fresh:      # Streaks start at real rust and thin out on the way down.
        thin = ss(nz(P*np.array([1, .02, 1]), 95, 3, 2), .38, .72); fall = runs(P, N, np.where(np.isin(mats, ('Rubber', 'Plastic', 'Copper', 'Alloy')), 0, np.clip(rust+chip*.4, 0, 1)))
        bleed = np.clip(bleed*.30+fall*(.25+.75*thin)*(1-ss(flat, .35, .8))*.78, 0, .8)*(1-chip)
    steel = np.array([.76, .75, .73]); r1 = np.array([.330, .195, .130]); r2 = np.array([.500, .310, .190]); r3 = np.array([.190, .130, .105])
    bare = chip*(1-rust)
    if home: steel = steel*.80
    col = lerp(col, np.tile(steel, (len(P), 1))*(.75+.4*grain)[:, None], bare); metal = metal*(1-bare)+bare*.95; rough = rough*(1-bare)+bare*(.42+.20*fine)
    tint = lerp(np.tile(r1, (len(P), 1)), np.tile(r2, (len(P), 1)), ss(fine*.6+grain*.4, .35, .75)); tint = lerp(tint, np.tile(r3, (len(P), 1)), ss(mid, .62, .9)*.7)
    col = lerp(col, tint, rust); metal = metal*(1-rust*.85); rough = rough*(1-rust)+rust*(.82+.14*grain)
    col = lerp(col, col*.45+tint*.62, bleed); rough = rough*(1-bleed*.5)+bleed*.42; metal *= 1-bleed*.5
    s = scr*(1-rust)*paint; col = lerp(col, col*1.35+.05, s*.5); rough -= s*.06
    for what, at, reach_, k in ([] if fresh else SPOTS.get(name, [])):
        c = np.array([at[0], at[2], -at[1]])/1000; d = np.linalg.norm((P-c)*np.array([1, .45 if what == 'oil' else 1, 1]), axis=1)/(reach_/1000)
        s = np.clip((1-d)*1.5, 0, 1)*k*ss(mid*.5+fine*.2+big*.3+(1-d)*.35, .38, .72)
        if what == 'soot': col = lerp(col, np.tile([.035, .033, .031], (len(P), 1)), s); rough = rough*(1-s)+s*.95; metal *= 1-s
        elif what == 'oil': col = lerp(col, col*np.array([.20, .16, .12]), s); rough = rough*(1-s)+s*.20; metal *= 1-s*.6
        else: s = s*(chipk > 0)*ss(fine, .3, .6); col = lerp(col, np.tile(steel*.62, (len(P), 1)), s*.55); metal = metal*(1-s*.55)+s*.5; rough = rough*(1-s)+s*.30
    # Oil and soot settle in crevices, dust on ledges and near the ground.
    cav = np.clip(ss(1-ao, .30, .90)*0.60+(1-ss(dc, .001, .012))*.45*(.5+mid), 0, .85); clean = np.where(np.isin(mats, ('Cell', 'CellGlass')), .25, np.where(mats == 'Ivory', .55, np.where(zinc, .45, 1.)))
    cav *= clean*(.22 if fresh else 1); col = lerp(col, col*np.array([.42, .38, .34]), cav); rough = rough*(1-cav*.5)+cav*.40; metal *= 1-cav*.45
    drip = keep*ss(run, .5, .8)*(.09 if home else .20)*clean*(1-ss(flat, .3, .7)); col = lerp(col, col*np.array([.62, .57, .50]), drip)
    dust = np.clip(ss(up, .55, .95)*(.12+.38*ss(big*.6+mid*.4, .45, .8))+low*.22*(.4+mid), 0, .6)*np.where(np.isin(mats, ('Cell', 'CellGlass')), .30, np.where(zinc, .35, 1.))*(.10 if fresh else 1)
    col = lerp(col, np.tile(np.array([.50, .455, .39]), (len(P), 1))*(.85+.3*fine)[:, None], dust); rough = rough*(1-dust)+dust*.93; metal *= 1-dust*.8
    k = .035 if fresh else .10; rough = np.clip(rough+(grain-.5)*k+(mid-.5)*k, .05, 1); col = np.clip(col*(1-k*.45+k*.9*grain)[:, None], 0, 1)
    # Relief in metres: coat thickness, pitting, orange peel.
    dent = (nz(P, 5.5, 2, 1)-.5)*.0035*np.isin(mats, ('Almond', 'Slate', 'Galv')) if home else 0      # Thin sheet never stays perfectly flat.
    relief = (dent-.00030*chip+.00034*rust*(fine*.6+grain*.8)+.00005*fine*paint+.00003*grain+(.00016*(grain-.5)+.00022*(fine-.5))*np.isin(mats, ROUGHCAST)*(1-chip*.5)+.00012*(mats == 'Concrete')*(grain+fine*2))
    A = np.zeros((size, size, 3), np.float32); S = np.zeros_like(A); H = np.zeros((size, size), np.float32)
    A[M] = col; S[M] = np.stack([np.clip(metal, 0, 1), ao*.85+.15, 1-rough], 1); H[M] = relief
    ed = ndi.binary_erosion(M, iterations=1); gx = np.zeros_like(H); gy = np.zeros_like(H)
    gx[:, 1:-1] = (H[:, 2:]-H[:, :-2])*.5; gy[1:-1] = (H[2:]-H[:-2])*.5; gx *= grads; gy *= grads; gx[~ed] = 0; gy[~ed] = 0
    nn = np.stack([-gx, -gy, np.ones_like(gx)], 2); nn /= np.linalg.norm(nn, axis=2)[..., None]
    near = ndi.distance_transform_edt(~M, return_distances=False, return_indices=True); A = A[near[0], near[1]]; S = S[near[0], near[1]]
    tag = '_new' if fresh and not modern else ''
    save = lambda a, n, q, sz: Image.fromarray((np.clip(a[::-1], 0, 1)*255+.5).astype(np.uint8)).resize((sz, sz), Image.LANCZOS).save(os.path.join(out, name+tag+n), quality=q, subsampling=0)
    save(A, '_albedo.jpg', 90, size); save(S[..., [2, 0, 1]]*np.array([-1, 1, 1])+np.array([1, 0, 0]), '_surface.jpg', 90, size//2); save(nn*.5+.5, '_normal.jpg', 88, size)
    if tag:      # Shares the worn model's mesh, so the layout has to match the one that ships.
        probe = os.path.join(out, name+'_probe.glb'); write(probe, made, glow, plain); same = open(probe, 'rb').read() == open(os.path.join(out, name+'.glb'), 'rb').read(); os.remove(probe)
        if not same: raise SystemExit(name+': the shipped mesh differs. Bake the worn finish first.')
        print(name, 'new done %.0fs' % (time.time()-t0)); return
    write(os.path.join(out, name+'.glb'), made, glow, plain)
    print(name, 'done %.0fs' % (time.time()-t0), 'KB', [os.path.getsize(os.path.join(out, name+e))//1024 for e in ('.glb', '_albedo.jpg', '_normal.jpg', '_surface.jpg')], flush=True)

def write(path, made, glow, plain):
    j = dict(asset=dict(version='2.0', generator='Handyman bake'), scene=0, scenes=[dict(nodes=[])], nodes=[], meshes=[], materials=[], accessors=[], bufferViews=[], buffers=[]); blob = b''
    def add(a, kind, comp):
        nonlocal blob
        raw = a.tobytes(); j['bufferViews'].append(dict(buffer=0, byteOffset=len(blob), byteLength=len(raw))); blob += raw+b'\0'*(-len(raw) % 4)
        x = dict(bufferView=len(j['bufferViews'])-1, componentType=comp, count=len(a) if a.ndim > 1 else a.size, type=kind)
        if kind == 'VEC3': x.update(min=[float(q) for q in a.min(0)], max=[float(q) for q in a.max(0)])
        j['accessors'].append(x); return len(j['accessors'])-1
    def mesh(n, m, V, N, UV, F, at0=None):
        at = dict(POSITION=add(V.astype('<f4'), 'VEC3', 5126), NORMAL=add(N.astype('<f4'), 'VEC3', 5126))
        if UV is not None: at['TEXCOORD_0'] = add(UV.astype('<f4'), 'VEC2', 5126)
        j['meshes'].append(dict(name=n, primitives=[dict(attributes=at, indices=add(F.astype('<u4').ravel(), 'SCALAR', 5125), material=m)]))
        j['nodes'].append(dict(name=n, mesh=len(j['meshes'])-1, **({'translation': [float(x) for x in at0]} if at0 is not None and np.any(at0) else {}))); j['scenes'][0]['nodes'].append(len(j['nodes'])-1)
    j['materials'].append(dict(name='Baked', pbrMetallicRoughness={}))
    for g, q in made.items(): mesh(g, 0, *[np.concatenate(x) for x in q[:4]], at0=q[5])
    ids = {}
    for (node, mat), group in plain.items():
        if mat not in ids:
            c, me, ro, em = PLAIN[mat]; ids[mat] = len(j['materials'])
            j['materials'].append(dict(name=mat, pbrMetallicRoughness=dict(baseColorFactor=[*c, 1], metallicFactor=me, roughnessFactor=ro), emissiveFactor=em))
        k = 0; F = []
        for v, n, f, uv, at in group: F.append(f+k); k += len(v)
        uv = [x[3] for x in group]
        mesh(node, ids[mat], np.concatenate([x[0] for x in group]), np.concatenate([x[1] for x in group]), None if uv[0] is None else np.concatenate(uv), np.concatenate(F), group[0][4])
    for key, node, c, e in (('Signal', 'On_Signal', [.78, .26, .012, 1], [1, .42, .05]), ('Lamp', 'Lamp', [.8, .74, .6, 1], [1, .85, .6])):
        g = [p for p in glow if p[1] == key]
        if not g: continue
        j['materials'].append(dict(name=key, pbrMetallicRoughness=dict(baseColorFactor=c, metallicFactor=0, roughnessFactor=.35), emissiveFactor=e)); k = 0; Vs = []; Ns = []; Fs = []
        for _, _, P, Q, T in g: Vs.append(P); Ns.append(Q); Fs.append(T+k); k += len(P)
        # HM-07's pilot has no On_ prefix. A meter has no running state to follow, so it stays lit.
        mesh(node if key == 'Lamp' or all(p[0].startswith('On_') for p in g) else 'Pilot', len(j['materials'])-1, np.concatenate(Vs), np.concatenate(Ns), None, np.concatenate(Fs))
    j['buffers'].append(dict(byteLength=len(blob))); t = json.dumps(j, separators=(',', ':')).encode(); t += b' '*(-len(t) % 4)
    open(path, 'wb').write(struct.pack('<III', 0x46546C67, 2, 28+len(t)+len(blob))+struct.pack('<II', len(t), 0x4E4F534A)+t+struct.pack('<II', len(blob), 0x004E4942)+blob)

if __name__ == '__main__':
    bake(sys.argv[1], sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 2048, sys.argv[4] if len(sys.argv) > 4 else 'floor', sys.argv[-1] == 'new')
