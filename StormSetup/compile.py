from pathlib import Path
import subprocess,sys,os
here=Path(__file__).resolve().parent;tmp=Path(sys.argv[1]).resolve();out=Path(sys.argv[2]).resolve();out.mkdir(parents=True,exist_ok=True)
fx=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319'; csc=fx/'csc.exe'
refs=['System','System.Core','System.Xaml','System.Windows.Forms','System.IO.Compression','System.Drawing','Microsoft.CSharp','WPF/PresentationFramework','WPF/PresentationCore','WPF/WindowsBase']
base=[str(csc),'/nologo','/target:winexe','/optimize+','/platform:x64','/codepage:65001','/win32icon:'+str(tmp/'Blade.ico'),'/win32manifest:'+str(here/'app.manifest')]
base+=['/r:'+str(fx/(n+'.dll')) for n in refs]
link=tmp/'StormLink.exe'
subprocess.run(base+['/out:'+str(link),str(here/'StormLink.cs')],check=True)
sources=[str(here/n) for n in ('Package.cs','Wizard.cs','BrowserRegistration.cs')]+[str(tmp/'Identity.cs')]
base+=['/res:'+str(link)+',link']
base+=['/res:'+str(here/'Storm.xaml')+',view','/res:'+str(tmp/'mark.png')+',mark']
base+=['/res:'+str(tmp/(n+str(i)+'.jpg'))+','+n+str(i) for n in ('hero','thumb') for i in range(6)]
remove=tmp/'Remove Storm.exe';setup=out/'Blade-Storm-Setup-x64.exe'
subprocess.run(base+['/define:UNINSTALL','/out:'+str(remove)]+sources,check=True)
print('20% uninstaller',remove.stat().st_size,flush=True)
from storm_ui import ORIGINAL
repair=out/'Blade-Storm-Fix-158.0.2.exe'
res=['/res:'+str(tmp/'ui'/(s+'.uc.js'))+','+s+'.uc.js' for s in ORIGINAL]
subprocess.run(base+['/define:REPAIR','/out:'+str(repair),'/res:'+str(remove)+',remove']+res+sources,check=True)
if 'repair-only' in sys.argv[3:]:sys.exit(0)
subprocess.run(base+['/out:'+str(setup),'/res:'+str(tmp/'browser.zip')+',payload','/res:'+str(remove)+',remove']+sources,check=True)
print('100% installer',setup.stat().st_size,flush=True)
