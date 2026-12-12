# Körs en gång: python3 gor-ttf.py . Regular Italic Medium SemiBold Bold (kräver pip install fonttools och Inter i /usr/share/fonts).
# Gör om Inter (OTF/CFF) till TrueType och tar bara med de tecken PDF:en behöver.
# Chromium bäddar in CFF-typsnitt som Type 3 i PDF; TrueType bäddas in som vanliga typsnitt.
import sys
from fontTools.ttLib import TTFont, newTable
from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools import subset

def otf_to_ttf(src, dst):
    font = TTFont(src)
    glyph_order = font.getGlyphOrder()
    glyph_set = font.getGlyphSet()
    glyf = newTable('glyf'); glyf.glyphOrder = glyph_order; glyf.glyphs = {}
    for name in glyph_order:
        pen = TTGlyphPen(glyph_set)
        try:
            glyph_set[name].draw(Cu2QuPen(pen, 1.0, reverse_direction=True))
        except Exception:
            pen = TTGlyphPen(glyph_set)
        glyf[name] = pen.glyph()
    font['loca'] = newTable('loca')
    font['glyf'] = glyf
    del font['CFF ']
    if 'VORG' in font: del font['VORG']
    maxp = font['maxp']; maxp.tableVersion = 0x00010000
    for a in ('maxZones','maxTwilightPoints','maxStorage','maxFunctionDefs','maxInstructionDefs','maxStackElements','maxSizeOfInstructions','maxComponentElements'):
        setattr(maxp, a, 0)
    maxp.maxZones = 1
    font['head'].indexToLocFormat = 0
    font['head'].glyphDataFormat = 0
    font['post'].formatType = 2.0
    font['post'].extraNames = []; font['post'].mapping = {}
    font.sfntVersion = '\x00\x01\x00\x00'
    font.recalcBBoxes = True
    font.save(dst)
    # Latin-1, Latin Extended-A, skiljetecken, pilar, bocken och några symboler.
    opts = subset.Options()
    opts.layout_features = ['kern', 'liga', 'calt', 'tnum', 'cv11', 'ss01', 'case']
    opts.name_IDs = ['*']; opts.notdef_outline = True; opts.hinting = False
    f = TTFont(dst)
    s = subset.Subsetter(opts)
    s.populate(unicodes=list(range(0x20, 0x17F)) + list(range(0x2000, 0x2070)) + list(range(0x2190, 0x21FF)) + [0x2212, 0x2713, 0x2715, 0x25B2, 0x00D7, 0x2026, 0x2248, 0x2211, 0x03A3, 0x2318])
    s.subset(f)
    f.save(dst)

for w in sys.argv[2:]:
    otf_to_ttf(f'/usr/share/fonts/opentype/inter/Inter-{w}.otf', f'{sys.argv[1]}/Inter-{w}.ttf')
    print('ok', w)
