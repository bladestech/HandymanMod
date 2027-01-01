"""Machine sounds, simulated from the parts that make the noise. No samples are used.

Usage: python art/sounds.py OUTDIR [NAME ...]
Diesel and furnace come in two takes. The owner picked take b of both, so those ship and lose the suffix.
Each machine gets NAME_start, NAME_loop, NAME_stop and demo_NAME (all three in a row).
Impacts and turbulence drive models of the pipe, block and casing. Loops are rendered on a circle, so they
have no seam. A start ends with the end of its loop and a stop begins with the beginning of it.
"""
import sys, wave
from pathlib import Path
import numpy as np
from concurrent.futures import ProcessPoolExecutor

SR = 44100
LOOP = 8
fft, ifft = np.fft.rfft, np.fft.irfft

def conv(x, h, circ):
    n = len(x) if circ else len(x)+len(h)
    if circ and len(h) > n: h = h[:n]
    return ifft(fft(x, n)*fft(h, n), n)[:len(x)]

def shape(x, pts, circ=True):
    """Filter by a curve given as (Hz, dB) points on a log axis."""
    n = len(x) if circ else len(x)+SR
    f = np.maximum(np.fft.rfftfreq(n, 1/SR), 1)
    g = np.interp(np.log(f), np.log([p[0] for p in pts]), [p[1] for p in pts])
    return ifft(fft(x, n)*10**(g/20), n)[:len(x)]

def noise(r, n, pts): return shape(r.standard_normal(n), pts)

