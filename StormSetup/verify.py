from pathlib import Path
import subprocess,os,sys
here=Path(__file__).parent;tmp=Path(sys.argv[1]).resolve();out=Path(sys.argv[2]).resolve();fx=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319'
args=[str(fx/'csc.exe'),'/nologo','/platform:x64','/codepage:65001','/out:'+str(tmp/'Verify.exe')]+['/r:'+str(fx/(n+'.dll')) for n in ['System','System.Xaml','WPF/PresentationCore','WPF/PresentationFramework','WPF/WindowsBase']]+[str(here/'Verify.cs')]
subprocess.run(args,check=True)
subprocess.run([str(tmp/'Verify.exe'),str(out/'Blade-Storm-Setup-x64.exe'),str(tmp)]+sys.argv[3:],check=True)
