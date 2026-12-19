"""Run: python verify.py <TEMP> <setup-output> test. No mode: legacy offline renders."""
import os
from pathlib import Path
import subprocess
import sys
import shutil


HERE = Path(__file__).resolve().parent
FX = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319'


def verify(work, setup, mode):
    refs = ['System', 'System.IO.Compression', 'System.Xaml', 'WPF/PresentationCore',
            'WPF/PresentationFramework', 'WPF/WindowsBase']
    exe = work / 'Verify.exe'
    args = [str(FX / 'csc.exe'), '/nologo', '/platform:x64', '/codepage:65001',
            '/out:' + str(exe)]
    args.extend('/r:' + str(FX / (ref + '.dll')) for ref in refs)
    env = dict(os.environ, TEMP=str(work), TMP=str(work))
    subprocess.run([*args, str(HERE / 'Verify.cs')], check=True, cwd=work, env=env)
    subprocess.run([str(exe), str(setup), str(work), *mode], check=True, cwd=work, env=env)


def main():
    if len(sys.argv) not in (3, 4) or sys.argv[3:] not in ([], ['test']):
        raise SystemExit('usage: python verify.py <TEMP> <setup-output> [test]')
    work = Path(sys.argv[1]).resolve()
    setup = Path(sys.argv[2]).resolve() / 'Blade-Storm-Setup-x64.exe'
    if not setup.is_file():
        raise SystemExit(f'Missing Setup: {setup}')
    if sys.argv[3:]:
        temp = Path(os.environ['TEMP']).resolve(strict=True)
        if work != temp and temp not in work.parents:
            raise SystemExit('test requires a working directory under TEMP')
        # The longest payload path is 150 characters; leave room for staging on Windows.
        sandbox = work / ('q' + os.urandom(2).hex()[:3])
        sandbox.mkdir()  # exclusive: never reuse or clean an existing directory
        try:
            verify(sandbox, setup, ['test'])
        finally:
            shutil.rmtree(sandbox)
    else:
        verify(work, setup, [])


if __name__ == '__main__':
    main()
