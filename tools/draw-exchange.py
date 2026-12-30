"""Draws the "Market Ratio" sign and the digits the reader compares with, and the exchange windows the tests use.

Everything is drawn from letters and boxes; no picture of the game or of anyone's PC goes in.
Usage: python3 tools/draw-exchange.py <Fontin SmallCaps .ttf> <Fontin Regular .ttf>   (needs Pillow; the fonts are not part of this repository)
"""
import os, sys
from PIL import Image, ImageDraw, ImageFont

small_caps, regular = sys.argv[1:3]
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
FINE = 4  # drawn larger and shrunk, for smooth letters


def write(draw, x, y, text, font, size, color, anchor="ls"):
    font = ImageFont.truetype(font, size * FINE)
    at = (x * FINE, y * FINE)
    draw.text(at, text, font=font, fill=(8, 8, 8), anchor=anchor, stroke_width=2 * FINE, stroke_fill=(8, 8, 8))
    draw.text(at, text, font=font, fill=color, anchor=anchor)


def shrink(picture):
    return picture.resize((picture.width // FINE, picture.height // FINE), Image.LANCZOS)


sign = Image.new("RGB", (166 * FINE, 32 * FINE), (34, 34, 34))
write(ImageDraw.Draw(sign), 6, 26, "Market Ratio", small_caps, 25.25, (170, 170, 170))
shrink(sign).crop((0, 4, 166, 31)).convert("L").save(os.path.join(root, "data", "ui", "exchange-market-ratio.png"))

# The ten digits side by side, dark on light, for reading the ratio. Each row is bolder: how bold they look depends on the size of the game.
digits = Image.new("L", (640, 80 * 4), 255)
for weight in range(4):
    for i in range(10):
        ImageDraw.Draw(digits).text((64 * i + 32, 80 * weight + 58), str(i), font=ImageFont.truetype(regular, 72), fill=0, anchor="ms", stroke_width=weight)
digits.save(os.path.join(root, "data", "ui", "exchange-digits.png"))


def window(name, want, have, first, second):
    picture = Image.new("RGB", (1041 * FINE, 440 * FINE), (40, 36, 33))
    draw = ImageDraw.Draw(picture)

    def box(x, y, width, height, fill, line=(92, 84, 74)):
        draw.rectangle([v * FINE for v in (x, y, x + width, y + height)], fill=fill, outline=line, width=FINE)

    write(draw, 520, 32, "Currency Exchange", small_caps, 32, (190, 200, 210), "ms")
    box(385, 52, 272, 66, (34, 32, 30))
    draw.ellipse([v * FINE for v in (428, 64, 452, 84)], outline=(200, 170, 110), width=2 * FINE)
    write(draw, 465, 84, "Market Ratio", small_caps, 25.25, (190, 168, 130))
    write(draw, 520, 112, f"{first} : {second}", regular, 23, (225, 215, 195), "ms")
    for x, label, color in ((190, "I Want", (150, 170, 50)), (855, "I Have", (190, 110, 50))):
        write(draw, x, 110, label, small_caps, 25, color, "ms")
    for x, lines in ((45, want), (710, have)):
        box(x, 131, 290, 58, (16, 14, 13))
        draw.ellipse([v * FINE for v in (x + 6, 140, x + 46, 180)], fill=(90, 100, 130))
        for i, line in enumerate(lines):
            write(draw, x + 57, (168 if len(lines) == 1 else 155 + 27 * i), line, regular, 23, (245, 235, 205))
    for x, number in ((350, first), (593, second)):
        box(x, 141, 102, 38, (22, 20, 18), (120, 90, 60))
        write(draw, x + 8, 168, number, regular, 22, (110, 105, 95))
    write(draw, 520, 167, f"{first} : {second}", regular, 23, (225, 215, 195), "ms")
    box(408, 242, 226, 48, (30, 29, 28))
    write(draw, 520, 275, "Place Order", small_caps, 25, (230, 225, 215), "ms")
    folder = os.path.join(root, "tests", "fixtures", "exchange")
    os.makedirs(folder, exist_ok=True)
    shrink(picture).save(os.path.join(folder, name + ".png"))


orb, exalted = ("Greater Orb of", "Transmutation"), ("Exalted Orb",)
window("sell-1-4", exalted, orb, "1", "4")
window("buy-1-1", orb, exalted, "1", "1")
window("sell-1-12.5", exalted, orb, "1", "12.5")
window("sell-158.5-1", exalted, ("Divine Orb",), "158.5", "1")
window("sell-1,250-1", exalted, ("Mirror of", "Kalandra"), "1,250", "1")
window("sell-1-37.69", exalted, orb, "1", "37.69")
window("buy-2.48-1", orb, exalted, "2.48", "1")
window("sell-13,570-1", exalted, ("Mirror of", "Kalandra"), "13,570", "1")
window("sell-10-869", exalted, orb, "10", "869")


# The list that opens under "I Have", on its page "Owned": three boxes in a row, with how many the player has in the corner.
def owned(name, items):
    rows = (len(items) + 2) // 3
    picture = Image.new("RGB", (930 * FINE, (70 + 63 * rows) * FINE), (92, 90, 86))
    draw = ImageDraw.Draw(picture)
    write(draw, 465, 36, "Runes", small_caps, 24, (190, 185, 175), "ms")
    for i, (count, lines) in enumerate(items):
        x, y = 20 + 297 * (i % 3), 50 + 63 * (i // 3)
        draw.rectangle([v * FINE for v in (x, y, x + 287, y + 53)], fill=(50, 47, 44), outline=(150, 140, 110), width=FINE)
        draw.rectangle([v * FINE for v in (x + 1, y + 1, x + 52, y + 52)], fill=(18, 17, 16))
        draw.ellipse([v * FINE for v in (x + 5, y + 5, x + 49, y + 49)], fill=(40, 50, 90), outline=(120, 190, 250), width=2 * FINE)
        write(draw, x + 1, y + 16, str(count), regular, 17.5, (255, 255, 255))
        for j, line in enumerate(lines):
            write(draw, x + 56, y + (33 if len(lines) == 1 else 21 + 25 * j), line, regular, 23, (250, 235, 180))
    shrink(picture).save(os.path.join(root, "tests", "fixtures", "exchange", name + ".png"))


owned("owned", [(3, ("Lesser Glacial Rune",)), (11, ("Greater Mind Rune",)), (250, ("Greater Inspiration", "Rune")),
    (4, ("Robust Rune",)), (5, ("Greater Robust Rune",)), (68, ("Omen of the", "Sovereign")),
    (1, ("Warding Rune of", "Courage")), (97, ("Exalted Orb",)), (1234, ("Orb of Transmutation",)), (2, ("Omen of the Liege",)), (40, ("Greater Orb of", "Transmutation"))])
