from pathlib import Path
import subprocess,sys,os
here=Path(__file__).resolve().parent;tmp=Path(sys.argv[1]).resolve();out=Path(sys.argv[2]).resolve();out.mkdir(parents=True,exist_ok=True)
fx=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319'; csc=fx/'csc.exe'
refs=['System','System.Core','System.Xaml','System.Windows.Forms','System.IO.Compression','System.Drawing','Microsoft.CSharp','WPF/PresentationFramework','WPF/PresentationCore','WPF/WindowsBase']
base=[str(csc),'/nologo','/target:winexe','/optimize+','/platform:x64','/codepage:65001','/win32icon:'+str(tmp/'Blade.ico'),'/win32manifest:'+str(here/'app.manifest')]
base+=['/r:'+str(fx/(n+'.dll')) for n in refs]
sources=[str(here/'Package.cs'),str(here/'Wizard.cs'),str(tmp/'Identity.cs')]
base+=['/res:'+str(here/'Storm.xaml')+',view','/res:'+str(tmp/'mark.png')+',mark']
base+=['/res:'+str(tmp/(n+str(i)+'.jpg'))+','+n+str(i) for n in ('hero','thumb') for i in range(6)]
remove=tmp/'Remove Storm.exe';setup=out/'Blade-Storm-Setup-x64.exe'
subprocess.run(base+['/define:UNINSTALL','/out:'+str(remove)]+sources,check=True)
print('20% uninstaller',remove.stat().st_size,flush=True)
subprocess.run(base+['/out:'+str(setup),'/res:'+str(tmp/'browser.zip')+',payload','/res:'+str(remove)+',remove']+sources,check=True)
print('100% installer',setup.stat().st_size,flush=True)
