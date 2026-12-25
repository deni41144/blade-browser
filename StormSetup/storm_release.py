"""Publish and verify the Storm installer and the exact stock chrome subset."""
import json
from pathlib import PureWindowsPath
import shutil
import stat
import zipfile

from pack import (VERSION, BUILD, BUILD_FILE, REFERENCE, check_markers, check_path,
                  check_parents, digest, identity, stream_digest)

SETUP = 'Blade-Storm-Setup-x64.exe'
CHROME = 'chrome-update.zip'
MANIFEST = 'update.json'
PREFIX = 'profile/chrome/'
NOTES = [
    'Atelier: обновлены меню B, Studio, Обзор, Палитра и Остров.',
    '12 новых тем и обоев в коллекциях Mythos, Forma и Horizon. Теперь в Studio 28 тем.',
    'Новый редактор плиток, 24 обложки и режим «Вписать целиком».',
    'Ускорено открытие галереи и панели эффектов, улучшена очистка после закрытия меню.',
]


def checked_members(archive, chrome_only=False):
    """Reject aliases, links, non-files and conflicting file/directory names."""
    files = {}
    seen = set()
    dirs = {}
    for info in archive.infolist():
        name = info.filename
        parts = name.split('/')
        key = name.casefold()
        if (name != info.orig_filename or '\\' in name or ':' in name or info.flag_bits & 1
                or info.external_attr & (stat.FILE_ATTRIBUTE_REPARSE_POINT | stat.FILE_ATTRIBUTE_DIRECTORY)
                or stat.S_IFMT(info.external_attr >> 16) not in (0, stat.S_IFREG)
                or any(not p or p.endswith((' ', '.')) or PureWindowsPath(p).is_reserved() for p in parts)
                or ((chrome_only or key.startswith(PREFIX)) and not name.startswith(PREFIX))):
            raise ValueError('Invalid ZIP member: ' + name)
        if key in seen or key in dirs:
            raise ValueError('Duplicate or ambiguous ZIP member: ' + name)
        seen.add(key)
        for i in range(1, len(parts)):
            parent = '/'.join(parts[:i])
            folded = parent.casefold()
            if folded in seen or dirs.setdefault(folded, parent) != parent:
                raise ValueError('Ambiguous ZIP directory: ' + parent)
        files[name] = info
    version, build = PREFIX + 'VERSION', 'profile/' + BUILD_FILE
    if any(n not in files or files[n].file_size > 256 for n in (version, build)):
        raise ValueError('Missing or invalid Storm version/build marker')
    check_markers(archive.read(version), archive.read(build))
    return files


def checked_build(build, archive):
    files = checked_members(archive)
    size = sum(info.file_size for info in files.values())
    expected = identity(digest(build/'browser.zip').hex(), size, max(map(len, files)))
    if (build/'Identity.cs').read_text(encoding='utf8') != expected:
        raise ValueError('Stale or corrupted payload. Run pack.py in a new build directory.')
    return size, {n: info for n, info in files.items() if n.startswith(PREFIX)}


def open_build(build):
    check_parents(build)
    check_path(build)
    for name in ('browser.zip', 'Identity.cs'):
        check_path(build/name)
    return zipfile.ZipFile(build/'browser.zip')


def make_chrome(build, out):
    # Copy only from the final payload, not from the (partial) seed overlay.
    check_parents(out)
    with open_build(build) as source:
        total, stock = checked_build(build, source)
        out.mkdir(parents=True, exist_ok=False)
        with zipfile.ZipFile(out/CHROME, 'x') as target:
            for name, info in stock.items():
                entry = zipfile.ZipInfo(name)
                entry.compress_type = info.compress_type
                with source.open(info) as src, target.open(entry, 'w') as dst:
                    shutil.copyfileobj(src, dst, 1024 * 1024)
    size = sum(info.file_size for info in stock.values())
    print(f'Chrome: {len(stock)} stock files, {size} bytes unpacked', flush=True)
    return total, size


def asset(path, unpacked):
    return {'name': path.name, 'size': path.stat().st_size, 'unpackedSize': unpacked,
            'sha256': digest(path).hex()}


def manifest(installer, chrome):
    data = {'schema': 1, 'version': VERSION, 'build': BUILD, 'gecko': '158.0',
            'released': '2026-12-25', 'minFrom': '158.0.1', 'notes': NOTES,
            'engine': REFERENCE, 'full': False, 'installer': installer, 'chrome': chrome}
    return (json.dumps(data, ensure_ascii=False, indent=2) + '\n').encode('utf8')


def sidecar(name, sha):
    return f'{sha}  {name}\n'.encode('ascii')


def publish(out, total, unpacked):
    installer = asset(out/SETUP, total)
    data = manifest(installer, asset(out/CHROME, unpacked))
    with (out/(SETUP+'.sha256')).open('xb') as f:
        f.write(sidecar(SETUP, installer['sha256']))
    with (out/MANIFEST).open('xb') as f:
        f.write(data)
    with (out/(MANIFEST+'.sha256')).open('xb') as f:
        f.write(sidecar(MANIFEST, digest(out/MANIFEST).hex()))
    return installer


def verify_assets(out, build=None):
    check_parents(out)
    check_path(out)
    for name in (SETUP, CHROME, MANIFEST, SETUP+'.sha256', MANIFEST+'.sha256'):
        check_path(out/name)
    data = (out/MANIFEST).read_bytes()
    total = json.loads(data)['installer']['unpackedSize']
    if type(total) is not int or total <= 0:
        raise ValueError('Invalid installer unpackedSize')
    installer = asset(out/SETUP, total)
    for name, sha in ((MANIFEST, digest(out/MANIFEST).hex()), (SETUP, installer['sha256'])):
        if (out/(name+'.sha256')).read_bytes() != sidecar(name, sha):
            raise ValueError('Invalid SHA-256 sidecar for ' + name)
    with zipfile.ZipFile(out/CHROME) as chrome:
        files = checked_members(chrome, chrome_only=True)
        unpacked = sum(info.file_size for info in files.values())
        if data != manifest(installer, asset(out/CHROME, unpacked)):
            raise ValueError('Incorrect update metadata, asset size or SHA-256')
        if build is not None:
            with open_build(build) as source:
                size, stock = checked_build(build, source)
                if total != size or files.keys() != stock.keys():
                    raise ValueError('Payload size or chrome inventory mismatch')
                for name, info in files.items():
                    with source.open(stock[name]) as src, chrome.open(info) as dst:
                        if info.file_size != stock[name].file_size or stream_digest(src) != stream_digest(dst):
                            raise ValueError('Chrome content mismatch: ' + name)
    # Verify.cs also compares with the actual payload embedded in the Setup EXE.
    return total
