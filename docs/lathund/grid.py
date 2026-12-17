# Rutnät var 50:e punkt på skärmbilder (1x) för att läsa av koordinater.
import sys, json
from PIL import Image, ImageDraw
meta=json.load(open('meta.json'))
for name in sys.argv[1:]:
    parts=name.split(':')
    nm=parts[0]
    im=Image.open(f'shots/{nm}.png').convert('RGB')
    W,H=meta[nm]['w'],meta[nm]['h']
    im=im.resize((W,H))
    if len(parts)>1:
        x,y,w,h=map(int,parts[1].split(','))
        im=im.crop((x,y,x+w,y+h)); ox,oy=x,y
    else: ox,oy=0,0
    d=ImageDraw.Draw(im,'RGBA')
    for gx in range((ox//50)*50, ox+im.width, 50):
        X=gx-ox
        d.line([(X,0),(X,im.height)],fill=(255,0,0,90 if gx%100 else 160))
        if gx%100==0: d.text((X+2,2),str(gx),fill=(255,0,0,255))
    for gy in range((oy//50)*50, oy+im.height, 50):
        Y=gy-oy
        d.line([(0,Y),(im.width,Y)],fill=(0,0,255,90 if gy%100 else 160))
        if gy%100==0: d.text((2,Y+2),str(gy),fill=(0,0,255,255))
    im.save(f'grid/{nm}.png')
