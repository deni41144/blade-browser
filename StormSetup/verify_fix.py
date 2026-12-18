from pathlib import Path
import os,subprocess,sys
here=Path(__file__).resolve().parent
work=Path(sys.argv[1]).resolve()
fix=Path(sys.argv[2]).resolve()
csc=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
probe=work/'VerifyFix.exe'
subprocess.run([str(csc),'/nologo','/platform:x64','/codepage:65001','/out:'+str(probe),str(here/'VerifyFix.cs')],check=True)
subprocess.run([str(probe),str(fix),str(work/'S')],env=dict(os.environ,TEMP=str(work),TMP=str(work)),check=True,timeout=30)
