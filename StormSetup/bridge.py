from pathlib import Path
import hashlib,zipfile,collections,re,sys,shutil,difflib,os
t=Path(sys.argv[1]).resolve();o=Path(sys.argv[2]).resolve();o.mkdir(parents=True,exist_ok=True);x=t/'classic-baseline/Blade-Patch-v2.3.27.zip';ver='2.3.28'
assert hashlib.sha256(x.read_bytes()).hexdigest()=='20ccf3aedb1648d3e6746ee9ab45c00f59f1a7191ba935498a7f50ff2a556285'
with zipfile.ZipFile(x) as z:
 names={i.replace(chr(92),'/').split('/',1)[-1]:i for i in z.namelist()};key='files/chrome/JS/BladeMenuPopup.uc.js';md=z.read(names[key]).decode('utf8');up=z.read(names['files/chrome/JS/BladeUpdater.uc.js']).decode('utf-8-sig');ap=z.read(names['files/chrome/resources/blade-apply-update.ps1']).decode('utf-8-sig');new='Blade-Patch-v'+ver
 menuA="row('Проверить сейчас', { bladeUpdate: 'check' }, { noDot: true });"; menuB="else if (ds.bladeUpdate === 'check')"; page='https://github.com/deni41144/blade-browser/releases/tag/v2.3.28'
 def revised(text):
  n='\r\n' if '\r\n' in text else '\n'
  assert text.count(menuA)==text.count(menuB)==1
  return text.replace(menuA,menuA+n+"        row('Blade Storm · отдельная установка ↗', { bladeUpdate: 'storm' }, { noDot: true });").replace(menuB,"else if (ds.bladeUpdate === 'storm') { close = true; window.openTrustedLinkIn('"+page+"', 'tab'); }"+n+'          '+menuB)
 if len(sys.argv)==3:
  fresh=revised(md).encode('utf8');assert fresh!=z.read(names[key])
  notes=('Blade '+ver+' · Storm'+chr(10)+'В меню B → Обновления добавлена ссылка на отдельную сборку Blade Storm. Этот патч обновляет только классическую ветку. Профиль Storm создаётся отдельно. Перед обновлением сохраните резервную копию.'+chr(10)).encode('utf8')
  fixedUpdate=Path(__file__).with_name('classic-blade-apply-update.ps1').read_bytes()
  assert hashlib.sha256(z.read(names['files/chrome/resources/blade-apply-update.ps1'])).hexdigest()=='beb5a8bc10a910f846839c0e2136e159c2f58b0868abf5db31aa73a8db38a32e'
  assert b'$unpackedEngine' in fixedUpdate and b'browser.newtabpage.blade.pinnedOnly' in fixedUpdate
  changes={key:fresh,'files/chrome/VERSION':ver.encode('ascii'),'files/chrome/CODENAME':b'Storm Bridge','CHANGES.txt':notes,'files/chrome/resources/blade-apply-update.ps1':fixedUpdate}
  assert set(changes)<=set(names)
  out=o/(new+'.zip');assert not out.exists();pfx=new+'/'
  with zipfile.ZipFile(out,'x',zipfile.ZIP_DEFLATED,compresslevel=6) as dst:
   for n,orig in names.items():
    assert not n.startswith('/') and '..' not in n.split('/') and ':' not in n
    dst.writestr(pfx+n,changes[n] if n in changes else z.read(orig))
  with zipfile.ZipFile(out) as q:
   assert q.testzip()==None and {i.split('/',1)[1] for i in q.namelist()}==set(names)
   delta=[n for n,original in names.items() if q.read(pfx+n)!=z.read(original)];assert set(delta)==set(changes)
   print('delta',delta)
  for path in [out,o/'Blade-Storm-Setup-x64.exe']:
   h=hashlib.sha256()
   with path.open('rb') as f:
    for buf in iter(lambda:f.read(1048576),b''):h.update(buf)
   Path(str(path)+'.sha256').write_text(h.hexdigest()+'  '+path.name+'\n',encoding='ascii');print(path.name,path.stat().st_size,h.hexdigest())
