using System;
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
 static Assembly lib;static string dir;static Type wizard,package;static BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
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
 static void Test(string path){
  Directory.CreateDirectory(path);string guest=Path.Combine(path,"foreign.txt");File.WriteAllText(guest,"keep");var obj=New(path,CancellationToken.None);
  try{Call(obj,"Install",0,true,true);throw new Exception("accepted foreign directory");}catch(TargetInvocationException e){Demand(e.InnerException is IOException,"wrong validation");}
  Demand(File.ReadAllText(guest)=="keep","foreign files");string root=Path.Combine(path,"S");
  var stop=new CancellationTokenSource();var cancel=Create(package,root,new Action<int,string>((v,msg)=>{if(v>=8)stop.Cancel();}),stop.Token,true);
  try{Call(cancel,"Install",0,true,true);throw new Exception("cancel ignored");}catch(TargetInvocationException e){Demand(e.InnerException is OperationCanceledException,"unexpected cancellation error: "+e.InnerException);}
  Demand(!Directory.EnumerateFileSystemEntries(root).Any(),"cancel left partial installation");stop.Dispose();Console.WriteLine("Cancel and occupied folder OK");
  obj=New(root,CancellationToken.None);Console.WriteLine(Call(obj,"Install",1,true,true));string profile=Path.Combine(root,"profile"),prefs=Path.Combine(profile,"prefs.js"),exe=Path.Combine(root,@"app\blade.exe"),link=Path.Combine(root,@"mock-desktop\Blade Storm.lnk");
  Demand(File.Exists(link)&&File.Exists(exe)&&File.ReadAllText(prefs).Contains("ink-tokyo"),"install assets");
  Demand(StockSha(Path.Combine(profile,"chrome","img","bg_ink-tokyo.webp"))=="7784c94a64782162e4240b940e9e4074a0dbde7cdbbb5f23714eacf19fcc91ca","HD wallpaper in template");
  Demand(Directory.GetFiles(profile,"*",SearchOption.AllDirectories).Length==923,"count");
  using(var h=SHA256.Create())using(var f=File.OpenRead(exe))Demand(BitConverter.ToString(h.ComputeHash(f)).Replace("-",String.Empty).ToLowerInvariant()=="32576a09128c322526669e1dc5f14cece5bec4fe9c96c5db487e964c95b9d017","binary");
  File.WriteAllText(Path.Combine(profile,"sample.txt"),"stay");string settings=File.ReadAllText(prefs)+"\n// QA bookmark marker";File.WriteAllText(prefs,settings);
  string stock=Path.Combine(profile,"chrome","img","bg_ink-rail.webp"),preview=Path.Combine(profile,"chrome","img","blade-previews","scene-ink-rail.webp"),customDir=Path.Combine(profile,"chrome","img","custom");
  Directory.CreateDirectory(customDir);File.WriteAllText(Path.Combine(customDir,"keep.txt"),"stay");File.WriteAllText(stock,"old-stock");File.WriteAllText(preview,"old-preview");
  using(var file=File.Open(Path.Combine(profile,"parent.lock"),FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
    try{Call(obj,"Install",4,false,false);throw new Exception("lock ignored");}catch(TargetInvocationException e){Demand(e.InnerException is IOException,"lock failure");}}
  File.Delete(Path.Combine(profile,"parent.lock"));Console.WriteLine(Call(obj,"Install",4,false,true));Demand(!File.Exists(link)&&File.ReadAllText(prefs)==settings&&File.Exists(exe),"reinstall");
  Demand(StockSha(stock)=="fe1c32e57c5e46c8641af8ae11a103c164d3dc667c18c291c5b1353050197998"&&StockSha(preview)=="b657c7479c3524566c27146002d0d6fdbc70a61b623d14423fdc3ca11da28b1d","stock wallpaper refresh");
  Demand(File.ReadAllText(Path.Combine(profile,"sample.txt"))=="stay"&&File.ReadAllText(Path.Combine(customDir,"keep.txt"))=="stay","user files kept on refresh");
  Call(obj,"Remove");Demand(File.ReadAllText(prefs)==settings&&File.ReadAllText(Path.Combine(profile,"sample.txt"))=="stay"&&!File.Exists(exe)&&!File.Exists(Path.Combine(root,@"mock-menu\Blade Storm.lnk")),"uninstall");Console.WriteLine("PASS install, locked profile, reinstall, shortcuts, uninstall, profile");
 }
 [STAThread] static int Main(string[] a){try{
  dir=a[1];lib=Assembly.LoadFile(Path.GetFullPath(a[0]));wizard=lib.GetType("Wizard");package=lib.GetType("Package");var app=new Application();
  if(a.Length>2&&a[2]=="test"){Test(Path.Combine(Path.GetDirectoryName(dir),Guid.NewGuid().ToString("N").Substring(0,3)));return 0;}
  object view=Create(wizard,false,true);var win=(Window)wizard.GetField("win",flags).GetValue(view);Call(view,"SetFolder",@"C:\Apps\Blade Storm");Render(win,"Setup");
  ((Button)((Panel)win.FindName("Thumbs")).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Demand(((TextBlock)win.FindName("SceneName")).Text=="Маска","scene click");Render(win,"SetupMask");Call(view,"Update",64,"Распаковываем браузер");Render(win,"Progress");Call(view,"Done","Стартовые обои: «Маска».");Render(win,"Done");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}}
}
