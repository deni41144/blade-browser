"""Rebuild versioned README graphics from the clean overlay and offline Gecko/WPF captures."""
import argparse
import json
from pathlib import Path
import shutil

from PIL import Image, ImageDraw, ImageFont, ImageOps


FONTS = Path('C:/Windows/Fonts')
INK = '#f6f4fc'
SUB = '#c2bad3'
LILAC = '#cfafff'
MINT = '#9be8d5'
BG = '#0b0a11'


def text(canvas, x, y, label, size, color=INK, face='segoeuib', anchor='lt'):
    font = ImageFont.truetype(str(FONTS / (face + '.ttf')), size)
    draw = ImageDraw.Draw(canvas)
    bounds = draw.textbbox((x, y), label, font=font, anchor=anchor)
    if bounds[0] < 0 or bounds[2] > canvas.width or bounds[3] > canvas.height:
        raise ValueError(label)
    draw.text((x, y), label, font=font, fill=color, anchor=anchor)


def place(canvas, path, box, radius=0):
    x, y, w, h = box
    with Image.open(path) as src, ImageOps.fit(src, (w, h), method=Image.Resampling.LANCZOS) as image:
        with Image.new('L', image.size) as mask:
            ImageDraw.Draw(mask).rounded_rectangle((0, 0, w-1, h-1), radius, fill=255)
            canvas.paste(image, (x, y), mask)
    ImageDraw.Draw(canvas).rounded_rectangle((x, y, x+w-1, y+h-1), radius, outline='#383545', width=2)


def editions(chrome):
    # Reuse labels and palette colors in the actual UI registry, not a second list.
    source = (chrome/'JS/BladeCore.uc.js').read_text(encoding='utf8')
    table = source.split('const editions = [', 1)[1].split('].map(', 1)[0]
    items = json.loads('[' + table.strip().rstrip(',') + ']')
    if len(items) != 16:
        raise ValueError('Expected four series of four wallpapers')
    return [(chrome/'img/vesper'/(v[0]+'.webp'), v[1], v[2], v[6]) for v in items]


def generate(chrome, captures, renders, release, out):
    out.mkdir(exist_ok=True, parents=True)
    info = json.loads((release/'update.json').read_text(encoding='utf8'))
    version = info['version']
    rows = editions(chrome)
    with Image.new('RGB', (2000, 820), BG) as hero:
        with Image.open(chrome/'img/vesper/seraph-art.webp') as src:
            with src.resize((955, 820), Image.Resampling.LANCZOS) as art, Image.new('L', art.size) as mask:
                draw = ImageDraw.Draw(mask)
                for x in range(955):
                    draw.line((x, 0, x, 820), fill=min(255, x))
                hero.paste(art, (1045, 0), mask)
        text(hero, 86, 102, f'WINDOWS x64    /    GECKO {info["gecko"]}    /    v{version}', 24, LILAC, 'consolab')
        text(hero, 80, 176, 'BLADE STORM', 154, INK, 'impact')
        text(hero, 86, 373, 'Storm Updater 2.0', 52, MINT)
        text(hero, 86, 458, 'Обновления в меню B  ·  20 анимаций открытия вкладок', 32, SUB, 'segoeui')
        for i, idx in enumerate((0, 5, 8, 12)):
            path, name, family, color = rows[idx]
            x = 86 + i * 246
            place(hero, path, (x, 564, 224, 126), 10)
            text(hero, x, 710, family.upper(), 19, color, 'consolab')
        hero.save(out/'blade-storm.jpg', quality=94, subsampling=0)
    with Image.new('RGBA', (900, 160)) as button:
        draw = ImageDraw.Draw(button)
        draw.rounded_rectangle((7, 7, 892, 152), 24, fill='#1d182c', outline=LILAC, width=3)
        draw.rounded_rectangle((40, 42, 51, 118), 5, fill=MINT)
        text(button, 83, 39, 'Скачать Blade Storm '+version, 44)
        size = round(info['installer']['size']/1048576)
        text(button, 85, 102, f'Windows 10 / 11 x64   ·   Установка и обновление   ·   {size} МиБ', 23, SUB, 'segoeui')
        button.save(out/'download.png')
    with Image.new('RGB', (1920, 1320), BG) as grid:
        text(grid, 40, 34, 'Blade Studio   /   16 обоев и тем', 40)
        text(grid, 1880, 49, 'STORM   '+version, 23, LILAC, 'consolab', 'rt')
        for i, (path, name, family, color) in enumerate(rows):
            x, y = 40 + 464*(i%4), 110 + 300*(i//4)
            place(grid, path, (x, y, 448, 252), 8)
            text(grid, x, y+264, name, 21)
            text(grid, x+448, y+267, family.upper(), 18, color, 'consolab', 'rt')
        grid.save(out/'editions.jpg', quality=93, subsampling=0)
    with Image.new('RGB', (1880, 1010), BG) as panel:
        text(panel, 54, 48, 'Обновления в меню B', 54)
        text(panel, 1826, 69, 'STORM UPDATER   /   2.0', 24, MINT, 'consolab', 'rt')
        for x, title, shot in [(54, '01    Что нового в выпуске', 'available'), (964, '02    Загрузка и отмена', 'download')]:
            text(panel, x, 148, title, 26, LILAC if x==54 else MINT)
            place(panel, captures/f'fx-update-{shot}.png', (x, 202, 862, 740), 17)
        text(panel, 54, 964, 'Пример следующего обновления. Версия и ход загрузки показаны на тестовых данных.', 21, SUB, 'segoeui')
        panel.save(out/'fx-and-updates.jpg', quality=96, subsampling=0)
    shutil.copyfile(renders/'Setup.png', out.parent/'setup.png')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ('storm_next', 'captures', 'renders', 'release'):
        parser.add_argument(key, type=Path)
    args = parser.parse_args()
    generate(args.storm_next/'seed/chrome', args.captures, args.renders, args.release,
             Path(__file__).resolve().parents[1]/'assets/storm/showcase')
