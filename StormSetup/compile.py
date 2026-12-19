"""Compile a single offline x64 Storm Setup. No repair/patch executable."""
import argparse
import os
from pathlib import Path
import subprocess
import sys

sys.dont_write_bytecode = True
from pack import VERSION, digest

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('build', type=Path, help='Output directory of pack.py')
parser.add_argument('output', type=Path, help='Destination for the one setup EXE')
args = parser.parse_args()
here = Path(__file__).resolve().parent
tmp = args.build.resolve(strict=True)
out = args.output.resolve()
setup = out/'Blade-Storm-Setup-x64.exe'
if setup.exists() or setup.is_symlink():
    raise FileExistsError(setup)
archive = tmp/'browser.zip'
identity = (tmp/'Identity.cs').read_text(encoding='utf8')
if f'Version="{VERSION}";' not in identity or f'Hash="{digest(archive).hex()}";' not in identity:
    raise ValueError('Stale or corrupted payload. Run pack.py in a new build directory.')

fx = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319'
refs = ['System', 'System.Core', 'System.Xaml', 'System.Windows.Forms', 'System.IO.Compression',
        'System.Drawing', 'Microsoft.CSharp', 'WPF/PresentationFramework', 'WPF/PresentationCore', 'WPF/WindowsBase']
base = [str(fx/'csc.exe'), '/nologo', '/target:winexe', '/optimize+', '/platform:x64', '/codepage:65001',
        '/win32icon:' + str(tmp/'Blade.ico'), '/win32manifest:' + str(here/'app.manifest')]
base += ['/r:' + str(fx/(name+'.dll')) for name in refs]
link = tmp/'StormLink.exe'
subprocess.run(base + ['/out:' + str(link), str(here/'StormLink.cs')], check=True)
sources = [str(here/n) for n in ('Package.cs', 'Wizard.cs', 'BrowserRegistration.cs')] + [str(tmp/'Identity.cs')]
base += [f'/res:{link},link', f'/res:{here}/Storm.xaml,view', f'/res:{tmp}/mark.png,mark']
base += [f'/res:{tmp}/{n}{i}.jpg,{n}{i}' for n in ('hero', 'thumb') for i in range(6)]
remove = tmp/'Remove Storm.exe'
subprocess.run(base + ['/define:UNINSTALL', '/out:' + str(remove)] + sources, check=True)
print('20% uninstaller', remove.stat().st_size, flush=True)
out.mkdir(parents=True, exist_ok=True)
subprocess.run(base + [f'/out:{setup}', f'/res:{archive},payload', f'/res:{remove},remove'] + sources, check=True)
print(f'100% Storm {VERSION} installer {setup.stat().st_size} bytes SHA256 {digest(setup).hex()}', flush=True)
