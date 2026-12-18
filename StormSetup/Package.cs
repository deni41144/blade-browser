using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using Microsoft.Win32;
using System.Runtime.InteropServices;

internal sealed class Package {
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BladeStormV2";
    const string Stamp = "Blade Storm 158.0 / 5e71b998-1744-4d26-b332-d95c9b378703";
    const string Tag = ".storm-install";
    const string Name = "Blade Storm";
    const string Helper = "Remove Storm.exe";
    internal static readonly string[] Ids = {"ink-rail","ink-tokyo","air-swifts","ink-umbra","ink-soul","air-winter"};
    internal static readonly string[] Titles = {"Лунный экспресс","Маска","Стрижи","Чёрное солнце","Проводник","Зимняя полоса"};
    internal static readonly string[] Notes = {"Ночная станция   /   Лепестки","Токио   /   Гроза","Авиашоу   /   Облака","Затмение   /   Пепел","Закат   /   Искры","Аэродром   /   Снег"};
    internal static readonly string[] Colors = {"#D6BEFF","#FFA3B9","#9CCFFF","#FFA28E","#FFBD85","#B6D9FF"};
    // These built-in assets may be refreshed on reinstall; user files and prefs are never touched.
    internal static readonly string[] Stock = {"profile/chrome/img/bg_ink-rail.webp","profile/chrome/img/bg_ink-tokyo.webp","profile/chrome/img/bg_ink-umbra.webp","profile/chrome/img/bg_ink-soul.webp","profile/chrome/img/blade-previews/scene-ink-rail.webp","profile/chrome/img/blade-previews/scene-ink-tokyo.webp","profile/chrome/img/blade-previews/scene-ink-umbra.webp","profile/chrome/img/blade-previews/scene-ink-soul.webp"};
    static readonly Dictionary<string,string> Scripts = new Dictionary<string,string> {
        {"profile/chrome/JS/BladeHeroClock.uc.js","f078e3104468e2c9b36ff4960d804b432004eb5eadc20b11358403b40ce1bb79"},
        {"profile/chrome/JS/BladeAppearance.uc.js","9932f0ad81481be2f0fbb2e79d8cd9e2f0a40b47a7fc3ab7300cc014a4f28b41"},
        {"profile/chrome/JS/BladeThemeEngine.uc.js","b76b4b5ab65faf05d0d2a9346d3de868664afea895281e5b1169d5c7e34d70a7"},
        {"profile/chrome/JS/BladeMenuPopup.uc.js","46c676e2f7c24abac274c9d577aad028d602ced0138550db2ce6ace494f6d501"}
    };
    static bool IsStock(string entry){return Scripts.ContainsKey(entry)||Array.IndexOf(Stock,entry)>=0;}
    static string FileDigest(string file){SafeDirectory(file);using(var s=File.OpenRead(file))return Digest(s);}
    static void CheckScript(string dst,string entry,string freshHash){
        string oldHash;
        if(!Scripts.TryGetValue(entry,out oldHash)||!File.Exists(dst))return;
        string hash=FileDigest(dst);
        if(hash!=oldHash&&hash!=freshHash)throw new IOException("Файл изменён вручную. Сохраните его отдельно: "+dst);
    }
    static void UnpackResource(string id,string file){
        using(var data=Resource(id))using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))data.CopyTo(output);
    }
    internal static string Registered {
        get { using (var key = Registry.CurrentUser.OpenSubKey(Key)) return key==null ? null : key.GetValue("InstallLocation") as string; }
    }
    internal static string DefaultPath { get {return Registered ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Blade Storm");} }
    internal static Stream Resource(string id) {
        var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(id);
        if(s==null)throw new InvalidDataException("Нет ресурса: "+id);return s;
    }
    internal readonly string Root;
    internal readonly bool Testing;
    readonly Action<int,string> change;
    readonly CancellationToken cancel;
    string At(string name) {return Path.Combine(Root,name);}
    internal bool HasProfile {get{return Directory.Exists(At("profile"));}}
    internal bool Owned { get {return File.Exists(At(Tag)) && File.ReadAllText(At(Tag))==Stamp;} }
    internal Package(string folder,Action<int,string> progress,CancellationToken token,bool test=false){
        Root=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        change=progress;cancel=token;Testing=test;
    }
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static void CheckFolder(string p){
        if(!Path.IsPathRooted(p)||p.Length<4||p.StartsWith(@"\\")||p.Contains("..")||p.Length+Identity.Longest+27>255)
            throw new IOException("Выберите локальную папку с более коротким путём.");
        for(var f=new DirectoryInfo(p);f!=null;f=f.Parent){
            if(f.Exists && (f.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Выберите папку без ссылок и перенаправлений.");
        }
    }
    static void SafeDirectory(string dir){if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("В папке найдена ссылка. Файлы оставлены на месте.");}
    // Never recurse through junctions. Only call this for a private staging directory
    // or for a verified application tree, never a user profile.
    static void Clean(string dir){
        if(!Directory.Exists(dir))return;SafeDirectory(dir);
        foreach(var path in Directory.EnumerateFiles(dir)){SafeDirectory(path);File.Delete(path);}
        foreach(var path in Directory.EnumerateDirectories(dir))Clean(path);
        Directory.Delete(dir,false);
    }
    static void EnsureClosed(string path){
        if(!File.Exists(path))return;
        try{using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){} }
        catch(IOException){throw new IOException("Сначала закройте окна Blade Storm и повторите попытку.");}
    }
    void CheckRoot(){
        CheckFolder(Root);
        if(!Testing && Registered!=null&&!Same(Registered,Root))throw new IOException("На компьютере уже есть Storm. Выберите установленную копию.");
        if(Directory.Exists(Root) && !Owned && Directory.EnumerateFileSystemEntries(Root).Any())throw new IOException("Эта папка занята. Выберите пустую папку для Blade Storm.");
        if(Directory.Exists(Root))SafeDirectory(Root);
        if(HasProfile){
            foreach(string dir in new[]{"profile",@"profile\chrome",@"profile\chrome\JS",@"profile\chrome\img",@"profile\chrome\img\blade-previews"})
                if(Directory.Exists(At(dir)))SafeDirectory(At(dir));
            EnsureClosed(At(@"profile\parent.lock"));
        }
        if(Directory.Exists(At("app"))){SafeDirectory(At("app"));EnsureClosed(At(@"app\blade.exe"));}
    }
    static string Digest(Stream stream){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
    static string Target(string stage,string entry){
        if(!entry.StartsWith("app/",StringComparison.Ordinal)&&!entry.StartsWith("profile/",StringComparison.Ordinal))throw new InvalidDataException("Неизвестная папка пакета.");
        if(entry.Contains(":")||entry.Contains("\\")||entry.Split('/').Any(x=>x==".."||x=="."||x.Length==0))throw new InvalidDataException("Недопустимый путь в пакете.");
        var file=Path.GetFullPath(Path.Combine(stage,entry));
        if(!file.StartsWith(stage+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Неверный путь.");return file;
    }
    void Expand(string stage,bool keep,int choice){
        using(var input=Resource("payload")){
            change(1,"Проверяем целостность пакета");
            if(Digest(input)!=Identity.Hash)throw new InvalidDataException("Архив повреждён. Скачайте установщик заново.");
            input.Position=0;cancel.ThrowIfCancellationRequested();
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                long total=zip.Entries.Where(e=>!keep||e.FullName.StartsWith("app/",StringComparison.Ordinal)||IsStock(e.FullName)).Sum(e=>e.Length), done=0;
                var data=new byte[131072];int prev=-1;
                foreach(var e in zip.Entries){
                    cancel.ThrowIfCancellationRequested();
                    string dst=Target(stage,e.FullName);bool profile=e.FullName.StartsWith("profile/",StringComparison.Ordinal);
                    if(keep&&profile&&!IsStock(e.FullName))continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    using(var source=e.Open())using(var file=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        int count;while((count=source.Read(data,0,data.Length))>0){
                            cancel.ThrowIfCancellationRequested();file.Write(data,0,count);done+=count;
                            int step=(int)(5+done*89/total);if(prev!=step){change(step,profile?"Добавляем обои и оформление":"Распаковываем браузер");prev=step;}
                        }
                        if(file.Length!=e.Length)throw new InvalidDataException("Неполный файл: "+e.Name);
                    }
                }
            }
        }
        if(!File.Exists(Path.Combine(stage,@"app\blade.exe")))throw new InvalidDataException("Нет файла приложения.");
        if(!keep){
            string prefs=Path.Combine(stage,@"profile\prefs.js");var content=File.ReadAllText(prefs);
            const string old="orig:STUDIO Boreal Observatory.webp";
            if(!content.Contains(old))throw new InvalidDataException("Шаблон профиля не совпал.");
            File.WriteAllText(prefs,content.Replace(old,Ids[choice]),new UTF8Encoding(false));
        }
        using(var rem=Resource("remove"))using(var output=File.Create(Path.Combine(stage,Helper)))rem.CopyTo(output);
        UnpackResource("link",Path.Combine(stage,@"app\StormLink.exe"));
        File.WriteAllText(Path.Combine(stage,Tag),Stamp);
    }
    internal string Args {get{return "--no-remote --new-instance --profile \""+At("profile")+"\" about:newtab";}}
    internal string Exe {get{return At(@"app\blade.exe");}}
    internal void Launch(){Process.Start(new ProcessStartInfo(Exe,Args){WorkingDirectory=At("app"),UseShellExecute=true});}
    string Shortcut(bool desk){
        string dir=Testing?At(desk?"mock-desktop":"mock-menu"):Environment.GetFolderPath(desk?Environment.SpecialFolder.DesktopDirectory:Environment.SpecialFolder.Programs);
        if(String.IsNullOrEmpty(dir))throw new IOException("Папка ярлыков недоступна.");return Path.Combine(dir,Name+".lnk");
    }
    void Link(bool desk,bool create){
        string path=Shortcut(desk);if(!create&&!File.Exists(path))return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));dynamic lnk=null;
        try{
            lnk=shell.CreateShortcut(path);
            if(File.Exists(path)&&(!Same(lnk.TargetPath,Exe)||!Same(lnk.Arguments,Args)))return;
            if(!create){File.Delete(path);return;}
            lnk.TargetPath=Exe;lnk.Arguments=Args;lnk.WorkingDirectory=At("app");lnk.Description="Blade Storm · V2";lnk.IconLocation=Exe+",0";lnk.Save();
        }finally{if(lnk!=null)Marshal.FinalReleaseComObject(lnk);Marshal.FinalReleaseComObject(shell);}
    }
    void Register(){
        if(Testing)return;
        using(var key=Registry.CurrentUser.CreateSubKey(Key)){
            key.SetValue("DisplayName",Name);key.SetValue("InstallLocation",Root);key.SetValue("DisplayVersion","158.0.2");
            key.SetValue("Publisher","Blade Creations");key.SetValue("DisplayIcon",Exe+",0");key.SetValue("EstimatedSize",(int)(Identity.Size/1024),RegistryValueKind.DWord);
            key.SetValue("NoModify",1);key.SetValue("NoRepair",1);key.SetValue("UninstallString","\""+At(Helper)+"\"");
        }
    }
    void RefreshStock(string stage,List<string> fresh,List<string> saved){
        foreach(string entry in Stock.Concat(Scripts.Keys)){
            string src=Target(stage,entry);if(!File.Exists(src))continue;
            string rel=entry.Substring("profile/".Length).Replace('/',Path.DirectorySeparatorChar);
            string dst=Path.Combine(At("profile"),rel);Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if(Scripts.ContainsKey(entry))CheckScript(dst,entry,FileDigest(src));
            string bak=Path.Combine(stage,"saved-"+saved.Count);
            if(File.Exists(dst)){File.Move(dst,bak);saved.Add(bak+"\u0001"+dst);}else fresh.Add(dst);
            File.Move(src,dst);
        }
    }
    internal string Install(int choice,bool desktop,bool menu){
        if(choice<0||choice>=Ids.Length)throw new ArgumentOutOfRangeException("choice");
        CheckRoot();if(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace<Identity.Size+33554432)throw new IOException("Освободите не менее 765 МБ на диске установки.");
        bool existing=Owned,keep=HasProfile;
        Directory.CreateDirectory(Root);
        string stage=At(".s-"+Guid.NewGuid().ToString("N").Substring(0,10));Directory.CreateDirectory(stage);
        var moved=new List<string>();var backup=new List<string>();var fresh=new List<string>();var saved=new List<string>();bool complete=false,rollbackOk=true;
        try{
            Expand(stage,keep,choice);cancel.ThrowIfCancellationRequested();change(96,"Завершаем установку");
            if(HasProfile!=keep||Owned!=existing)throw new IOException("Папка изменилась. Повторите установку.");
            if(existing)CheckRoot();
            string[] parts=keep?new[]{"app",Helper}:new[]{"app",Helper,"profile"};
            foreach(string name in parts){
                var target=At(name);var next=Path.Combine(stage,name);var old=Path.Combine(stage,"old-"+name);
                if(existing&&(Directory.Exists(target)||File.Exists(target))){
                    if(name=="profile")throw new IOException("Профиль уже существует.");
                    if(name=="app")Directory.Move(target,old);else File.Move(target,old);backup.Add(name);
                }
                if(name==Helper)File.Move(next,target);else Directory.Move(next,target);moved.Add(name);
            }
            if(keep)RefreshStock(stage,fresh,saved);
            if(!existing){File.Move(Path.Combine(stage,Tag),At(Tag));moved.Add(Tag);}
            bool freshRegistration=!Testing&&!BrowserRegistration.Check(Registry.CurrentUser,Root);
            if(!Testing)BrowserRegistration.Add(Registry.CurrentUser,Root);
            try{Register();complete=true;}catch{if(freshRegistration)BrowserRegistration.Remove(Registry.CurrentUser,Root);throw;}
        }finally{
            if(!complete){
                rollbackOk=false;
                foreach(string dst in fresh)if(File.Exists(dst))File.Delete(dst);
                foreach(string pair in saved){int k=pair.IndexOf('\u0001');File.Move(pair.Substring(0,k),pair.Substring(k+1));}
                moved.Reverse();foreach(string n in moved){if(n==Helper||n==Tag)File.Move(At(n),Path.Combine(stage,n));else Directory.Move(At(n),Path.Combine(stage,n));}
                foreach(string n in backup){var old=Path.Combine(stage,"old-"+n);if(n==Helper)File.Move(old,At(n));else Directory.Move(old,At(n));}
                rollbackOk=true;
            }
            if(rollbackOk)try{Clean(stage);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        change(99,"Настраиваем ярлыки");
        try{Link(true,desktop);Link(false,menu);}catch(Exception){return "Не все ярлыки удалось создать. Повторите установку для восстановления.";}
        return keep?"Профиль, закладки и пользовательские обои сохранены; штатные обои обновлены.":"Стартовые обои: «"+Titles[choice]+"».";
    }
    // Hotfix only for the published 158.0.1 install. All inputs are checked before changing a file.
    internal void Repair(RegistryKey hive){
        CheckRoot();
        if(!Owned||!HasProfile||(!Testing&&!Same(Registered,Root))||FileDigest(Exe)!="32576a09128c322526669e1dc5f14cece5bec4fe9c96c5db487e964c95b9d017")
            throw new IOException("Не найдена установленная Blade Storm 158.0. Используйте полный установщик.");
        bool first=!BrowserRegistration.Check(hive,Root);
        var items=new Dictionary<string,string>();
        foreach(string script in Scripts.Keys)items.Add(script,Path.GetFileName(script));
        items.Add(Helper,"remove");items.Add("app/StormLink.exe","link");
        var files=new List<string>();
        foreach(var pair in items){
            string path=At(pair.Key),hash;
            using(var data=Resource(pair.Value))hash=Digest(data);
            if(File.Exists(path)&&FileDigest(path)==hash)continue;
            if(Scripts.ContainsKey(pair.Key)){
                if(!File.Exists(path))throw new IOException("Отсутствует файл: "+path);
                CheckScript(path,pair.Key,hash);
            }else if(pair.Key==Helper){
                if(FileDigest(path)!="f930b51d68cbb22e0d2992deacef2c0696685413acbe511220ab00f0b0ff22d1")throw new IOException("Неподдерживаемая версия мастера. Используйте полный установщик.");
            }else if(File.Exists(path))throw new IOException("Неизвестный обработчик: "+path);
            files.Add(pair.Key);
        }
        var backup=At("Storm-backup-"+Guid.NewGuid().ToString("N").Substring(0,10));
        var changed=new List<string>();
        if(files.Count!=0)Directory.CreateDirectory(backup);
        try{
            foreach(string entry in files){
                string file=At(entry),saved=Path.Combine(backup,Path.GetFileName(file)),next=saved+".new";
                UnpackResource(items[entry],next);
                if(File.Exists(file))File.Replace(next,file,saved);else File.Move(next,file);
                changed.Add(entry);
            }
            BrowserRegistration.Add(hive,Root);
            if(!Testing)using(var k=hive.OpenSubKey(Key,true))k.SetValue("DisplayVersion","158.0.2");
        }catch{
            changed.Reverse();
            foreach(string entry in changed){
                string file=At(entry),saved=Path.Combine(backup,Path.GetFileName(file));
                if(File.Exists(saved))File.Replace(saved,file,null);else File.Delete(file);
            }
            if(first)BrowserRegistration.Remove(hive,Root);
            throw;
        }
    }
    internal void Remove(){
        CheckRoot();if(!Owned || (!Testing&&!Same(Registered,Root)))throw new IOException("Не найден подтверждённый экземпляр Blade Storm.");
        change(10,"Удаляем файлы приложения");
        Clean(At("app"));change(90,"Убираем ярлыки");Link(true,false);Link(false,false);
        if(!Testing){BrowserRegistration.Remove(Registry.CurrentUser,Root);Registry.CurrentUser.DeleteSubKey(Key,false);}
        // Keep ownership stamp and profile for a later installation. The running
        // maintenance executable is retained alongside the profile.
        if(Testing)File.Delete(At(Helper));
    }
}
