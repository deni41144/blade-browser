"""Apply the Storm UI delta to a *clean seed copy*. Unknown revisions fail closed."""
from pathlib import Path
import hashlib, sys

ORIGINAL = {
 'BladeHeroClock':'f078e3104468e2c9b36ff4960d804b432004eb5eadc20b11358403b40ce1bb79',
 'BladeAppearance':'9932f0ad81481be2f0fbb2e79d8cd9e2f0a40b47a7fc3ab7300cc014a4f28b41',
 'BladeThemeEngine':'b76b4b5ab65faf05d0d2a9346d3de868664afea895281e5b1169d5c7e34d70a7',
 'BladeMenuPopup':'46c676e2f7c24abac274c9d577aad028d602ced0138550db2ce6ace494f6d501'
}

def change(source, old, new):
    if source.count(old)!=1: raise ValueError('Unexpected template: '+old[:60])
    return source.replace(old,new)

def patch(name,s):
    if name=='BladeHeroClock':
        # Only the main reading defines the visual axis. Seconds keep the baseline.
        mark='    #blade-hero[data-hc-frame] .bh-clock {max-width:100%;font-variant-numeric:tabular-nums;}'
        s=change(s,mark,mark+"""
    #blade-hero .bh-clock:not([data-hc-ascii='true']) {
      display:inline-grid; grid-template-columns:1fr max-content 1fr;
      align-items:baseline; justify-items:start; font-variant-numeric:tabular-nums;
    }
    #blade-hero .bh-clock:not([data-hc-ascii='true']) > .bh-hm {grid-area:1/2;}
    #blade-hero .bh-clock:not([data-hc-ascii='true']) > .bh-sec {grid-area:1/3;}
    @media(max-width:490px) {
      #blade-hero .bh-clock:not([data-hc-ascii='true']) > .bh-hm {font-size:min(14vw,1em) !important;}
      #blade-hero .bh-clock:not([data-hc-ascii='true']) > .bh-sec {font-size:min(4vw,1em) !important; margin-left:4px;}
    }""")
    elif name=='BladeAppearance':
        s=change(s,"sky:['Погода на панели'","sky:['Погода на панели и обоях'")
        s=change(s,"  function choose(key,id){if(valid(key,id)&&!prefs.prefIsLocked('blade.ui.'+key))prefs.setStringPref('blade.ui.'+key,id);}","""  function choose(key,id){
    if(!valid(key,id)||prefs.prefIsLocked('blade.ui.'+key))return;
    prefs.setStringPref('blade.ui.'+key,id);
    if(key==='sky'&&!prefs.prefIsLocked('blade.wallpaper.raster.effect'))
      prefs.setStringPref('blade.wallpaper.raster.effect','sky');
  }""")
        # BladeEffects.canAnimate already accounts for reduced motion and the user's opt-in.
        s=change(s,'    @media (prefers-reduced-motion:reduce){#blade-sky{display:none!important;}}','    /* The effects owner removes this layer on reduced motion, inactivity, battery or Eco. */')
        s=change(s,'  function weather(){',"""  let lastSky='';
  function weather(){""")
        s=change(s,"    if(!window.BladeEffects?.canAnimate()||contrast.matches)kind='off';", """    // Do not rebuild the wallpaper sheet on focus changes or each weather reading.
    const linked=auto&&!prefs.prefHasUserValue('blade.ui.sky')?'theme':kind;
    if(linked!==lastSky){
      lastSky=linked;
      const mode=prefs.getStringPref('blade.wallpaper.raster.effect','sky');
      if(mode==='sky')window.BladeEngine?.refreshWallpaper?.();
    }
    if(!window.BladeEffects?.canAnimate()||contrast.matches)kind='off';""")
        s=change(s,'window.BladeAppearance={groups,mode,value,choose,fonts,inks};',"window.BladeAppearance={groups,mode,value,choose,fonts,inks,wallpaperSky:()=>lastSky||'theme'};")
    elif name=='BladeThemeEngine':
        s=change(s,"const mode = Services.prefs.getStringPref('blade.wallpaper.raster.effect','theme');", """const selected = Services.prefs.getStringPref('blade.wallpaper.raster.effect','sky');
        const sky = selected === 'sky' ? window.BladeAppearance?.wallpaperSky?.() || 'theme' : selected;
        const mode = sky === 'stars' ? 'fireflies' : sky;""")
        s=change(s,'raster = {effect,accent:colors?.look.accent || accent,pair:colors?.pair || accent};',"""raster = {effect:mode==='off'?'off':effect,accent:colors?.look.accent || accent,pair:colors?.pair || accent};
        if (mode==='rain'||mode==='snow') { raster.accent='#d5eaff'; raster.pair='#ffffff'; }""")
        s=change(s,"stamp += ':' + effect + ':' + raster.accent", "stamp += ':' + raster.effect + ':' + raster.accent")
        s=change(s,'enabled:motionEnabled})',"enabled:motionEnabled && raster?.effect!=='off'})")
    elif name=='BladeMenuPopup':
        s=change(s,"const key = 'blade.wallpaper.raster.effect', modes = window.Blade.rasterEffects;", "const key = 'blade.wallpaper.raster.effect', modes = {sky:'Как на панели',...window.Blade.rasterEffects};")
        s=change(s,"const saved = Services.prefs.getStringPref(key,'theme');", "const saved = Services.prefs.getStringPref(key,'sky');")
        s=change(s,"          if(id==='weather' && weather)cityControls();", """          if(id==='weather'){
            panel.append(textBlock('bs-result','Выбор погоды синхронизирует панель и статичные обои. В разделе «Обои» можно выбрать другой эффект.'));
            if(weather)cityControls();
          }""")
        s=change(s,"          action('Все настройки браузера',{bladeSettings:'1'},'system');", """          action('Браузер по умолчанию в Windows ↗',{bladeDefaults:'1'},'system');
          action('Все настройки браузера',{bladeSettings:'1'},'system');""")
        s=change(s,'          else if (ds.bladeProcesses || ds.bladeSettings || ds.bladeBuild) {',"""          else if (ds.bladeDefaults) {
            const link=Services.dirsvc.get('XREExeF',Ci.nsIFile).parent;
            link.append('StormLink.exe');
            if(link.isFile()){
              const proc=Cc['@mozilla.org/process/util;1'].createInstance(Ci.nsIProcess);
              proc.init(link);proc.run(false,['--defaults'],1);
            }else window.openTrustedLinkIn('about:preferences#general','tab');
            close=true;
          }
          else if (ds.bladeProcesses || ds.bladeSettings || ds.bladeBuild) {""")
    return s

def make(seed,out):
    out.mkdir(parents=True,exist_ok=True)
    for name,digest in ORIGINAL.items():
        f=seed/(name+'.uc.js');raw=f.read_bytes()
        if hashlib.sha256(raw).hexdigest()!=digest: raise ValueError('Wrong Storm revision: '+name)
        data=patch(name,raw.decode('utf8').replace('\r\n','\n')).encode('utf8')
        (out/f.name).write_bytes(data)
        print(name,len(data),hashlib.sha256(data).hexdigest())

if __name__=='__main__':make(Path(sys.argv[1]),Path(sys.argv[2]))