def drift(r, n, hz, depth):
    """Slow random wander around 1 that closes on itself."""
    X = np.zeros(n//2+1, complex); k = max(2, int(hz*n/SR)); X[1:k+1] = (r.standard_normal(k)+1j*r.standard_normal(k))/np.sqrt(np.arange(1, k+1))
    d = ifft(X, n); return 1+depth*d/(d.std()+1e-12)

def modes(r, count, lo, hi, ring, tilt=0, ref=500, damp=.6):
    """Impulse response of a metal part: many uneven resonances, the high ones dying first."""
    f = np.exp(r.uniform(np.log(lo), np.log(hi), count)); t = np.arange(int(SR*min(1.2, ring*3)))/SR
    a = r.normal(0, 1, count)*(f/ref)**(tilt/6.02); d = 6.9/(ring*(f/lo)**-damp*r.uniform(.5, 1.5, count))
    h = np.zeros(len(t))
    for i in range(count): h += a[i]*np.exp(-d[i]*t)*np.sin(2*np.pi*f[i]*t+r.uniform(0, .6))
    return h/np.sqrt((h**2).sum())

def burst(attack, decay):
    t = np.arange(int(SR*decay*8))/SR; return (1-np.exp(-t/attack))*np.exp(-t/decay)

def place(times, amps, n, circ):
    x = np.zeros(n+2)
    for t, a in zip(times, amps):
        p = t*SR
        if circ: p %= n
        if p < 0 or p >= n: continue
        i = int(p); x[i] += a*(1-p+i); x[i+1] += a*(p-i)
    if circ: x[0] += x[n]
    return x[:n]

def space(x, r, circ, wet=.16):
    """A few reflections off ground and wall and a short dull tail."""
    h = np.zeros(int(SR*.45)); h[0] = 1
    for ms, g in ((3.1, .34), (7.7, -.16), (12.9, .13), (21.3, .09)): h[int(ms*SR/1000)] += g
    tail = shape(r.standard_normal(len(h)), [(20, -20), (150, 0), (1200, -3), (5000, -18), (20000, -40)], False)*np.exp(-np.arange(len(h))/SR/.075)
    tail[:int(.012*SR)] = 0; h += wet*tail/np.sqrt((tail**2).sum())
    return conv(x, h, circ)

def rms(x): return np.sqrt((x**2).mean())
def ramp(t, *pts): return np.interp(t, [p[0] for p in pts], [p[1] for p in pts])
def smooth(x, s):
    k = np.hanning(int(s*SR)|1); p = len(k)//2; return np.convolve(np.pad(x, p, 'edge'), k/k.sum(), 'valid')

class Mix:
    """Remembers how loud each part is in the running loop, so start and stop use the same balance."""
    def __init__(s): s.g = {}
    def add(s, name, x, db):
        if name not in s.g: s.g[name] = 10**(db/20)/(rms(x)+1e-12)
        return x*s.g[name]

# ---- shared parts

def clunk(r, n, at, heavy, body, bounce=(0, .021, .036)):
    """A relay or valve: a hard contact that bounces, heard through the casing it is bolted to."""
    x = place([at+b*r.uniform(.8, 1.2) for b in bounce], [heavy*.45**i for i in range(len(bounce))], n, False)
    y = conv(conv(x, burst(.00005, .0009), False), body, False); return y*heavy/(np.abs(y).max()+1e-9)

def turning(r, phase, orders, n, wobble=.004):
    """Tones locked to a shaft. Each wanders in strength and phase, as bearings and load do."""
    x = np.zeros(n)
    for o, a in orders: x += a*np.clip(drift(r, n, 5, .22), 0, 2)*np.sin(2*np.pi*(o*phase+wobble*o**.5*(drift(r, n, 9, 1)-1))+r.uniform(0, 6))
    return x

SQUEAK = 1.                                                # 0 leaves the squeaks out.
def squeaks(r, n, phase, every, amp, pitch, length, body, circ, wander=3):
    """Dry metal sticking and slipping. Tied to a turning part, each a little different."""
    x = np.zeros(n); t = np.arange(n)/SR; lo, hi = phase[0]/every, phase[-1]/every
    come = np.clip(drift(r, n, wander, .35), .25, 1.5)       # They swell and fade. None may stand out, or the loop would show.
    for c in range(int(np.ceil(lo)), int(np.floor(hi))+1):
        at = np.interp(c*every, phase, t)+r.normal(0, .004); i = int(at*SR)
        if not circ and not 0 <= i < n: continue
        a = np.interp(at % (n/SR), t, amp)*np.interp(at % (n/SR), t, come)*r.uniform(.45, 1)
        m = int(length*r.uniform(.6, 1.5)*SR); u = np.arange(m)/m; f = pitch*r.uniform(.94, 1.07)*(1+r.uniform(-.05, .11)*u+.03*np.sin(np.pi*u))
        jit = np.convolve(r.standard_normal(m), np.hanning(65)/8, 'same')
        ph = 2*np.pi*np.cumsum(f*(1+.012*jit))/SR
        g = (np.sin(ph)+.5*np.sin(2*ph+1)+.28*np.sin(3*ph+.5))*(1+.35*jit)*np.sin(np.pi*u**.7)**1.5*a
        k = (np.arange(m)+i) % n if circ else np.arange(m)+i; ok = k < n; np.add.at(x, k[ok], g[ok])
    y = conv(x, body, circ); return SQUEAK*(.55*x+.45*y*rms(x)/(rms(y)+1e-12))

def fan(r, phase, speed, blades, n, curve, depth=.16):
    """Air noise. Blades chop it, and no two blades are quite alike."""
    chop = np.ones(n)
    for b in range(1, blades*3+1):
        chop += (depth*(1 if b == blades else .45 if b % blades == 0 else .12)*r.uniform(.6, 1.2))*np.sin(2*np.pi*b*phase+r.uniform(0, 6))
    return noise(r, n, curve)*np.clip(chop, 0, None)*drift(r, n, 2.5, .07)*speed**2.6

# ---- diesel: six cylinders at 1500 rpm

# Two balances of the same engine: heavy exhaust, or close by with the block rattling.
DIESEL = {'a': dict(exhaust=-6, rasp=-12.5, block=-9.5, shed=-14, ticks=-23, panel=-10, fan=-18), 'b': dict(exhaust=-9, rasp=-11.5, block=-6, shed=-10.5, ticks=-18.5, panel=-12, fan=-15.5)}

def diesel(part, lv):
    r0 = np.random.default_rng(30); own = np.array([.10, -.16, .05, .20, -.10, -.06]); late = r0.normal(0, .0035, 6)
    block = modes(r0, 170, 420, 5200, .055, -5, 1200); own_path = [modes(r0, 60, 330*r0.uniform(.8, 1.3), 3600, .045, -6, 900) for k in range(6)]; ticker = modes(r0, 90, 2200, 9000, .014, -3, 4000)
    panel = modes(r0, 120, 48, 900, .20, -5, 150); shed = modes(r0, 160, 160, 3500, .16, -7, 400)
    pipe = np.zeros(SR//2); lag = int(.0118*SR); g = 1.
    for i in range(14):                                    # Pressure runs up and down the exhaust pipe.
        w = 3+4*i; pipe[i*lag:i*lag+2*w+1] += g*np.hanning(2*w+3)[1:-1]/(w+1); g *= -.56
    mix = Mix(); r1 = np.random.default_rng(31)
    def run(r, n, phase, fuel, speed, circ, starter=None):
        t = np.arange(n)/SR; lo, hi = phase[0], phase[-1]
        fire, fa, tick, ta, who = [], [], [], [], []
        for c in range(int(np.floor(lo))-1, int(np.ceil(hi))+1):
            q = r.normal(1, .03)
            for k in range(6):
                u = c+k/6+late[k]+r.normal(0, .0013)
                if lo <= u < hi:
                    s = np.interp(u, phase, t); f = np.interp(s, t, fuel); v = np.interp(s, t, speed)
                    fire.append(s); who.append(k); fa.append((q*(1+own[k])*max(.3, r.normal(1, .06)), f, v))
                for w, a in ((.31, 1.), (.52, .7), (.07, .5)):
                    u2 = u+w+r.normal(0, .002)
                    if lo <= u2 < hi: s = np.interp(u2, phase, t); tick.append(s); ta.append(a*r.uniform(.5, 1.4)*np.interp(s, t, speed)**1.5)
        puff = place([s+.006 for s in fire], [a*(.22*v+.78*f) for a, f, v in fa], n, circ)
        hit = [a**2.5*f*r.uniform(.72, 1.3) for a, f, v in fa]
        # Fuel catches in two steps, a light tap and then the main charge.
        tap = [x-.0011*r.uniform(.8, 1.2) for x in fire]
        knock = place(fire, hit, n, circ)+place(tap, [.38*h for h in hit], n, circ)
        ticks = place(tick, ta, n, circ)
        flow = conv(np.clip(puff, 0, None), burst(.0012, .0052), circ)
        low = conv(flow-.55*conv(puff, burst(.004, .009), circ), pipe, circ)
        exhaust = shape(low, [(15, -18), (40, 0), (190, 0), (420, -9), (1100, -24), (4000, -46), (20000, -80)], circ)
        rasp = shape(conv(noise(r, n, [(60, -10), (300, 0), (1500, -3), (5000, -16), (20000, -40)])*flow, pipe, circ), [(30, -12), (200, 0), (2500, -4), (20000, -30)], circ)
        crack = conv(knock, burst(.00004, .00045), circ)+.5*conv(knock, burst(.0001, .0022), circ)*r.standard_normal(n)
        # Each cylinder reaches the ear through different metal, which is what makes an engine chug.
        path = np.zeros(n)
        for k in range(6):
            i = [j for j in range(len(fire)) if who[j] == k]
            one = place([fire[j] for j in i], [hit[j] for j in i], n, circ)+place([tap[j] for j in i], [.38*hit[j] for j in i], n, circ)
            path += conv(conv(one, burst(.00006, .0007), circ), own_path[k], circ)
        shake = conv(knock, burst(.0006, .004), circ)+.4*conv(puff, burst(.001, .006), circ)
        x = mix.add('exhaust', np.tanh(mix.add('drive', exhaust, -7)), lv['exhaust'])+mix.add('rasp', rasp, lv['rasp'])
        x += mix.add('block', conv(crack, block, circ), lv['block']-3)+mix.add('path', path, lv['block']-2)+mix.add('shed', conv(crack, shed, circ), lv['shed'])
        x += mix.add('ticks', conv(conv(ticks, burst(.00003, .0003), circ), ticker, circ), lv['ticks'])
        x += mix.add('panel', conv(shake, panel, circ), lv['panel'])
        x += mix.add('fan', fan(r, phase*2*1.18, speed, 7, n, [(40, -14), (180, 0), (900, -4), (3000, -12), (9000, -28), (20000, -55)], .2), lv['fan'])
        x += mix.add('gears', turning(r, phase*2, [(19, .7), (27, 1), (38, .4), (54, .3)], n, .05)*speed**2, -36)
        sq = np.random.default_rng(38)
        x += mix.add('belt', squeaks(sq, n, phase, 2.5, np.clip(speed, 0, 1)**.7*(speed > .12), 1750, .045, block, circ), -33.5)
        if starter is not None: x += starter(r, n, t, phase, block, panel)
        return x
    n = LOOP*SR; t = np.arange(n+1)/SR
    if part == 'loop': return run(r1, n, 12.5*np.arange(n)/SR, np.ones(n), np.ones(n), True), mix, run
    raise ValueError

def crank(r, n, t, phase, block, panel):
    """Starter pinion growl, sagging as each cylinder comes up on compression."""
    on = smooth(ramp(t, (0, 0), (.09, 0), (.1, 1), (1.42, 1), (1.47, 0), (9, 0)), .012)
    v = np.gradient(phase)*SR; teeth = np.cumsum(v*2*46)/SR
    # Every tooth lands a little differently, so this is a rain of taps on the flywheel and not a tone.
    at = np.interp(np.arange(np.ceil(teeth[0]), teeth[int(1.5*SR)]), teeth, t); at = at+r.normal(0, .00035, len(at))
    k = place(at, r.uniform(.25, 1.5, len(at))*(1+.35*np.sin(2*np.pi*np.arange(len(at))/9)), n, False)
    load = 1-.5*np.cos(2*np.pi*phase*6)
    whir = noise(r, n, [(100, -20), (700, 0), (2600, -3), (7000, -20), (20000, -45)])
    g = conv(conv(k*on*load, burst(.00005, .0006), False), block, False); g = g/(rms(g[:int(1.4*SR)])+1e-9)+.35*whir/rms(whir)*on*load
    puffs = noise(r, n, [(40, -6), (150, 0), (500, -8), (2000, -26), (20000, -60)]); puffs = puffs/rms(puffs)*np.clip(np.cos(2*np.pi*phase*6), 0, None)**3*on
    g = shape(g, [(60, -12), (300, 0), (2600, -2), (6000, -14), (20000, -50)], False)+.9*puffs
    return g/(np.abs(g).max()+1e-9)*1.7+clunk(r, n, .085, 1, panel)*1.3+clunk(r, n, .09, 1, block)*1.0

def fit_phase(rate, end):
    p = np.cumsum(rate)/SR; return p-p[-1]+end-rate[-1]/SR   # Lands in step with the loop.

def make_diesel(take):
    loop, mix, run = diesel('loop', DIESEL[take]); n = int(5.2*SR); t = np.arange(n)/SR
    dip = ramp(t, (0, 0), (.1, 0), (.22, 1.5), (1.15, 1.75), (1.35, 3.0), (1.75, 6.8), (2.35, 11.6), (2.85, 13.3), (3.35, 12.75), (3.9, 12.42), (4.4, 12.5), (6, 12.5))
    v = smooth(dip, .12); v = v+.45*np.cos(2*np.pi*6*np.cumsum(v)/SR)*(v < 3)*(v > .8); v[t > 4.45] = 12.5
    fuel = smooth(ramp(t, (0, 0), (.98, 0), (1.05, .5), (1.2, .15), (1.3, 1.1), (1.5, .8), (1.9, 1.55), (2.6, 1.35), (3.0, .75), (3.6, 1.), (6, 1.)), .03)
    s = run(np.random.default_rng(33), n, fit_phase(np.maximum(v, .02), 100.), fuel, np.clip(v/12.5, 0, 1.2), False, crank)
    m = int(4.6*SR); q = np.arange(m)/SR
    w = smooth(ramp(q, (0, 12.5), (.55, 12.5), (1.1, 10.2), (1.9, 6.2), (2.6, 2.8), (3.05, .75), (3.2, .02), (9, .02)), .1); w[q < .5] = 12.5
    p = np.cumsum(w)/SR-w[0]/SR; f = smooth(ramp(q, (0, 1), (.55, 1), (.62, .12), (.8, 0), (9, 0)), .03)
    e = run(np.random.default_rng(34), m, p, f, np.clip(w/12.5, 0, 1), False)
    e += rock(np.random.default_rng(35), m, 3.12)*1.3
    return finish(loop, s, e, 40, .22)

def rock(r, n, at):
    """The engine swings back on its mounts and settles."""
    body = modes(r, 60, 45, 500, .22, -7, 100); x = place([at, at+.19, at+.33], [1, .5, .2], n, False)
    y = conv(conv(x, burst(.004, .016), False), body, False); return y/(np.abs(y).max()+1e-9)

# ---- air conditioner: an old outdoor unit, compressor on 60 Hz mains, propeller fan

def make_aircon():
    r0 = np.random.default_rng(50); shell = modes(r0, 150, 85, 2600, .14, -6, 250); tin = modes(r0, 170, 500, 7000, .06, -3, 1800); can = modes(r0, 60, 60, 700, .12, -4, 120)
    mix = Mix()
    def run(r, n, comp, fanp, cv, fv, mains, circ):
        t = np.arange(n)/SR
        beat = np.zeros(n); ph = comp % 1                   # One squeeze per turn, sharper on the way up.
        beat = (np.exp(3.2*np.cos(2*np.pi*(comp+.05*np.sin(2*np.pi*comp))))/24.5-.2)*cv*drift(r, n, 6, .06)
        gas = np.clip(beat, 0, None)*noise(r, n, [(100, -20), (500, 0), (2500, -4), (7000, -20), (20000, -50)])
        hum = np.sin(2*np.pi*120*t)+.5*np.sin(2*np.pi*240*t+1)+.22*np.sin(2*np.pi*360*t+2)+.12*np.sin(2*np.pi*480*t)
        hum = np.tanh(1.6*hum*drift(r, n, 3, .08))*mains
        # Loose sheet metal only touches at the top of each swing, and not every time.
        buzz = np.clip(np.sin(2*np.pi*120*t+.4)-.72+.12*(drift(r, n, 14, 1)-1), 0, None)*mains*cv; buzz = np.diff(buzz, prepend=buzz[-1] if circ else 0)
        x = mix.add('comp', conv(beat, can, circ), -9)+mix.add('shell', conv(np.diff(beat, prepend=beat[-1] if circ else 0)+.02*gas, shell, circ), -12)
        x += mix.add('gas', gas, -22)+mix.add('hum', conv(hum, shell[:SR//8], circ), -17)+mix.add('buzz', conv(buzz, tin, circ), -23)
        x += mix.add('fan', fan(r, fanp, fv, 4, n, [(25, -16), (70, -3), (220, 0), (700, -3), (1800, -9), (5000, -22), (12000, -40), (20000, -60)], .2), -6.5)
        x += mix.add('hub', turning(r, fanp, [(1, 1), (4, 1.3), (8, .5)], n, .02)*fv**2, -21)
        x += mix.add('grille', conv(noise(r, n, [(200, -10), (1000, 0), (5000, -8), (20000, -40)])*fv**3*(1+.25*np.sin(2*np.pi*4*fanp)), tin, circ), -20)
        x += mix.add('bearing', squeaks(np.random.default_rng(58), n, fanp, 3, np.clip(fv*(2.1-1.1*fv), 0, 1.3)*(fv > .07), 2150, .06, tin, circ), -32)
        return x
    n = LOOP*SR; k = np.arange(n)/SR; o = np.ones(n)
    loop = run(np.random.default_rng(51), n, 58*k, 14.25*k, o, o, o, True)
    n = int(5.4*SR); t = np.arange(n)/SR
    cv = smooth(ramp(t, (0, 0), (.2, 0), (.24, .25), (.42, 1.25), (.7, 1.05), (1, 1), (9, 1)), .03); cr = smooth(ramp(t, (0, 0), (.2, 0), (.45, 50), (.8, 58), (9, 58)), .05); cr[t > 1.2] = 58
    fv = smooth(ramp(t, (0, 0), (.22, 0), (.8, .28), (1.8, .72), (2.8, .94), (3.8, 1), (9, 1)), .3); fv[t > 4.2] = 1
    kick = 1+1.6*np.exp(-np.clip(t-.2, 0, None)/.13)*(t > .2)
    s = run(np.random.default_rng(52), n, fit_phase(cr, 58.*LOOP), fit_phase(14.25*fv, 14.25*LOOP), cv*kick, fv, (t > .2)*kick, False)
    r = np.random.default_rng(53); s += clunk(r, n, .2, 1, tin)*1.4+clunk(r, n, .203, 1, shell)*1.8
    m = int(5.4*SR); q = np.arange(m)/SR
    off = smooth(ramp(q, (0, 1), (.6, 1), (.63, .8), (.86, .25), (1.0, 0), (9, 0)), .02); cr = smooth(ramp(q, (0, 58), (.6, 58), (1.0, 14), (9, 5)), .05); cr[q < .55] = 58
    fv = ramp(q, (0, 1), (.62, 1))*np.exp(-np.clip(q-.62, 0, None)/1.15)*ramp(q, (0, 1), (4.4, 1), (5.3, 0)); fv = smooth(fv, .1); fv[q < .5] = 1
    e = run(np.random.default_rng(54), m, np.cumsum(cr)/SR-cr[0]/SR, np.cumsum(14.25*fv)/SR-14.25/SR, off, fv, (q < .61)*1., False)
    e += clunk(r, m, .61, 1, tin)*1.0+clunk(r, m, .612, 1, shell)*1.3+rock(np.random.default_rng(55), m, .97)*1.0
    return finish(loop, s, e, 60, .2)

# ---- heat pump: slow wide fan, inverter compressor that winds up, reversing valve

def make_heatpump():
    r0 = np.random.default_rng(70); shell = modes(r0, 170, 70, 2200, .12, -8, 220); valve = modes(r0, 80, 700, 6500, .035, -2, 2000)
    mix = Mix()
    def run(r, n, comp, fanp, cv, fv, circ):
        roll = (np.exp(1.4*np.cos(2*np.pi*comp))/4.06-.4)*cv**1.2*drift(r, n, 4, .05)
        mag = turning(r, comp, [(6, 1), (12, .55), (18, .22), (24, .13)], n, .035)*cv**1.4   # Six magnetic pulls a turn.
        x = mix.add('roll', conv(roll, shell, circ), -10)+mix.add('mag', conv(mag, shell[:SR//10], circ), -16.5)
        x += mix.add('fan', fan(r, fanp, fv, 3, n, [(20, -10), (60, 0), (200, -1), (500, -5), (1200, -12), (3500, -25), (9000, -44), (20000, -65)], .24), -5.5)
        x += mix.add('hub', turning(r, fanp, [(1, .7), (3, 1.2), (6, .6)], n, .02)*fv**2, -20)
        x += mix.add('flow', noise(r, n, [(200, -30), (900, -4), (2200, 0), (4500, -8), (12000, -36), (20000, -60)])*drift(r, n, 7, .22)*cv, -27)
        return x
    n = LOOP*SR; k = np.arange(n)/SR; o = np.ones(n)
    loop = run(np.random.default_rng(71), n, 46*k, 9.5*k, o, o, True)
    n = int(6.6*SR); t = np.arange(n)/SR
    fv = smooth(ramp(t, (0, 0), (.3, 0), (1.4, .45), (2.8, .9), (3.8, 1), (9, 1)), .35); fv[t > 4.4] = 1
    cr = smooth(ramp(t, (0, 0), (1.1, 0), (1.5, 14), (2.6, 24), (3.3, 26), (4.7, 46), (9, 46)), .3); cr[t > 5.2] = 46; cv = np.clip(cr/46, 0, 1)
    r = np.random.default_rng(72)
    s = run(r, n, fit_phase(np.maximum(cr, .01), 46.*LOOP), fit_phase(np.maximum(9.5*fv, .01), 9.5*LOOP), cv, fv, False)
    def hiss(n, at, size):
        u = np.arange(n)/SR-at; env = np.where(u > 0, (1-np.exp(-np.clip(u, 0, None)/.012))*(.75*np.exp(-np.clip(u, 0, None)/.16)+.25*np.exp(-np.clip(u, 0, None)/.6)), 0)
        a = noise(r, n, [(200, -40), (900, -14), (2600, 0), (6500, -3), (12000, -18), (20000, -40)]); a = a/rms(a)
        return size*env*(a+.8*conv(a*env, valve, False)/6)
    s += hiss(n, .16, .75)+clunk(r, n, .15, 1, valve)*1.3+clunk(r, n, .152, 1, shell)*1.2
    m = int(5.6*SR); q = np.arange(m)/SR
    cr = smooth(ramp(q, (0, 46), (.6, 46), (2.1, 17), (2.4, 0), (9, 0)), .2); cr[q < .45] = 46
    fv = ramp(q, (0, 1), (1.2, 1))*np.exp(-np.clip(q-1.2, 0, None)/1.2)*ramp(q, (0, 1), (4.6, 1), (5.5, 0)); fv = smooth(fv, .2); fv[q < .9] = 1
    e = run(r, m, np.cumsum(cr)/SR-46/SR, np.cumsum(9.5*fv)/SR-9.5/SR, np.clip(cr/46, 0, 1), fv, False)
    e += hiss(m, 2.45, .38)+clunk(r, m, 2.44, 1, valve)*.8
    return finish(loop, s, e, 80, .2)

# ---- gas furnace: inducer, igniter, burners catching, then the house blower

# Two balances: standing at the open burner door, or hearing the cabinet and the air it moves.
FURNACE = {'a': dict(low=-6, mid=-10, tubes=-9, cab=-12, jet=-21, blower=-14, duct=-16), 'b': dict(low=-11, mid=-12, tubes=-12, cab=-12.5, jet=-26, blower=-8, duct=-14)}

def make_furnace(take):
    lv = FURNACE[take]
    r0 = np.random.default_rng(90); cab = modes(r0, 160, 60, 1900, .16, -8, 180); tubes = modes(r0, 26, 70, 620, .075, -5, 160, .3); ping = modes(r0, 40, 1200, 6000, .09, -2, 2500); duct = modes(r0, 34, 38, 420, .16, -7, 90, .4)
    mix = Mix()
    def run(r, n, ind, blow, iv, bv, fire, circ, extra=None):
        # A flame front tears at random. Low and high parts of the roar waver separately, as eddies of each size do.
        def uneven(lo, hi, depth): return np.clip(1+depth*(lambda y: y/y.std())(noise(r, n, [(.4, -14), (lo, 0), (hi, 0), (hi*2.5, -30), (20000, -120)])), .12, None)
        low = noise(r, n, [(18, -20), (45, -4), (95, 0), (170, -5), (300, -18), (900, -45), (20000, -90)])*uneven(2, 9, .27)*fire
        mid = noise(r, n, [(60, -30), (190, -4), (420, 0), (900, -7), (2200, -20), (6000, -40), (20000, -70)])*uneven(5, 26, .22)*fire
        jet = noise(r, n, [(300, -34), (1200, -6), (2600, 0), (5200, -5), (9000, -16), (20000, -40)])*uneven(12, 60, .16)*fire
        # Now and then a pocket of gas burns with a soft pop.
        few = np.sort(r.uniform(0, n/SR, int(n/SR*7))); pops = place(few, r.uniform(.1, 1, len(few))**2.5, n, circ)*fire
        x = mix.add('low', low, lv['low'])+mix.add('mid', mid, lv['mid'])+mix.add('tubes', conv(low+mid, tubes, circ), lv['tubes'])
        x += mix.add('cab', conv(low+.6*mid, cab, circ), lv['cab'])+mix.add('jet', jet, lv['jet'])+mix.add('pops', conv(conv(pops, burst(.0008, .005), circ), tubes, circ), -25)
        x += mix.add('inducer', fan(r, ind, iv, 11, n, [(60, -20), (300, -2), (900, 0), (2200, -8), (7000, -28), (20000, -60)], .08)+0, -22)
        x += mix.add('whirr', conv(turning(r, ind, [(1, .8), (2, .4), (11, .25)], n, .03)*iv**1.6, cab, circ), -24)
        x += mix.add('blower', fan(r, blow, bv, 9, n, [(20, -8), (70, 0), (240, -3), (700, -9), (2000, -20), (6000, -38), (20000, -65)], .06), lv['blower'])
        air = noise(r, n, [(20, -6), (55, 0), (160, -6), (500, -20), (20000, -80)])*uneven(1, 5, .14)*bv**2.4
        x += mix.add('duct', conv(air, duct, circ), lv['duct'])
        x += mix.add('mains', conv((np.sin(2*np.pi*120*np.arange(n)/SR)+.35*np.sin(2*np.pi*240*np.arange(n)/SR))*bv**4*drift(r, n, 3, .1), cab[:SR//8], circ), -25)
        x += mix.add('motor', conv(turning(r, blow, [(1, 1), (2, .4), (3, .2)], n, .02)*bv**1.4, cab, circ), -24)
        x += mix.add('bearing', squeaks(np.random.default_rng(98), n, blow, 7, np.clip(bv*(2.1-1.1*bv), 0, 1.3)*(bv > .07), 1180, .10, ping, circ), -34)
        return x
    n = LOOP*SR; k = np.arange(n)/SR; o = np.ones(n)
    loop = run(np.random.default_rng(91), n, 50*k, 17.5*k, o, o, o, True)
    n = int(9*SR); t = np.arange(n)/SR; r = np.random.default_rng(92); lit = 3.05
    iv = smooth(ramp(t, (0, 0), (.15, 0), (.7, .5), (1.5, .93), (2, 1), (20, 1)), .2)
    fire = np.where(t > lit, 1+.5*np.exp(-np.clip(t-lit, 0, None)/.5), 0)*np.clip((t-lit)/.3, 0, 1)
    bv = smooth(ramp(t, (0, 0), (5, 0), (6, .5), (7.2, .95), (7.9, 1), (20, 1)), .3); bv[t > 8.2] = 1
    s = run(r, n, fit_phase(np.maximum(50*iv, .01), 50.*LOOP), fit_phase(np.maximum(17.5*bv, .01), 17.5*LOOP), iv, bv, fire, False)
    s += clunk(r, n, .14, 1, cab)*.8
    for at in np.arange(2.05, lit+.02, .125): s += clunk(r, n, at+r.normal(0, .004), 1, ping, (0,))*.8
    s += clunk(r, n, 2.0, 1, cab)*1.1
    # The flame jumps from burner to burner. Each one lights its own little pool of gas.
    for k, (gap, size) in enumerate(((0, .75), (.075, 1.), (.16, .8), (.27, .5))):
        u = np.clip(t-lit-gap-r.normal(0, .008), 0, None); up = (1-np.exp(-u/.014))
        deep = noise(r, n, [(18, -12), (40, 0), (85, 0), (170, -9), (400, -26), (20000, -80)]); wide = noise(r, n, [(60, -14), (200, 0), (600, -4), (1600, -14), (5000, -30), (20000, -60)])
        puff = size*(1.5*deep/rms(deep)*up*np.exp(-u/.13)+.75*wide/rms(wide)*up*np.exp(-u/.075))
        s += puff+.35*conv(puff, tubes, False)/3
    s += clunk(r, n, lit+.05, 1, cab)*1.1                       # The cabinet door flexes.
    m = int(7*SR); q = np.arange(m)/SR
    fire = smooth(ramp(q, (0, 1), (.6, 1), (.68, .25), (.85, 0), (20, 0)), .03); iv = np.where(q < 1.1, 1, np.exp(-np.clip(q-1.1, 0, None)/.8)); bv = smooth(np.where(q < 3.3, 1, np.exp(-np.clip(q-3.3, 0, None)/.95)), .1)*ramp(q, (0, 1), (6, 1), (6.9, 0)); bv[q < .5] = 1
    e = run(r, m, np.cumsum(50*iv)/SR-50/SR, np.cumsum(17.5*bv)/SR-17.5/SR, iv, bv, fire, False)
    e += clunk(r, m, .6, 1, cab)*1.2
    for at, a in ((1.7, .22), (2.6, .3), (3.9, .16), (4.7, .22)): e += clunk(r, m, at, a, ping, (0,))       # Hot metal ticking as it cools.
    return finish(loop, s, e, 100, .16)

def make_transfer():
    """One throw of the big switch: solenoid, spring, the blades landing, then the cabinet ringing down."""
    r = np.random.default_rng(41); n = int(1.5*SR); t = np.arange(n)/SR
    door = modes(r, 60, 95, 2600, .22, -5, 300); blades = modes(r, 46, 420, 7200, .09, -2, 1500); frame = modes(r, 24, 48, 420, .16, -3, 110)
    pull = np.sin(2*np.pi*120*t)*ramp(t, (0, 0), (.01, 1), (.10, 1), (.115, 0), (2, 0)); pull = conv(pull+.3*np.sign(pull)*np.abs(pull)**3, door, False)
    spring = np.zeros(n)
    for f, a in ((610, 1), (1370, .6), (2440, .35), (3890, .2)): spring += a*np.sin(2*np.pi*f*t*(1+.004*np.sin(2*np.pi*17*t)))*np.exp(-np.maximum(t-.105, 0)/.07)*(t > .105)
    x = .10*pull/np.abs(pull).max()+.035*spring
    x += clunk(r, n, .100, .30, blades, (0, .012))                                  # The latch lets go.
    x += clunk(r, n, .165, 1.0, frame, (0, .027, .046))+clunk(r, n, .165, .62, door, (0, .024, .043, .058))+clunk(r, n, .167, .34, blades, (0, .009, .021, .034))
    x += clunk(r, n, .345, .12, blades, (0, .014))                                  # The solenoid drops back.
    x = space(x, r, False, .14); x *= .80/np.abs(x).max(); f = int(.3*SR); x[-f:] *= np.linspace(1, 0, f)**2; x[:40] *= np.linspace(0, 1, 40)
    return x

# ---- joining and levels

# Two balances: only the hum, or a little of the valves as well. No moving air in either, because there is no fan.
FRIDGE = {'a': dict(hum=-7, body=-10, valve=-30, buzz=-34, dull=0), 'b': dict(hum=-8, body=-8.5, valve=-20, buzz=-27, dull=8)}

def make_fridge(take):
    """A small sealed piston compressor. Dry and steady: motor hum, a tick of the valves each stroke, a little panel buzz.
    Nothing here may wander in pitch or swell slowly, or it starts to sound like water."""
    lv = FRIDGE[take]
    r0 = np.random.default_rng(130); can = modes(r0, 60, 110, 1400, .018, -5, 260); reed = modes(r0, 70, 900, 4800, .006, -3, 1900)
    sheet = modes(r0, 90, 280, 3200, .02, -7, 700); racks = modes(r0, 90, 900, 6500, .05, -3, 2200)
    mix = Mix()
    # The core of the motor pulls twice each mains cycle. The overtones make it a hum instead of a tone.
    tones = [(120, 1, 0), (240, .5, 1), (360, .2, 2.2), (480, .09, .6), (600, .035, 1.7)]
    def run(r, n, comp, cv, mains, circ):
        t = np.arange(n)/SR; still = drift(r, n, 14, .012)
        hum = sum(a*np.sin(2*np.pi*f*t+p) for f, a, p in tones)*mains*still
        # Even orders of the crank fall next to the mains tones and beat with them, so they stay low.
        stroke = turning(r, comp, [(1, .7), (2, .1), (3, .5), (4, .05), (5, .3), (7, .16), (9, .1)], n, .003)*cv
        x = mix.add('hum', hum, lv['hum'])+mix.add('body', conv(stroke, can, circ), lv['body'])
        # Suction and discharge reeds slap shut at two points of each turn.
        hit = np.zeros(n); c = np.asarray(comp)
        for at, a in ((.22, 1), (.71, .6)):
            k = np.flatnonzero(np.diff(np.floor(c-at)) > 0); hit[k] += a*r.uniform(.86, 1.14, len(k))*np.asarray(cv)[k]
        x += mix.add('valve', conv(hit, reed, circ), lv['valve'])
        # A panel touching the frame only on the loud half of each pull.
        x += mix.add('buzz', conv(np.clip(np.sin(2*np.pi*120*t)-.72, 0, None)*mains*still, sheet, circ), lv['buzz'])
        return x
    # Everything is heard through a welded steel can and the back of the cabinet.
    can_wall = [(20, -8), (60, 0), (260, 0), (500, -5), (900, -13+lv['dull']), (1800, -24+lv['dull']), (4000, -38+lv['dull']), (20000, -70)]
    n = LOOP*SR; k = np.arange(n)/SR; o = np.ones(n)
    loop = run(np.random.default_rng(131), n, 58.5*k, o, o, True)
    # Relay, a hard pull while the motor is stalled, then up to speed in a third of a second.
    n = int(2.6*SR); t = np.arange(n)/SR; r = np.random.default_rng(132)
    cr = smooth(ramp(t, (0, 0), (.2, 0), (.32, 40), (.5, 58.5), (9, 58.5)), .03); cr[t > .8] = 58.5
    cv = smooth(ramp(t, (0, 0), (.2, 0), (.26, .5), (.42, 1.3), (.8, 1), (9, 1)), .02); on = (t > .2)*np.minimum(1, np.clip(t-.2, 0, None)/.006)
    pull = on*(1+1.5*np.exp(-np.clip(t-.32, 0, None)/.05)*(t > .32)+1.5*((t > .2) & (t <= .32)))
    s = run(r, n, fit_phase(np.maximum(cr, .01), 58.5*LOOP), cv, pull, False)
    s += clunk(r, n, .2, 1, racks)*.42+clunk(r, n, .203, 1, can)*.8+clunk(r, n, .5, 1, racks)*.2
    m = int(1.9*SR); q = np.arange(m)/SR; r = np.random.default_rng(133)
    cr = smooth(ramp(q, (0, 58.5), (.6, 58.5), (.74, 14), (9, 10)), .03); cr[q < .55] = 58.5
    off = smooth(ramp(q, (0, 1), (.6, 1), (.68, .6), (.76, 0), (9, 0)), .012)
    e = run(r, m, np.cumsum(cr)/SR-cr[0]/SR, off, np.clip((.604-q)/.004, 0, 1), False)
    # The can knocks once against its mounts as it stops.
    e += clunk(r, m, .6, 1, racks)*.36+clunk(r, m, .74, 1, can, (0, .06, .125))*1.0+clunk(r, m, .745, 1, racks, (0, .06))*.16
    return finish(shape(loop, can_wall), shape(s, can_wall, False), shape(e, can_wall, False), 120, .05)

def loud(x):
    """Rough K-weighted level."""
    y = shape(x, [(20, -14), (60, -4), (120, 0), (1000, 0), (2500, 3.2), (20000, 4)]); return 20*np.log10(rms(y)+1e-12)-.7

def finish(loop, start, stop, seed, wet):
    out = []
    for x, c in ((loop, True), (start, False), (stop, False)): out.append(space(x, np.random.default_rng(seed), c, wet))
    g = 10**((-21-loud(out[0]))/20); loop, start, stop = [x*g for x in out]
    peak = 10**(-3.5/20); squash = lambda x: np.where(np.abs(x) < .4, x, np.sign(x)*(.4+(peak-.4)*np.tanh((np.abs(x)-.4)/(peak-.4))))
    loop, start, stop = map(squash, (loop, start, stop))
    a = int(.45*SR); hold = int(.1*SR); w = np.sin(np.linspace(0, np.pi/2, a))**2
    start[-a-hold:-hold] = start[-a-hold:-hold]*(1-w)+loop[-a-hold:-hold]*w; start[-hold:] = loop[-hold:]
    stop[:hold] = loop[:hold]; stop[hold:hold+a] = loop[hold:hold+a]*(1-w)+stop[hold:hold+a]*w
    f = int(.004*SR); start[:f] *= np.linspace(0, 1, f); f = int(.25*SR); stop[-f:] *= np.linspace(1, 0, f)**2
    return start, loop, stop

def save(path, x):
    with wave.open(str(path), 'wb') as w:
        w.setparams((1, 2, SR, 0, 'NONE', '')); w.writeframes((np.clip(x, -1, 1)*32767).round().astype('<i2').tobytes())

# ---- storms: wind and rain loops, and thunder built from the shape of the bolt
def make_wind():
    """Air tearing past edges: broad roar whose brightness follows its own gusts, plus a few hollow whistles."""
    r = np.random.default_rng(71); n = SR*16; t = np.arange(n)/SR
    g = drift(r, n, .45, .30); g = np.clip(g, .35, 1.9)
    low = noise(r, n, [(20, -22), (60, -3), (140, 0), (400, -9), (1200, -22), (5000, -44), (20000, -70)])
    mid = noise(r, n, [(100, -40), (300, -8), (700, 0), (1500, -8), (4000, -22), (12000, -42)])
    x = low/rms(low)*g+.55*mid/rms(mid)*g**2.4
    for f, amp in ((310, .16), (455, .11), (690, .06)):      # A whistle bends with the gusts and never holds a pitch.
        bend = f*(1+.10*(g-1)+.03*(drift(r, n, 1.3, 1)-1)); ph = 2*np.pi*np.cumsum(bend)/SR; ph *= np.round(ph[-1]/(2*np.pi))*2*np.pi/ph[-1]
        breath = noise(r, n, [(1, 0), (6, 0), (18, -14), (40, -60)]); breath = .6+.4*breath/rms(breath)
        x += amp*np.sin(ph)*breath*np.clip(g-.75, 0, None)**1.5*2
    return x/np.abs(x).max()*.8

def make_rain():
    """Thousands of separate drops on earth, leaves and metal over a dense wash."""
    r = np.random.default_rng(72); n = SR*10
    wash = noise(r, n, [(60, -34), (250, -17), (900, -5), (2500, 0), (6000, -3), (11000, -10), (20000, -26)]); x = .8*wash/rms(wash)*drift(r, n, .8, .07)
    for count, lo, hi, ring, amp in ((9000, 1800, 7000, .004, 1.5), (2200, 700, 2600, .010, 1.3), (260, 420, 1500, .030, 1.1)):
        hits = place(r.uniform(0, n/SR, count), r.exponential(1, count)*r.choice([-1, 1], count), n, True)
        y = conv(hits, modes(r, 24, lo, hi, ring), True); x += amp*y/rms(y)*.42
    return x/np.abs(x).max()*.8

def make_thunder(seed, near):
    """Every stretch of the bolt is a small explosion. The nearest is heard first and the rest arrives for seconds."""
    r = np.random.default_rng(seed); length = 7.5 if near else 10.5; n = int(SR*length)
    base = 150. if near else 1500.
    # A jagged channel overhead: height against sideways wander gives each piece its own distance.
    k = 900; z = np.linspace(0, 3800, k); wander = np.cumsum(r.normal(0, 1, (k, 2)), 0)*26; d = np.sqrt((base+wander[:, 0])**2+wander[:, 1]**2+z**2)
    when = (d-d.min())/343+.02; amp = (d.min()/d)**1.1*r.lognormal(0, .7, k)
    boom = np.zeros(n); t = np.arange(int(SR*.09))/SR
    wave = lambda T: np.where(t < T, 1-2*t/T, 0)      # The pressure wave of a spark: a sharp rise, then a pull.
    for a, b, T in ((0, .35, .004), (.1, .7, .010), (.25, 1, .022)):
        pick = r.random(k); m = (pick >= a) & (pick <= b); y = conv(place(when[m], amp[m], n, False), wave(T), False); boom += y/(np.abs(y).max()+1e-9)*(.9 if T < .005 and near else .25 if T < .005 else .8)
    e = np.arange(n)/SR
    roll = noise(r, n, [(12, -18), (30, -2), (65, 0), (130, -7), (300, -18), (900, -36), (4000, -70)]); env = np.exp(-e/(1.9 if near else 2.9))*(1-np.exp(-e/(.05 if near else .5)))
    swell = np.clip(drift(r, n, 1.1, .5), .1, 2.4); roll = roll/rms(roll)*env*swell*.30
    x = boom*np.exp(-e/2.2)+roll
    if near:      # The tearing crack just before the bang.
        c = r.standard_normal(n)*np.exp(-np.maximum(e-.06, 0)/.05)*(e < .6)*np.clip(e/.05, 0, 1); x = x+.55*shape(c, [(100, -30), (900, -6), (3000, 0), (9000, -4), (18000, -14)], False)/3
    else: x = shape(x, [(15, 0), (110, 0), (350, -9), (1100, -26), (5000, -50)], False)
    x = np.tanh(x/np.abs(x).max()*(2.4 if near else 1.5)); x = space(x, r, False, .22)
    x *= np.clip((length-e)/1.5, 0, 1); return x/np.abs(x).max()*.93

STORM = {'storm_wind': make_wind, 'storm_rain': make_rain, 'thunder_near1': lambda: make_thunder(81, True), 'thunder_near2': lambda: make_thunder(86, True),
         'thunder_far1': lambda: make_thunder(91, False), 'thunder_far2': lambda: make_thunder(97, False)}
DEMO = False  # One joined file per machine, for listening outside the game.
MAKERS = {'diesel': make_diesel, 'aircon': make_aircon, 'heatpump': make_heatpump, 'furnace': make_furnace, 'fridge': make_fridge}
def build(a):
    name, out = a
    if name in STORM: save(Path(out)/f'{name}.wav', STORM[name]()); return name
    if name == 'transfer': save(Path(out)/'transfer.wav', make_transfer()); return name
    m, _, take = name.partition('_'); s, l, e = MAKERS[m](take) if take else MAKERS[m]()
    if take == 'b': name = m
    for p, x in (('start', s), ('loop', l), ('stop', e)): save(Path(out)/f'{name}_{p}.wav', x)
    if DEMO: save(Path(out)/f'demo_{name}.wav', np.concatenate([s, l, e]))
    return name

if __name__ == '__main__':
    if sys.argv[-1] == 'dry': SQUEAK = 0.; sys.argv.pop()
    want = sys.argv[2:] or ['diesel_b', 'aircon', 'heatpump', 'furnace_b', 'fridge_b', 'transfer', *STORM]
    out = Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
    with ProcessPoolExecutor(4) as p:
        for n in p.map(build, [(k, out) for k in want]): print(n)
