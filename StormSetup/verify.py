"""Check the Storm release, then run offline renders or isolated installation tests."""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import shutil

sys.dont_write_bytecode = True
from pack import check_parents, check_path
from storm_release import SETUP, verify_assets


HERE = Path(__file__).resolve().parent
FX = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319'


def verify(work, setup, mode, unpacked):
    refs = ['System', 'System.IO.Compression', 'System.Xaml', 'WPF/PresentationCore',
            'WPF/PresentationFramework', 'WPF/WindowsBase']
    exe = work / 'Verify.exe'
    if exe.exists() or exe.is_symlink():
        check_path(exe)
    args = [str(FX / 'csc.exe'), '/nologo', '/platform:x64', '/codepage:65001',
            '/out:' + str(exe)]
    args.extend('/r:' + str(FX / (ref + '.dll')) for ref in refs)
    env = dict(os.environ, TEMP=str(work), TMP=str(work), STORM_VERIFY_UNPACKED=str(unpacked))
    subprocess.run([*args, str(HERE / 'Verify.cs')], check=True, cwd=work, env=env)
    subprocess.run([str(exe), str(setup), str(work), *mode], check=True, cwd=work, env=env)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('work', type=Path, help='Working directory; test requires a path under TEMP')
    parser.add_argument('out', type=Path, help='Release directory created by compile.py')
    parser.add_argument('mode', choices=['test'], nargs='?')
    parser.add_argument('--build', type=Path, help='Also compare with browser.zip and Identity.cs from pack.py')
    args = parser.parse_args()
    work, out = args.work.absolute(), args.out.absolute()
    check_parents(work)
    check_path(work)
    work = work.resolve(strict=True)
    build = args.build or (work if (work/'browser.zip').exists() else None)
    setup = out/SETUP
    unpacked = verify_assets(out, build)
    print('Verified Storm manifest, SHA-256 sidecars and asset metadata', flush=True)
    if args.mode:
        temp = Path(os.environ['TEMP']).resolve(strict=True)
        if work != temp and temp not in work.parents:
            raise SystemExit('test requires a working directory under TEMP')
        # The longest payload path is 150 characters; leave room for staging on Windows.
        sandbox = work / ('q' + os.urandom(2).hex()[:3])
        sandbox.mkdir()  # exclusive: never reuse or clean an existing directory
        try:
            verify(sandbox, setup, ['test'], unpacked)
        finally:
            shutil.rmtree(sandbox)
    else:
        verify(work, setup, [], unpacked)


if __name__ == '__main__':
    main()
