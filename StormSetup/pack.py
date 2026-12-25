"""Build Storm from a trusted storm-next source checkout, never a live profile."""
import argparse
import hashlib
from pathlib import Path
import re
import stat
import sys
import tempfile
import zipfile

VERSION = '158.0.7'
BUILD = 7
BUILD_FILE = 'chrome/JS/BladeUpdateBuild.sys.mjs'
# Extracted by storm-next/prepare.py from the SHA-pinned 158.0.2 installer.
# Hash the complete tree, including prefs and extension defaults, not just blade.exe.
REFERENCE = 'e59339a18c261d5eed2c2b022fe9bf9756714219ccfebfb25d50b81b799caacc'
STORED = {'.jpg', '.png', '.zip', '.xpi', '.webp', '.mp4', '.woff2'}
PRIVATE = {'cookies.sqlite', 'parent.lock', 'key4.db', 'logins.json', 'places.sqlite',
           'sessionstore.jsonlz4', 'marionetteactiveport', 'sessionstore-backups',
           'cert9.db', 'formhistory.sqlite', 'favicons.sqlite', 'signedinuser.json'}


def check_path(path):
    info = path.lstat()
    if (stat.S_ISLNK(info.st_mode) or getattr(info, 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
            or path.name.casefold() in PRIVATE):
        raise ValueError('Link or private data in source tree')
    if stat.S_ISDIR(info.st_mode):
        return True
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
        raise ValueError('Not an independent regular file')
    return False


def check_parents(path):
    # Don't resolve a junction/symlink away before inspecting the build paths.
    for parent in reversed(path.absolute().parents):
        if parent.exists() or parent.is_symlink():
            check_path(parent)


def inventory(root):
    # Check each directory *before* descending, including Windows junctions.
    check_path(root)
    pending = [root]
    files = {}
    while pending:
        siblings = set()
        for p in pending.pop().iterdir():
            key = p.name.casefold()
            if key in siblings:
                raise ValueError('Ambiguous Windows path: ' + str(p))
            siblings.add(key)
            if check_path(p):
                pending.append(p)
            else:
                files[p.relative_to(root).as_posix()] = p
    return files


def stream_digest(stream):
    h = hashlib.sha256()
    for data in iter(lambda: stream.read(1024 * 1024), b''):
        h.update(data)
    return h.digest()


def digest(path):
    with path.open('rb') as stream:
        return stream_digest(stream)


def clean_reference(root):
    files = inventory(root)
    if len(files) != 9064:
        raise ValueError('Expected pristine Storm 158.0.2 reference')
    h = hashlib.sha256()
    for name, path in sorted(files.items()):
        h.update(name.encode('utf8') + b'\0' + digest(path))
    if h.hexdigest() != REFERENCE:
        raise ValueError('Modified reference: regenerate using storm-next/prepare.py')
    return files


def check_markers(version, build):
    if version.rstrip(b'\r\n') != VERSION.encode():
        raise ValueError('Expected chrome/VERSION ' + VERSION)
    if build.rstrip(b'\r\n') != f'export const STORM_BUILD = {BUILD};'.encode():
        raise ValueError(f'Expected STORM_BUILD = {BUILD} in {BUILD_FILE}')


def check_seed(seed):
    files = inventory(seed)
    required = {'chrome/VERSION', BUILD_FILE, 'chrome/JS/BladeAppearance.uc.js', 'chrome/CSS/BladeFolders.css',
                'chrome/userChrome.css', 'chrome/userContent.css'}
    if not required.issubset(files):
        raise ValueError('Incomplete overlay: ' + ', '.join(sorted(required - files.keys())))
    check_markers(files['chrome/VERSION'].read_bytes(), files[BUILD_FILE].read_bytes())
    for name, path in files.items():
        if not re.fullmatch(r'chrome/(VERSION|user(Chrome|Content)\.css|CSS/[\w.-]+\.css|'
                            r'JS/(Blade[\w-]+/)?(Blade|Bobliks)[\w.-]+\.m?js|'
                            r'utils/([\w.-]+\.mjs|chrome\.manifest)|'
                            r'fonts/PressStart2P-(Regular\.ttf|OFL\.txt)|'
                            r'img/(vesper|blade-previews|dial-prints)/[\w-]+\.webp)', name):
            raise ValueError('Unexpected overlay path: ' + name)
        if path.suffix not in {'.webp', '.ttf'}:
            text = path.read_text(encoding='utf8')
            if re.search(r'(?i)[a-z]:[\\/]+Users[\\/]|-----BEGIN (?:\w+ )?PRIVATE KEY-----|\buser_pref\s*\(', text):
                raise ValueError('Possible private data in overlay: ' + name)
    return files


def artwork(img, tmp):
    from PIL import Image, ImageDraw, ImageOps

    names = ['ink-rail', 'ink-tokyo', 'air-swifts', 'ink-umbra', 'ink-soul', 'air-winter']
    with Image.new('L', (900, 1280)) as mask:
        draw = ImageDraw.Draw(mask)
        for y in range(1280):
            shade = 156 * max(0, 1-y/360)**1.45 + 243 * max(0, (y-685)/595)**1.21
            draw.line((0, y, 900, y), fill=round(shade))
        for i, (name, cx) in enumerate(zip(names, [.75, .9, .55, .38, .12, .59])):
            with Image.open(img/f'bg_{name}.webp') as source, source.convert('RGB') as im:
                with ImageOps.fit(im, mask.size, Image.Resampling.LANCZOS, centering=(cx, .4)) as tile:
                    tile.paste((8, 10, 24), (0, 0, 900, 1280), mask)
                    tile.save(tmp/f'hero{i}.jpg', quality=95, subsampling=0)
                with ImageOps.fit(im, (210, 138), Image.Resampling.LANCZOS) as thumb:
                    thumb.save(tmp/f'thumb{i}.jpg', quality=92)
    ico = img/'ico/blade-app.ico'
    (tmp/'Blade.ico').write_bytes(ico.read_bytes())
    with Image.open(ico) as source, source.convert('RGBA') as im:
        im.thumbnail((120, 120))
        im.save(tmp/'mark.png')


def identity(sha, size, longest):
    return (
        'internal static class Identity {\n'
        f'    public const string Version="{VERSION}";\n'
        f'    public const int Build={BUILD};\n'
        f'    public const string Engine="{REFERENCE}";\n'
        f'    public const string Hash="{sha}";\n'
        f'    public const long Size={size}L;\n'
        f'    public const int Longest={longest};\n'
        '}\n')


def pack(root, tmp):
    check_parents(root)
    check_parents(tmp)
    check_path(root)
    check_path(root/'build.py')
    check_path(root/'prepare.py')
    seed = check_seed(root/'seed')
    print('1% Checking clean reference', flush=True)
    files = clean_reference(root/'reference')
    # Import only the reviewed source tree's overlay; never call build() or prepare().
    sys.path.insert(0, str(root))
    try:
        from build import overlay, ROOT
    finally:
        sys.path.pop(0)
    if ROOT != root.resolve():
        raise ValueError('Wrong overlay module')
    tmp.mkdir(parents=True, exist_ok=False)
    with tempfile.TemporaryDirectory(dir=tmp) as stage:
        profile = Path(stage)/'profile'
        overlay(profile)
        changes = check_seed(profile)
        if changes.keys() != seed.keys() or any(digest(p) != digest(seed[n]) for n, p in changes.items()):
            raise ValueError('Seed changed during overlay')
        files.update(('profile/' + n, p) for n, p in changes.items())
        if len({n.casefold() for n in files}) != len(files):
            raise ValueError('Ambiguous Windows path in package')
        print('10% Rendering setup resources', flush=True)
        artwork(root/'reference/profile/chrome/img', tmp)
        archive = tmp/'browser.zip'
        with zipfile.ZipFile(archive, 'x', zipfile.ZIP_DEFLATED, compresslevel=2) as z:
            for i, (name, path) in enumerate(sorted(files.items())):
                z.write(path, name, compress_type=zipfile.ZIP_STORED if path.suffix.lower() in STORED else zipfile.ZIP_DEFLATED)
                if i % 1200 == 0:
                    print(f'{15 + i*80//len(files)}% Packing', flush=True)
            size = sum(info.file_size for info in z.infolist())
        if seed != inventory(root/'seed') or any(digest(p) != digest(seed[n]) for n, p in changes.items()):
            raise ValueError('Seed changed during packaging; rebuild in a new directory')
    longest = max(map(len, files))
    sha = digest(archive).hex()
    (tmp/'Identity.cs').write_text(identity(sha, size, longest), encoding='utf8')
    print(f'100% Storm {VERSION}: {len(files)} files, {size} bytes, longest {longest}, payload SHA256 {sha}', flush=True)


if __name__ == '__main__':
    sys.dont_write_bytecode = True
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('storm_next', type=Path, help='Trusted storm-next checkout with reference and seed')
    parser.add_argument('tmp', type=Path, help='New temporary build directory')
    args = parser.parse_args()
    pack(args.storm_next.absolute(), args.tmp.absolute())
