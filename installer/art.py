"""Draws the icon and the pictures of the installer.

Usage: python -I installer/art.py          (needs Pillow)
Writes launcher/Esl.Launcher/app.ico, docs/images/icon.svg, docs/images/icon.png, installer/dialog.bmp, installer/banner.bmp.

The mark is an E: the bracket is the loader, the glowing bar in the middle is the mod that is plugged in.
"""
import io
import os
import struct
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TILE = (0x2C, 0x33, 0x3A), (0x12, 0x15, 0x18)       # top and bottom of the tile
BRACKET = (0xF1, 0xF4, 0xF6), (0xC3, 0xCB, 0xD2)
EMBER = (0xFF, 0xB0, 0x7A), (0xE0, 0x6F, 0x33)
FACE = (0xF0, 0xF0, 0xF0)                           # dialogs of Windows Installer: check boxes have no other background

# Sizes that a person sees pixel by pixel lie on whole pixels:
# radius of the tile, left, right, top, bar, gap, middle bar. The rest is the large picture, made smaller.
GRID = {
    16: (3, 3, 13, 2, 3, 1, 4),
    20: (4, 4, 16, 3, 3, 2, 4),
    24: (5, 5, 19, 4, 4, 2, 4),
    32: (7, 7, 25, 6, 5, 2, 6),
    40: (9, 9, 31, 7, 6, 3, 8),
    48: (10, 11, 37, 9, 7, 4, 8),
}
LARGE = (112, 118, 394, 104, 72, 40, 80)            # for 512
SIZES = 16, 20, 24, 32, 40, 48, 64, 128, 256


def shapes(size):
    """Tile radius, the three parts of the bracket and the middle bar, each as x0, y0, x1, y1."""
    radius, left, right, top, bar, gap, middle = GRID.get(size) or [value * size / 512 for value in LARGE]
    low = top + bar + gap + middle + gap
    bracket = [(left, top, right, top + bar), (left, top, left + bar, low + bar), (left, low, right, low + bar)]
    start = left + bar + gap
    return radius, bracket, (start, top + bar + gap, right, top + bar + gap + middle)


def gradient(size, colours, y0, y1):
    column = Image.new('RGB', (1, size))
    for y in range(size):
        part = min(1, max(0, (y - y0) / max(1, y1 - y0)))
        column.putpixel((0, y), tuple(round(a + (b - a) * part) for a, b in zip(*colours)))
    return column.resize((size, size))


