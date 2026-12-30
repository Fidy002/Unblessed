"""Writes the verse that runs around the bans, Art/Effects/BanVerse.png. Its beginning meets its end, so it closes around anything.

    python Tools/write_ban.py [font]      needs Pillow

"A sinner art thou from thy mother's womb. Let not thy sin come into the world."
The letters are those of David Libre Bold, SIL Open Font License 1.1.
"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

VERSE = 'חוטא אתה מבטן אמך׃ אל יבוא חטאך אל העולם׃ '
WIDE, HIGH, BORDER = 8192, 384, 14  # pixels. ban.gdshader takes the proportions from the picture
FONT = sys.argv[1] if len(sys.argv) > 1 else 'C:/Windows/Fonts/DavidLibre-Bold.ttf'

# Large first, then down to size. The first letter stands on the right, so the letters are set from the last to the first.
font = ImageFont.truetype(FONT, 800, layout_engine=ImageFont.Layout.BASIC)
text = VERSE[::-1]
long = round(font.getlength(text))
left, top, right, bottom = font.getbbox(text)
drawn = Image.new('L', (long, bottom - top), 0)
ImageDraw.Draw(drawn).text((0, -top), text, font=font, fill=255)
page = Image.new('L', (WIDE, HIGH), 0)
page.paste(drawn.resize((WIDE, HIGH - 2 * BORDER), Image.LANCZOS), (0, BORDER))
page.save(Path(__file__).resolve().parent.parent / 'Art/Effects/BanVerse.png', optimize=True)
print('letters are', round((WIDE / long) / ((HIGH - 2 * BORDER) / (bottom - top)), 3), 'times as wide as the font has them')
