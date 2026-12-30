"""Paints the ductwork texture: one galvanized panel with folded cross-breaks and seams, and a strip for joint collars.

Usage: duct.py outdir. Writes duct_albedo.jpg, duct_normal.jpg and duct_surface.jpg. All content is original."""
import os, sys
import numpy as np
from PIL import Image
from scipy import ndimage as ndi, spatial
S = 1024; STRIP = int(S*.14); rng = np.random.default_rng(12)
def noise(size, octaves=4, seed=0):
    r = np.random.default_rng(seed); out = np.zeros((S, S)); amp = 1; total = 0
    for o in range(octaves):
        g = r.random((max(2, size*2**o),)*2); out += amp*ndi.zoom(np.pad(g, 1, mode='wrap'), S/g.shape[0], order=3)[int(S/g.shape[0]):][:S, int(S/g.shape[0]):][:, :S]; total += amp; amp *= .5
    out /= total; return (out-out.min())/(np.ptp(out)+1e-9)
ss = lambda x, a, b: (lambda t: t*t*(3-2*t))(np.clip((x-a)/(b-a), 0, 1))
y, x = np.mgrid[0:S, 0:S].astype(float)
big, mid, fine, grain = noise(3, 3, 1), noise(10, 4, 2), noise(60, 3, 3), rng.random((S, S))
mid = ndi.gaussian_filter(np.roll(np.tile(mid[:, ::2], (1, 2)), 37, 0)*.5+mid*.5, 1); mid = (mid-mid.min())/np.ptp(mid)
# Zinc freezes into flat crystals, each with its own tone and shine.
# A panel is about three times as long as it is high, so the pattern is squeezed to come out even.
pts = rng.random((9000, 2))*[S, 3*S]; warp = np.stack([y+(mid-.5)*26, 3*x+(fine-.5)*30], -1)
tone = rng.random(9000)[spatial.cKDTree(pts).query(warp.reshape(-1, 2))[1]].reshape(S, S)
col = np.array([.665, .678, .685])*np.ones((S, S, 1)); col *= (.93+.12*tone+.05*(big-.5))[..., None]
rough = .34+(tone-.5)*.22+(mid-.5)*.12; metal = np.full((S, S), .94); ao = np.ones((S, S)); height = (big-.5)*.0030+(mid-.5)*.0008
# Cross-break: two shallow diagonal folds that stiffen a flat panel.
v = (y-STRIP)/(S-STRIP); u = x/S; panel = y >= STRIP
fold = np.minimum(np.abs(u-v), np.abs(u-(1-v))); raise_ = np.minimum(np.minimum(u, 1-u), np.minimum(v, 1-v))
height += np.where(panel, .0065*ss(raise_, 0, .5)-.0012*np.exp(-(fold/.006)**2), 0)
# Folded seams along both long edges, and a lap at each end.
edge = np.minimum(v, 1-v); height += np.where(panel & (edge < .035), .0022, 0); lap = np.minimum(u, 1-u)
dirt = np.where(panel, np.exp(-(np.abs(edge-.035)/.012)**2)*.8+np.exp(-(lap/.02)**2)*.9, 0)*(.45+.75*mid)
# Screws on the collar strip, with foil tape creases.
cs = ~panel; vs = y/STRIP; height += np.where(cs, .0018*np.sin(x*.11+mid*9)*fine, 0)
for k in range(6):
    d = np.hypot(x-(k+.5)*S/6, (y-STRIP*.5)*1.0); height += np.where(cs, .0030*(1-ss(d, 11, 15)), 0); height -= np.where(cs & (d < 12) & (np.abs(x-(k+.5)*S/6) < 2), .0016, 0); dirt += np.where(cs, np.exp(-((d-16)/5)**2)*.5, 0)
rough = np.where(cs, .30+.18*fine, rough); col = np.where(cs[..., None], np.array([.70, .705, .70])*(.92+.12*fine)[..., None], col)
# White oxide bloom, grime in the seams and a little rust where screws and folds broke the zinc.
bloom = ss(mid*.6+big*.5, .66, .86)*.55*panel; col = col*(1-bloom[..., None])+np.array([.77, .775, .765])*bloom[..., None]; rough += bloom*.26; metal -= bloom*.35
rust = ss(fine*.55+mid*.5+dirt*.42, .86, 1.04); col = col*(1-rust[..., None])+(np.array([.36, .205, .115])*(.7+.6*fine)[..., None])*rust[..., None]; rough += rust*.42; metal *= 1-.85*rust; height += rust*fine*.0008
grime = np.clip(dirt, 0, 1)*.62; col *= (1-.55*grime)[..., None]; rough += grime*.25; metal *= 1-.35*grime; ao *= 1-.35*np.clip(dirt, 0, 1)
scr = ss(np.maximum(ndi.gaussian_filter(rng.random((S, S)), (.6, 26)), 0), .535, .55); col = np.clip(col*(1+.10*scr[..., None]), 0, 1); rough -= .08*scr
col = np.clip(col*(.97+.06*grain)[..., None], 0, 1); rough = np.clip(rough+(grain-.5)*.06, .08, 1)
m = 1.2/S; h = ndi.gaussian_filter(height, .8); gy, gx = np.gradient(h, m); n = np.stack([-gx, -gy, np.ones_like(gx)], -1); n /= np.linalg.norm(n, axis=2)[..., None]
out = sys.argv[1]
def save(a, name, q, size=S): Image.fromarray((np.clip(a[::-1], 0, 1)*255+.5).astype(np.uint8)).resize((size, size), Image.LANCZOS).save(os.path.join(out, 'duct_'+name+'.jpg'), quality=q, subsampling=0)
save(col, 'albedo', 90); save(n*.5+.5, 'normal', 88); save(np.stack([rough, np.clip(metal, 0, 1), ao], -1), 'surface', 90, S//2)
print('duct', [os.path.getsize(os.path.join(out, 'duct_'+k+'.jpg'))//1024 for k in ('albedo', 'normal', 'surface')], 'KB')
