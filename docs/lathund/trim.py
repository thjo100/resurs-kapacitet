# Klipper bort tom bakgrund i botten av några skärmbilder och uppdaterar höjden i meta.json.
import json
from PIL import Image
m = json.load(open('meta.json'))
for n in ['m-karta', 's-uppfolj', 's-flera', 's-sarbar', 's-matris', 's-hinder', 's-perioder']:
    im = Image.open(f'shots/{n}.png').convert('RGB')
    W, H = im.size
    bg, px, y = im.getpixel((W - 3, H - 3)), im.load(), H - 1
    while y > 0 and all(px[x, y] == bg for x in range(0, W, 3)):
        y -= 1
    h = min(H, y + 1 + 24) // 2
    im.crop((0, 0, W, h * 2)).save(f'shots/{n}.png')
    m[n]['h'] = h
json.dump(m, open('meta.json', 'w'))
