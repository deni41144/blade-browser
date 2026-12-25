"""Compile x64 Storm Setup and publish its verified update feed in a new directory."""
import argparse
import os
from pathlib import Path
import subprocess
import sys

sys.dont_write_bytecode = True
from pack import VERSION, check_path
from storm_release import SETUP, make_chrome, publish

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('build', type=Path, help='Output directory of pack.py')
parser.add_argument('output', type=Path, help='New release directory for the installer and updater assets')
args = parser.parse_args()
here = Path(__file__).resolve().parent
tmp = args.build.absolute()
out = args.output.absolute()
setup = out/SETUP
archive = tmp/'browser.zip'
# All shipped entry points must identify the same release before any output is created.
for source, marker in (('StormLink.cs', f'AssemblyFileVersion("{VERSION}.0")'),
                       ('Wizard.cs', f'AssemblyVersion("{VERSION}.0")'),
                       ('app.manifest', f'<assemblyIdentity version="{VERSION}.0"'),
                       ('Storm.xaml', f'Версия {VERSION}"')):
    check_path(here/source)
    if marker not in (here/source).read_text(encoding='utf8'):
        raise ValueError(f'Stale Storm version in {source}: expected {VERSION}')
print('1% Checking payload and packing chrome', flush=True)
total, unpacked = make_chrome(tmp, out)
for name in ('Blade.ico', 'mark.png', *(f'{n}{i}.jpg' for n in ('hero', 'thumb') for i in range(6))):
    check_path(tmp/name)
for name in ('StormLink.exe', 'Remove Storm.exe'):
    if (tmp/name).exists() or (tmp/name).is_symlink():
        check_path(tmp/name)

fx = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319'
refs = ['System', 'System.Core', 'System.Xaml', 'System.Windows.Forms', 'System.IO.Compression',
        'System.Drawing', 'Microsoft.CSharp', 'WPF/PresentationFramework', 'WPF/PresentationCore', 'WPF/WindowsBase']
base = [str(fx/'csc.exe'), '/nologo', '/target:winexe', '/optimize+', '/platform:x64', '/codepage:65001',
        '/win32icon:' + str(tmp/'Blade.ico'), '/win32manifest:' + str(here/'app.manifest')]
base += ['/r:' + str(fx/(name+'.dll')) for name in refs]
link = tmp/'StormLink.exe'
subprocess.run(base + ['/out:' + str(link), str(here/'StormLink.cs')], check=True)
sources = [str(here/n) for n in ('Package.cs', 'Wizard.cs', 'BrowserRegistration.cs')] + [str(tmp/'Identity.cs')]
if (here/'Update.cs').exists():
    check_path(here/'Update.cs')
    sources.append(str(here/'Update.cs'))
base += [f'/res:{link},link', f'/res:{here}/Storm.xaml,view', f'/res:{tmp}/mark.png,mark']
base += [f'/res:{tmp}/{n}{i}.jpg,{n}{i}' for n in ('hero', 'thumb') for i in range(6)]
remove = tmp/'Remove Storm.exe'
subprocess.run(base + ['/define:UNINSTALL', '/out:' + str(remove)] + sources, check=True)
print('20% uninstaller', remove.stat().st_size, flush=True)
subprocess.run(base + [f'/out:{setup}', f'/res:{archive},payload', f'/res:{remove},remove'] + sources, check=True)
print('90% Hashing release assets', flush=True)
installer = publish(out, total, unpacked)
print(f"100% Storm {VERSION} installer {installer['size']} bytes SHA256 {installer['sha256']}", flush=True)
