"""Prepares the website's pictures and sounds in docs/media.

First: .\\play.ps1 -Photo -Only site        (clean photos in the real game)
       .\\test-mod.ps1 -Trial icons1 -Suite Icons -Graphics
       .\\test-mod.ps1 -Trial photos1 -Suite Models -Graphics
Then:  python art/site.py <photo folder> <icon photos> <model photos> <manager window.png> <screen photos>     Needs ffmpeg for the sounds.
Give - for the manager window to keep its present picture, and the present sounds with it.
"""
import subprocess, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

photos, icons, models, window, screens = map(Path, sys.argv[1:6])
out = Path('docs/media'); out.mkdir(parents=True, exist_ok=True)

def save(im, name, width, q=80):
    if im.width > width: im = im.resize((width, round(im.height*width/im.width)), Image.LANCZOS)
    im.save(out/f'{name}.webp', quality=q, method=6)

# The game prints its version in the top right corner, so every photo loses its top edge.
for n in ('gate_night', 'solar', 'generators', 'units'):
    im = Image.open(photos/f'site_{n}.png').convert('RGB'); im = im.crop((0, 44, im.width, im.height))
    save(im, n, 1200 if n == 'generators' else 1920, 82)
    if n.startswith('gate'): save(im, n+'_small', 960, 78)
for k in range(8):
    im = Image.open(photos/f'site_snow{k}.png').convert('RGB').crop((0, 44, 1920, 1080))
    save(im, f'snow{k}', 1600, 74)
save(Image.open(models/'hmSwitchboard_dials.png').convert('RGB'), 'Switchboard_dials', 1000, 84)
for shot, name in (('c_climate', 'screen_climate'), ('9_breakers_plant', 'screen_breakers'), ('d_transfer_home', 'screen_transfer'), ('8_crew', 'screen_crew')):     # From the Screens test
    save(Image.open(screens/f'{shot}.png').convert('RGB').crop((417, 225, 1502, 855)), name, 1085, 88)
if str(window) == '-': window = None
if window:
    win = Image.open(window).convert('RGB'); pen = ImageDraw.Draw(win)
    pen.rectangle((284, 40, 896, 63), fill=(21, 21, 19))     # The test ran in a private folder. Show an ordinary one.
    pen.text((291, 43), r'C:\Program Files (x86)\Steam\steamapps\common\7 Days To Die', fill=(235, 226, 200), font=ImageFont.truetype('segoeui.ttf', 14))
    save(win, 'manager', 1044, 90)

# Machines photographed on black and on white give a clean cut-out.
for f in sorted(icons.glob('*_b.png')):
    name = f.name[:-6]
    if name.endswith('New') and name != 'hmIndustrialGeneratorNew' or name in ('hmSmartThermostat', 'hmDuctTool', 'hmGridCell', 'hmHighBayLight', 'hmYardLight', 'hmOutlet'): continue
    b, w = [np.asarray(Image.open(p).convert('RGB')).astype(float)/255 for p in (f, icons/(name+'_w.png'))]
    a = np.clip(1-(w-b).max(2), 0, 1); a[a < .02] = 0
    rgb = np.clip(b/np.maximum(a, .05)[..., None], 0, 1)
    im = Image.fromarray((np.dstack([rgb, a])*255+.5).astype(np.uint8), 'RGBA')
    save(im.crop(im.getchannel('A').getbbox()), 'cut_'+name[2:], 460, 86)

night = Image.open(photos/'site_gate_night.png').convert('RGB').crop((0, 60, 1920, 1068)).resize((1200, 630), Image.LANCZOS)
night.save(out/'share.jpg', quality=86)
icon = Image.open('Handyman/UIAtlases/ItemIconAtlas/hmServiceMeter.png'); icon.save(out/'icon.png')

# One take per machine: it starts, runs for a while and stops.
for n in ('diesel', 'furnace', 'heatpump', 'aircon', 'fridge') if window else ():
    parts = [f'Handyman/Sounds/{n}_{p}.wav' for p in ('start', 'loop', 'stop')]
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', *sum((['-i', p] for p in parts), []), '-filter_complex',
                    '[0:a][1:a][2:a]concat=n=3:v=0:a=1,loudnorm=I=-18:TP=-2', '-ac', '1', '-ar', '44100', '-b:a', '96k', str(out/f'{n}.mp3')], check=True)
