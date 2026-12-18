from pathlib import Path
from PIL import Image,ImageDraw,ImageOps
import hashlib,sys,os,zipfile
app,profile,tmp=map(lambda p:Path(p).resolve(),sys.argv[1:]);tmp.mkdir(parents=True,exist_ok=True)
img=profile/'chrome/img'; names=['ink-rail','ink-tokyo','air-swifts','ink-umbra','ink-soul','air-winter']
for i,(name,cx) in enumerate(zip(names,[.75,.9,.55,.38,.12,.59])):
 im=Image.open(img/('bg_'+name+'.webp')).convert('RGB');tile=ImageOps.fit(im,(900,1280),Image.Resampling.LANCZOS,centering=(cx,.4));mask=Image.new('L',tile.size);d=ImageDraw.Draw(mask)
 for y in range(1280):d.line((0,y,900,y),fill=round(156*max(0,1-y/360)**1.45+243*max(0,(y-685)/595)**1.21))
 tile.paste((8,10,24),(0,0,900,1280),mask);tile.save(tmp/('hero'+str(i)+'.jpg'),quality=95,subsampling=0)
 ImageOps.fit(im,(210,138),Image.Resampling.LANCZOS).save(tmp/('thumb'+str(i)+'.jpg'),quality=92)
ico=img/'ico/blade-app.ico';(tmp/'Blade.ico').write_bytes(ico.read_bytes());im=Image.open(ico).convert('RGBA');im.thumbnail((120,120));im.save(tmp/'mark.png');print('icon',im.size)
files=[(p,prefix+'/'+p.relative_to(base).as_posix()) for prefix,base in [('app',app),('profile',profile)] for p in sorted(base.rglob('*')) if p.is_file()];size=sum(p.stat().st_size for p,_ in files);longest=max(len(n) for _,n in files);print('files,bytes,longest',len(files),size,longest,flush=True)
if len(files)!=9064 or any(p.is_symlink() or p.name.lower() in {'cookies.sqlite','parent.lock','key4.db','logins.json','places.sqlite','sessionstore.jsonlz4','marionetteactiveport'} for p,_ in files):raise SystemExit('Supply the clean Storm 158.0 distribution, not a used profile.')
if hashlib.sha256((app/'blade.exe').read_bytes()).hexdigest()!='32576a09128c322526669e1dc5f14cece5bec4fe9c96c5db487e964c95b9d017':raise SystemExit('Unexpected browser build')
from storm_ui import make, ORIGINAL
make(profile/'chrome/JS',tmp/'ui')
updates={'profile/chrome/JS/'+name+'.uc.js':tmp/'ui'/(name+'.uc.js') for name in ORIGINAL}
files=[(updates.get(n,p),n) for p,n in files]
size=sum(p.stat().st_size for p,_ in files)
with zipfile.ZipFile(tmp/'browser.zip','w',zipfile.ZIP_DEFLATED,compresslevel=2) as z:
 for i,(p,n) in enumerate(files):
  z.write(p,n,compress_type=zipfile.ZIP_STORED if p.suffix.lower() in ('.jpg','.png','.zip','.xpi','.webp','.mp4','.woff2') else zipfile.ZIP_DEFLATED)
  if i%1800==0:print(str(i*100//len(files))+'%',flush=True)
h=hashlib.sha256()
with (tmp/'browser.zip').open('rb') as stream:
 for data in iter(lambda:stream.read(1024*1024),b''):h.update(data)
(tmp/'Identity.cs').write_text('internal static class Identity { public const string Hash="'+h.hexdigest()+'";public const long Size='+str(size)+'L;public const int Longest='+str(longest)+';}',encoding='utf8')
print('100% payload', (tmp/'browser.zip').stat().st_size,flush=True)
