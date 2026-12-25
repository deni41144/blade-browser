using System.Collections.Generic;
using System.IO.Compression;
using System;
using System.Diagnostics;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Security.Cryptography;
class Verify {
 static Assembly lib;static string dir,setup;static Type wizard,package;static BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 static object Create(Type type,params object[] args){return Activator.CreateInstance(type,flags,null,args,null);}
 static object Call(object t,string m,params object[] args){return t.GetType().GetMethod(m,flags).Invoke(t,args);}
 static void Demand(bool ok,string why){if(!ok)throw new Exception(why);}
 static string StockSha(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-",String.Empty).ToLowerInvariant();}
 static void Render(Window w,string n){
  var el=(FrameworkElement)w.Content;el.Measure(new Size(1000,652));el.Arrange(new Rect(0,0,1000,652));el.UpdateLayout();
  var target=new RenderTargetBitmap(1000,652,96,96,PixelFormats.Pbgra32);target.Render(el);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(target));using(var f=File.Create(Path.Combine(dir,n+".png")))enc.Save(f);
  Console.WriteLine(n+" rendered");
 }
 static object New(string p,CancellationToken token){return Create(package,p,new Action<int,string>((v,msg)=>{if(v==1||v==96)Console.WriteLine(msg);}),token,true);}
 const string JS="profile/chrome/JS/BladeAppearance.uc.js", CSS="profile/chrome/CSS/BladeFolders.css";
 const string Version="profile/chrome/VERSION", Engine="app/blade.exe";
 static void Reject<T>(Action attempt,string name) where T:Exception {
  try { attempt(); }
  catch(TargetInvocationException e) { if(e.InnerException is T)return; throw; }
  throw new Exception("Expected refusal: "+name);
 }
 static void Put(string root,string name,string text){
  var path=Path.Combine(root,name);
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  File.WriteAllText(path,text);
 }
 static void Check(string root,Dictionary<string,string> hashes){
  foreach(var file in hashes)Demand(StockSha(Path.Combine(root,file.Key))==file.Value,"File mismatch: "+file.Key);
 }
 static Dictionary<string,string> Expected(){
  var hashes=new Dictionary<string,string>{{Engine,"32576a09128c322526669e1dc5f14cece5bec4fe9c96c5db487e964c95b9d017"}};
  using(var stream=lib.GetManifestResourceStream("payload"))
  using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
  using(var hash=SHA256.Create()){
   foreach(string name in new[]{JS,CSS,Version,"profile/chrome/img/bg_ink-rail.webp","profile/chrome/img/blade-previews/scene-ink-rail.webp"}){
    var entry=zip.GetEntry(name);
    Demand(entry!=null && entry.Length>0,"Missing payload: "+name);
    using(var file=entry.Open())hashes.Add(name,BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant());
   }
  }
  return hashes;
 }
 static void CheckVersion(string root){
  foreach(string name in new[]{".storm-version",Version})
   Demand(File.ReadAllText(Path.Combine(root,name)).Trim()=="158.0.7","Wrong version: "+name);
 }
 const string Build="profile/chrome/JS/BladeUpdateBuild.sys.mjs", Added="profile/chrome/JS/BladeQA-new.sys.mjs";
 static void VerifyArchive(){
  string size=Environment.GetEnvironmentVariable("STORM_VERIFY_UNPACKED");
  if(String.IsNullOrEmpty(size))return;
  using(var file=File.OpenRead(Path.Combine(Path.GetDirectoryName(setup),"chrome-update.zip")))
  using(var delta=new ZipArchive(file,ZipArchiveMode.Read))
  using(var stream=lib.GetManifestResourceStream("payload"))
  using(var payload=new ZipArchive(stream,ZipArchiveMode.Read))
  using(var hash=SHA256.Create()){
   Demand(payload.Entries.Sum(e=>e.Length)==Int64.Parse(size),"Unpacked installer size mismatch");
   var expected=payload.Entries.Where(e=>e.FullName.StartsWith("profile/chrome/",StringComparison.Ordinal)).ToDictionary(e=>e.FullName,StringComparer.Ordinal);
   Demand(expected.Count==delta.Entries.Count&&expected.ContainsKey(Version)&&expected.ContainsKey(Build),"Incomplete chrome archive");
   foreach(var entry in delta.Entries){
    ZipArchiveEntry original;
    Demand(expected.TryGetValue(entry.FullName,out original)&&original.Length==entry.Length,"Wrong chrome ZIP entry: "+entry.FullName);
    using(var a=original.Open())using(var b=entry.Open())Demand(hash.ComputeHash(a).SequenceEqual(hash.ComputeHash(b)),"Chrome content mismatch: "+entry.FullName);
    expected.Remove(entry.FullName);
   }
   Demand(expected.Count==0,"Missing stock chrome entries");
   Console.WriteLine("PASS all {0} delta files match Setup payload byte for byte (SHA-256), unpacked size {1}",delta.Entries.Count,size);
  }
 }
 static void Cli(string exe,string args,int expected){
  var info=new ProcessStartInfo(exe,args+" --testing"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var child=Process.Start(info)){
   Demand(child.WaitForExit(120000),"CLI timeout: "+args);
   Demand(child.ExitCode==expected,"CLI exit "+child.ExitCode+", expected "+expected+": "+args+" "+child.StandardError.ReadToEnd());
  }
 }
 static string Latest(string root){return Path.Combine(root,File.ReadAllText(Path.Combine(root,".storm-rollback")).Split(':')[0]);}
 static void Entry(ZipArchive zip,string path,string text){
  using(var output=new StreamWriter(zip.CreateEntry(path).Open()))output.Write(text);
 }
 static string Fixture(string version,int build,string bad=null){
  string path=Path.Combine(dir,Guid.NewGuid().ToString("N")+".zip");
  using(var file=File.Create(path))using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
   Entry(zip,Version,version+"\n");Entry(zip,Build,"export const STORM_BUILD = "+build+";\n");
   Entry(zip,JS,"// test "+build);Entry(zip,CSS,"/* test */");Entry(zip,Added,"// introduced "+build);
   Entry(zip,"profile/chrome/userChrome.css","/* root */");Entry(zip,"profile/chrome/userContent.css","/* content */");
   if(bad!=null)Entry(zip,bad,"must not be extracted");
  }
  return path;
 }
 static string DeltaArgs(string root,string archive,string version){
  return "--chrome-update \""+archive+"\" --sha256 "+StockSha(archive)+" --version "+version+" --wait-pid 0 --root \""+root+"\"";
 }
 static void Deltas(string root,Dictionary<string,string> expected,Dictionary<string,string> personal){
  const string first="2027.1.1", second="2027.1.2";
  string helper=Path.Combine(root,"Remove Storm.exe"), initial=Latest(root), archive=Fixture(first,8), digest=StockSha(archive);
  string helperHash=StockSha(helper), baseHash=StockSha(Path.Combine(root,".storm-base"));
  string log=Path.Combine(root,"profile/storm-update.jsonl");
  Demand(File.ReadAllLines(log).Last().Contains("\"exitCode\":0"),"Missing self-update log");
  Cli(helper,"--self-update --quiet",4);
  Cli(helper,"--unknown-argument",4);
  string baseFile=Path.Combine(root,".storm-base"),baseText=File.ReadAllText(baseFile);
  File.Delete(baseFile);
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"ChromeUpdate",archive,digest,first),"missing base");
  File.WriteAllText(baseFile,baseText);
  string stale=Fixture(first,7);
  Reject<InvalidDataException>(()=>Call(New(root,CancellationToken.None),"ChromeUpdate",stale,StockSha(stale),first),"stale build");
  Cli(helper,DeltaArgs(root,archive,first).Replace(digest,new string('0',64)),1);
  Demand(File.ReadAllLines(log).Last().Contains("\"exitCode\":1"),"Missing failed delta log");
  foreach(string bad in new[]{"profile/prefs.js","profile/chrome/../prefs.js","profile/chrome/js/bladeappearance.uc.js","profile/chrome/AUX.txt","profile/chrome/x:ads"}){
   string broken=Fixture(first,8,bad);
   Reject<InvalidDataException>(()=>Call(New(root,CancellationToken.None),"ChromeUpdate",broken,StockSha(broken),first),bad);
  }
  var interrupted=Create(package,root,new Action<int,string>((v,msg)=>{if(v==97)throw new IOException("QA pre-commit fault");}),CancellationToken.None,true);
  Reject<IOException>(()=>Call(interrupted,"ChromeUpdate",archive,digest,first),"interrupted delta");
  Check(root,personal);Check(root,expected);CheckVersion(root);
  Demand(!File.Exists(Path.Combine(root,Added))&&Latest(root)==initial,"Failed delta changed state");
  Cli(helper,DeltaArgs(root,archive,first),0);
  string backup=Latest(root);
  Demand(backup!=initial&&File.Exists(Path.Combine(root,Added))&&File.ReadAllText(Path.Combine(root,".storm-version"))==first,"Delta not applied");
  Check(root,personal);
  Demand(StockSha(helper)==helperHash&&StockSha(Path.Combine(root,".storm-base"))==baseHash&&StockSha(Path.Combine(root,Engine))==expected[Engine],"Delta touched engine/helper/base");
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"Update"),"setup downgrade");
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"ChromeUpdate",archive,digest,first),"delta replay");
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"Rollback",initial),"stale backup");
  Put(root,"profile/chrome/JS/new-local.uc.js","created after delta");
  personal.Add("profile/chrome/JS/new-local.uc.js",StockSha(Path.Combine(root,"profile/chrome/JS/new-local.uc.js")));
  Cli(helper,DeltaArgs(root,Fixture(second,9),second),0);
  string last=Latest(root);
  Demand(File.ReadAllText(Path.Combine(root,Version)).Trim()==second&&last!=backup,"Second delta failed");
  Reject<IOException>(()=>Call(interrupted,"Rollback",last),"interrupted rollback");
  Demand(Latest(root)==last&&File.ReadAllText(Path.Combine(root,Version)).Trim()==second,"Interrupted rollback changed state");
  Check(root,personal);
  Cli(setup,"--rollback \""+last+"\" --root \""+root+"\"",0);
  Demand(Latest(root)==backup&&File.ReadAllText(Path.Combine(root,Version)).Trim()==first,"Incorrect rollback target");
  Put(backup,"unexpected.txt","tampered");
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"Rollback",backup),"tampered backup");
  File.Delete(Path.Combine(backup,"unexpected.txt"));
  string introduction=File.ReadAllText(Path.Combine(root,Added));
  Put(root,Added,"modified after installation");
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"Rollback",backup),"newly added file was modified");
  Put(root,Added,introduction);
  Cli(setup,"--rollback \""+backup+"\"",0);
  Demand(!File.Exists(Path.Combine(root,Added))&&Latest(root)==initial,"Rollback left new stock files");
  Check(root,personal);Check(root,expected);CheckVersion(root);
  Demand(!Directory.EnumerateDirectories(root,".s-*").Any(),"Orphaned staging directory");
  Console.WriteLine("PASS two CLI deltas, bad ZIP/hash, no downgrade, interrupted apply/rollback, tamper refusal and recovery with user files");
 }
 static void Test(){
  Demand(Path.GetFullPath(dir).TrimEnd('\\')==Path.GetTempPath().TrimEnd('\\'),"Expected private TEMP");
  string foreign=Path.Combine(dir,"F"),root=Path.Combine(dir,"S");
  Demand(!Directory.Exists(foreign)&&!Directory.Exists(root),"Test directories already exist");
  var expected=Expected();
  Put(foreign,"foreign.txt","keep");
  Reject<IOException>(()=>Call(New(foreign,CancellationToken.None),"Install",0,false,false),"occupied directory");
  Reject<IOException>(()=>Call(New(foreign,CancellationToken.None),"Update"),"unrecognized directory");
  Demand(Directory.GetFileSystemEntries(foreign).Length==1 && File.ReadAllText(Path.Combine(foreign,"foreign.txt"))=="keep","Foreign directory changed");
  using(var stop=new CancellationTokenSource()){
   var cancel=Create(package,root,new Action<int,string>((v,msg)=>{if(v>=8)stop.Cancel();}),stop.Token,true);
   Reject<OperationCanceledException>(()=>Call(cancel,"Install",0,false,false),"cancel");
  }
  Demand(!Directory.Exists(root)||!Directory.EnumerateFileSystemEntries(root).Any(),"Partial installation after cancellation");
  Console.WriteLine("PASS occupied/foreign directory refusal, cancellation");

  Call(New(root,CancellationToken.None),"Install",1,true,true);
  Check(root,expected);
  CheckVersion(root);
  string prefs=Path.Combine(root,"profile/prefs.js");
  string desktop=Path.Combine(root,"mock-desktop/Blade Storm.lnk"),menu=Path.Combine(root,"mock-menu/Blade Storm.lnk");
  Demand(File.Exists(desktop)&&File.Exists(menu)&&File.ReadAllText(prefs).Contains("ink-tokyo"),"New installation assets");
  Console.WriteLine("PASS fresh 158.0.7: engine, wallpaper, shortcuts, chrome JS/CSS and VERSION");

  Demand(File.ReadAllText(Path.Combine(root,".storm-base"))=="e59339a18c261d5eed2c2b022fe9bf9756714219ccfebfb25d50b81b799caacc","Wrong engine base");
  // Previous builds did not ship either marker. Check every supported predecessor.
  File.Delete(Path.Combine(root,".storm-base"));
  File.Delete(Path.Combine(root,Build));
  foreach(string old in new[]{"158.0.1","158.0.2","158.0.3","158.0.4","158.0.5"}){
   Put(root,".storm-version",old);Put(root,Version,old+"\n");
   Call(New(root,CancellationToken.None),"CheckTarget");
  }
  Put(root,".storm-version","158.0.1");
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"CheckTarget"),"version mismatch");
  // Synthetic 158.0.2, with the authentic ownership stamp, helper and engine.
  Put(root,".storm-version","158.0.2");
  Put(root,Version,"158.0.2\n");
  Put(root,JS,"// old BladeAppearance 158.0.2");
  File.Delete(Path.Combine(root,CSS));
  Put(root,"profile/chrome/img/bg_ink-rail.webp","old-stock");
  Put(root,"profile/chrome/img/blade-previews/scene-ink-rail.webp","old-preview");
  File.AppendAllText(prefs,"\r\nuser_pref(\"qa.custom\", \"Тест\");\r\n");
  var personal=new Dictionary<string,string>{{"profile/prefs.js",StockSha(prefs)}};
  foreach(string name in new[]{"profile/user.js","profile/places.sqlite","profile/cookies.sqlite","profile/sessionstore.jsonlz4",
                              "profile/storage/default/qa/fixture.bin","profile/chrome/JS/QA-local.uc.js","profile/chrome/img/custom/keep.webp"}){
   Put(root,name,"QA only\0"+name+"\r\n");
   personal.Add(name,StockSha(Path.Combine(root,name)));
  }
  var before=new Dictionary<string,string>(personal);
  foreach(string name in expected.Keys.Concat(new[]{".storm-install",".storm-version","Remove Storm.exe"}))
   if(name!=CSS)before.Add(name,StockSha(Path.Combine(root,name)));
  string locked=Path.Combine(root,"profile/parent.lock");
  using(File.Open(locked,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
   Reject<IOException>(()=>Call(New(root,CancellationToken.None),"Update"),"profile lock");
  File.Delete(locked);
  Check(root,before);
  Reject<IOException>(()=>Call(New(root,CancellationToken.None),"Install",0,false,false),"install over existing Storm");
  Check(root,before);
  Console.WriteLine("PASS profile lock and accidental reinstall refused");

  bool injected=false;
  var interrupted=Create(package,root,new Action<int,string>((v,msg)=>{
   if(v==97){injected=true;throw new IOException("QA pre-commit fault");}
  }),CancellationToken.None,true);
  Reject<IOException>(()=>Call(interrupted,"Update"),"pre-commit fault");
  Demand(injected&&!File.Exists(Path.Combine(root,CSS)),"No rollback of added CSS");
  Check(root,before);
  Demand(!File.Exists(Path.Combine(root,".storm-base"))&&!File.Exists(Path.Combine(root,Build)),"New build markers left after failure");
  Console.WriteLine("PASS interrupted update rolled back");

  // Released 158.0.2 did not create this marker. Keep chrome/VERSION and the owner stamp.
  File.Delete(Path.Combine(root,".storm-version"));
  Call(New(root,CancellationToken.None),"Update");
  Check(root,expected);
  CheckVersion(root);
  Check(root,personal);
  Demand(File.Exists(desktop)&&File.Exists(menu),"Lost mock shortcuts");
  Demand(Directory.EnumerateDirectories(root,"Storm-backup-*").Any(b=>File.Exists(Path.Combine(b,JS))&&StockSha(Path.Combine(b,JS))==before[JS]),"Missing original JS backup");
  Console.WriteLine("PASS synthetic 158.0.2 -> 158.0.7: JS replaced, CSS added, VERSION, backup and {0} personal fixtures",personal.Count);
  string fullBackup=Latest(root);
  Cli(setup,"--rollback \""+fullBackup+"\"",0);
  Check(root,personal);
  Demand(StockSha(Path.Combine(root,JS))==before[JS]&&!File.Exists(Path.Combine(root,CSS))&&
         !File.Exists(Path.Combine(root,".storm-base"))&&!File.Exists(Path.Combine(root,Build)),"Full rollback did not restore legacy state");
  Console.WriteLine("PASS explicit full rollback restored old chrome and removed introduced files");
  Put(root,".storm-version","158.0.3");
  Put(root,Version,"158.0.3\n");
  Put(root,JS,"// old BladeAppearance 158.0.3");
  Call(New(root,CancellationToken.None),"Update");
  Check(root,expected);
  CheckVersion(root);
  Check(root,personal);
  Console.WriteLine("PASS synthetic 158.0.3 -> 158.0.7: engine/chrome updated, profile kept");
  File.Delete(Path.Combine(root,".storm-base"));
  File.Delete(Path.Combine(root,Build));
  Put(root,".storm-version","158.0.5");
  Put(root,Version,"158.0.5\n");
  Put(root,JS,"// old BladeAppearance 158.0.5");
  var cli=new ProcessStartInfo(setup,"--self-update --wait-pid 0 --root \""+root+"\" --testing"){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var child=Process.Start(cli)){
   string output=child.StandardOutput.ReadToEnd(),errors=child.StandardError.ReadToEnd();
   child.WaitForExit();
   Demand(child.ExitCode==0,"Self-update CLI failed: "+child.ExitCode+" "+output+" "+errors);
  }
  Check(root,expected);
  CheckVersion(root);
  Check(root,personal);
  Console.WriteLine("PASS browser-launched self-update 158.0.5 -> 158.0.7 (headless CLI)");
  Deltas(root,expected,personal);
  Call(New(root,CancellationToken.None),"Remove");
  Check(root,personal);
  Demand(!File.Exists(Path.Combine(root,Engine))&&!File.Exists(desktop)&&!File.Exists(menu),"Uninstall");
  Console.WriteLine("PASS test removal preserved profile");
 }
 [STAThread] static int Main(string[] a){try{
  dir=a[1];setup=Path.GetFullPath(a[0]);lib=Assembly.LoadFile(setup);package=lib.GetType("Package",true);
  VerifyArchive();
  if(a.Length==3&&a[2]=="test"){Test();return 0;}
  Demand(a.Length==2,"Unknown mode");
  wizard=lib.GetType("Wizard");var app=new Application();
  object view=Create(wizard,false,true);var win=(Window)wizard.GetField("win",flags).GetValue(view);Call(view,"SetFolder",@"C:\Apps\Blade Storm");Render(win,"Setup");
  ((Button)((Panel)win.FindName("Thumbs")).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Demand(((TextBlock)win.FindName("SceneName")).Text=="Маска","scene click");Render(win,"SetupMask");Call(view,"Update",64,"Распаковываем браузер");Render(win,"Progress");Call(view,"Done","Стартовые обои: «Маска».");Render(win,"Done");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}}
}