def draw(size, with_tile=True):
    scale = 8 if size <= 128 else 4
    big = size * scale
    radius, bracket, middle = shapes(size)
    small = size in GRID

    def mask(boxes, corner):
        image = Image.new('L', (big, big))
        pen = ImageDraw.Draw(image)
        for box in boxes:
            pen.rounded_rectangle([box[0] * scale, box[1] * scale, box[2] * scale - 1, box[3] * scale - 1], corner * scale, fill=255)
        return image

    tile = mask([(0, 0, size, size)], radius)
    result = Image.new('RGBA', (big, big))
    if with_tile:
        result.paste(gradient(big, TILE, 0, big), (0, 0), tile)
    if not small:
        glow = mask([middle], 0).filter(ImageFilter.GaussianBlur(26 * big / 512))
        glow = Image.composite(glow.point(lambda value: value * 5 // 10), Image.new('L', (big, big)), tile)
        result.alpha_composite(Image.merge('RGBA', [Image.new('L', (big, big), value) for value in EMBER[1]] + [glow]))
    corner = 0.5 if small else 18 * size / 512
    y0, y1 = bracket[0][1] * scale, bracket[2][3] * scale
    result.paste(gradient(big, BRACKET, y0, y1), (0, 0), mask(bracket, corner))
    result.paste(gradient(big, EMBER, middle[1] * scale, middle[3] * scale), (0, 0), mask([middle], corner))
    return result.resize((size, size), Image.BOX if small else Image.LANCZOS)


def bitmap(image):
    """The old form of one icon picture, which every program reads: BGRA from the bottom up and an empty mask."""
    size = image.width
    pixels = image.transpose(Image.FLIP_TOP_BOTTOM).tobytes('raw', 'BGRA')
    row = (size + 31) // 32 * 4
    return struct.pack('<IiiHHIIiiII', 40, size, size * 2, 1, 32, 0, len(pixels), 0, 0, 0, 0) + pixels + bytes(row * size)


def png(image):
    stream = io.BytesIO()
    image.save(stream, 'PNG', optimize=True)
    return stream.getvalue()


def write_icon(path):
    pictures = [(size, (bitmap if size <= 64 else png)(draw(size))) for size in SIZES]
    offset = 6 + 16 * len(pictures)
    head = struct.pack('<HHH', 0, 1, len(pictures))
    for size, data in pictures:
        head += struct.pack('<BBBBHHII', size % 256, size % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    with open(path, 'wb') as file:
        file.write(head + b''.join(data for _, data in pictures))


def write_svg(path):
    radius, bracket, middle = shapes(512)
    (left, top, right, inner), (_, _, stem, bottom), (_, low, _, _) = bracket
    c = 18

    def stops(name, colours, y0, y1):
        return ('<linearGradient id="%s" gradientUnits="userSpaceOnUse" x1="0" y1="%g" x2="0" y2="%g">'
                '<stop offset="0" stop-color="#%02x%02x%02x"/><stop offset="1" stop-color="#%02x%02x%02x"/></linearGradient>'
                % ((name, y0, y1) + colours[0] + colours[1]))

    outline = ('M%g %g H%g a%d %d 0 0 1 %d %d V%g a%d %d 0 0 1 -%d %d H%g V%g H%g a%d %d 0 0 1 %d %d V%g a%d %d 0 0 1 -%d %d '
               'H%g a%d %d 0 0 1 -%d -%d V%g a%d %d 0 0 1 %d -%d Z') % (
        left + c, top, right - c, c, c, c, c, inner - c, c, c, c, c, stem, low, right - c, c, c, c, c, bottom - c, c, c, c, c,
        left + c, c, c, c, c, top + c, c, c, c, c)
    bar = 'x="%g" y="%g" width="%g" height="%g"' % (middle[0], middle[1], middle[2] - middle[0], middle[3] - middle[1])
    lines = [
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">',
        '  <title>ESL Loader</title>',
        '  <!-- Written by installer/art.py: change it there. -->',
        '  <defs>',
        '    ' + stops('tile', TILE, 0, 512),
        '    ' + stops('bracket', BRACKET, top, bottom),
        '    ' + stops('ember', EMBER, middle[1], middle[3]),
        '    <filter id="glow" x="-60%" y="-160%" width="220%" height="420%"><feGaussianBlur stdDeviation="26"/></filter>',
        '    <clipPath id="edge"><rect width="512" height="512" rx="%g"/></clipPath>' % radius,
        '  </defs>',
        '  <rect width="512" height="512" rx="%g" fill="url(#tile)"/>' % radius,
        '  <g clip-path="url(#edge)"><rect %s fill="#%02x%02x%02x" opacity=".5" filter="url(#glow)"/></g>' % ((bar,) + EMBER[1]),
        '  <path d="%s" fill="url(#bracket)"/>' % outline,
        '  <rect %s rx="%d" fill="url(#ember)"/>' % (bar, c),
        '</svg>',
    ]
    with open(path, 'w', encoding='utf-8', newline='\n') as file:
        file.write('\n'.join(lines) + '\n')


def write_installer_pictures(folder):
    dialog = Image.new('RGB', (493, 312), FACE)
    dialog.paste(gradient(312, TILE, 0, 312).crop((0, 0, 164, 312)), (0, 0))
    mark = draw(156, with_tile=False)
    dialog.paste(mark, (5, 74), mark)
    dialog.save(os.path.join(folder, 'dialog.bmp'))
    banner = Image.new('RGB', (493, 58), 'white')
    mark = draw(40)
    banner.paste(mark, (493 - 40 - 10, 9), mark)
    banner.save(os.path.join(folder, 'banner.bmp'))


if __name__ == '__main__':
    write_icon(os.path.join(ROOT, 'launcher', 'Esl.Launcher', 'app.ico'))
    write_svg(os.path.join(ROOT, 'docs', 'images', 'icon.svg'))
    draw(512).save(os.path.join(ROOT, 'docs', 'images', 'icon.png'), optimize=True)
    write_installer_pictures(os.path.join(ROOT, 'installer'))
