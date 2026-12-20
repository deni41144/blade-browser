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
    const string VersionTag = ".storm-version";
    const string EngineHash = "32576a09128c322526669e1dc5f14cece5bec4fe9c96c5db487e964c95b9d017";
    // Only exact entries of the verified clean payload are managed; never mirror/delete profile data.
    static bool IsStock(string entry){return entry.StartsWith("profile/chrome/",StringComparison.Ordinal);}
    static string FileDigest(string file){SafeDirectory(file);using(var s=File.OpenRead(file))return Digest(s);}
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
    internal bool Owned { get {
        if(!ExistsSafe(At(Tag)))return false;
        return new FileInfo(At(Tag)).Length<256 && File.ReadAllText(At(Tag))==Stamp;
    } }
    internal bool IsUpgrade {get {
        CheckFolder(Root);
        return Owned && ExistsSafe(At("app"));
    }}
    internal Package(string folder,Action<int,string> progress,CancellationToken token,bool test=false){
        Root=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        change=progress;cancel=token;Testing=test;
    }
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static void CheckFolder(string p){
        if(!Path.IsPathRooted(p)||p.Length<4||p.StartsWith(@"\\")||p.Contains("..")||p.Length+Identity.Longest+27>255)
            throw new IOException("Выберите локальную папку с более коротким путём.");
        var parents=new Stack<string>();
        for(var f=new DirectoryInfo(p);f!=null;f=f.Parent)parents.Push(f.FullName);
        foreach(var parent in parents)if(!ExistsSafe(parent))break;
    }
    static bool ExistsSafe(string path){
        try{SafeDirectory(path);return true;}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }
    static void CheckTree(string dir){
        SafeDirectory(dir);
        foreach(var item in Directory.EnumerateFileSystemEntries(dir)){
            SafeDirectory(item);
            if(Directory.Exists(item))CheckTree(item);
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
    void CheckRoot(string stage=null){
        CheckFolder(Root);
        if(!Testing){
            using(var key=Registry.CurrentUser.OpenSubKey(Key)){
                if(key!=null){
                    if(!Same(key.GetValue("InstallLocation") as string,Root)||!Owned)
                        throw new IOException("Выберите зарегистрированную установку Blade Storm.");
                    CheckVersion(key.GetValue("DisplayVersion") as string);
                }
            }
        }
        if(!Directory.Exists(Root))return;
        if(!Owned){
            if(Directory.EnumerateFileSystemEntries(Root).Any(p=>!Same(p,stage)))
                throw new IOException("Эта папка занята. Выберите пустую папку для Blade Storm.");
            return;
        }
        if(ExistsSafe(At(VersionTag))){
            if(new FileInfo(At(VersionTag)).Length>64)throw new IOException("Не удалось проверить версию Storm.");
            CheckVersion(File.ReadAllText(At(VersionTag)).Trim());
        }
        if(!ExistsSafe(At("profile"))||!ExistsSafe(At(@"profile\chrome"))||!Directory.Exists(At(@"profile\chrome")))
            throw new IOException("Не найден профиль Blade Storm. Папка оставлена без изменений.");
        if(ExistsSafe(At(@"profile\parent.lock")))EnsureClosed(At(@"profile\parent.lock"));
        CheckTree(At(@"profile\chrome"));
        bool helper=ExistsSafe(At(Helper));
        if(ExistsSafe(At("app"))){
            CheckTree(At("app"));
            EnsureClosed(Exe);
            if(!helper||!File.Exists(At(Helper))||!File.Exists(Exe)||FileDigest(Exe)!=EngineHash)
                throw new IOException("Не удалось подтвердить сборку Blade Storm 158.0. Файлы не изменены.");
        }else if(!Testing && Registered!=null)throw new IOException("Не найдены файлы зарегистрированного браузера.");
    }
    static void CheckVersion(string version){
        if(version!="158.0.1" && version!="158.0.2" && version!="158.0.3" && version!="158.0.4" && version!=Identity.Version)
            throw new IOException("Неподдерживаемая версия Blade Storm. Файлы не изменены.");
    }
    static string Digest(Stream stream){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
    static string Target(string stage,string entry){
        if(!entry.StartsWith("app/",StringComparison.Ordinal)&&!entry.StartsWith("profile/",StringComparison.Ordinal))throw new InvalidDataException("Неизвестная папка пакета.");
        if(entry.Contains(":")||entry.Contains("\\")||entry.Split('/').Any(x=>x==".."||x=="."||x.Length==0))throw new InvalidDataException("Недопустимый путь в пакете.");
        var file=Path.GetFullPath(Path.Combine(stage,entry));
        if(!file.StartsWith(stage+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Неверный путь.");return file;
    }
    List<string> Expand(string stage,bool keep,int choice){
        var stock=new List<string>();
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
                    if(keep && profile)stock.Add(e.FullName);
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
        if(FileDigest(Path.Combine(stage,@"app\blade.exe"))!=EngineHash ||
           File.ReadAllText(Path.Combine(stage,@"profile\chrome\VERSION")).Trim()!=Identity.Version)
            throw new InvalidDataException("Сборка браузера не соответствует версии установщика.");
        if(!keep){
            string prefs=Path.Combine(stage,@"profile\prefs.js");var content=File.ReadAllText(prefs);
            const string old="orig:STUDIO Boreal Observatory.webp";
            if(!content.Contains(old))throw new InvalidDataException("Шаблон профиля не совпал.");
            File.WriteAllText(prefs,content.Replace(old,Ids[choice]),new UTF8Encoding(false));
        }
        using(var rem=Resource("remove"))using(var output=File.Create(Path.Combine(stage,Helper)))rem.CopyTo(output);
        UnpackResource("link",Path.Combine(stage,@"app\StormLink.exe"));
        File.WriteAllText(Path.Combine(stage,Tag),Stamp);
        File.WriteAllText(Path.Combine(stage,VersionTag),Identity.Version);
        return stock;
    }
    internal string Args {get{return "--no-remote --new-instance --profile \""+At("profile")+"\" about:newtab";}}
    internal string Exe {get{return At(@"app\blade.exe");}}
    internal void Launch(){
        if(Testing)throw new InvalidOperationException();
        using(Process process=Process.Start(new ProcessStartInfo(Exe,Args){WorkingDirectory=At("app"),UseShellExecute=true})){}
    }
    string Shortcut(bool desk){
        string dir=Testing?At(desk?"mock-desktop":"mock-menu"):Environment.GetFolderPath(desk?Environment.SpecialFolder.DesktopDirectory:Environment.SpecialFolder.Programs);
        if(String.IsNullOrEmpty(dir))throw new IOException("Папка ярлыков недоступна.");return Path.Combine(dir,Name+".lnk");
    }
    void Link(bool desk,bool create){
        string path=Shortcut(desk);if(!create&&!File.Exists(path))return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(Testing){
            if(create)File.WriteAllText(path,Exe);else if(File.ReadAllText(path)==Exe)File.Delete(path);
            return;
        }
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
            key.SetValue("DisplayName",Name);key.SetValue("InstallLocation",Root);key.SetValue("DisplayVersion",Identity.Version);
            key.SetValue("Publisher","Blade Creations");key.SetValue("DisplayIcon",Exe+",0");key.SetValue("EstimatedSize",(int)(Identity.Size/1024),RegistryValueKind.DWord);
            key.SetValue("NoModify",1);key.SetValue("NoRepair",1);key.SetValue("UninstallString","\""+At(Helper)+"\"");
        }
    }
    void CommitRegistration(){
        if(Testing)return;
        bool registered=Registered!=null;
        bool addBrowser=!BrowserRegistration.Check(Registry.CurrentUser,Root);
        if(addBrowser)BrowserRegistration.Add(Registry.CurrentUser,Root);
        try{
            // Updating an existing installation only needs one final registry write.
            if(registered){
                using(var key=Registry.CurrentUser.OpenSubKey(Key,true)){
                    if(key==null||!Same(key.GetValue("InstallLocation") as string,Root))throw new IOException("Регистрация Storm изменилась.");
                    key.SetValue("DisplayVersion",Identity.Version);
                }
            }else{
                try{Register();}catch{Registry.CurrentUser.DeleteSubKey(Key,false);throw;}
            }
        }catch{if(addBrowser)BrowserRegistration.Remove(Registry.CurrentUser,Root);throw;}
    }
    static void Move(string from,string to,bool dir){
        if(dir)Directory.Move(from,to);else File.Move(from,to);
    }
    static void EnsureParent(string path,Stack<Action> undo){
        string parent=Path.GetDirectoryName(path);
        if(ExistsSafe(parent))return;
        EnsureParent(parent,undo);
        Directory.CreateDirectory(parent);
        undo.Push(()=>Directory.Delete(parent,false));
    }
    void Switch(string name,string stage,string backup,Stack<Action> undo){
        string dst=At(name),src=Path.Combine(stage,name);
        bool dir=name=="app"||name=="profile";
        if(ExistsSafe(dst)){
            if(name=="profile"||name==Tag||!Directory.Exists(backup))throw new IOException("Папка установки изменилась.");
            string saved=Path.Combine(backup,name);
            Directory.CreateDirectory(Path.GetDirectoryName(saved));
            Move(dst,saved,dir);
            undo.Push(()=>Move(saved,dst,dir));
        }else EnsureParent(dst,undo);
        Move(src,dst,dir);
        // Reverse the second move before restoring the original (including overwritten chrome files).
        undo.Push(()=>Move(dst,src,dir));
    }
    FileStream LockProfile(){
        string path=At(@"profile\parent.lock");
        bool exists=ExistsSafe(path);
        try{
            return new FileStream(path,exists?FileMode.Open:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,
                exists?FileOptions.None:FileOptions.DeleteOnClose);
        }catch(IOException){throw new IOException("Сначала закройте окна Blade Storm и повторите попытку.");}
    }
    internal string Install(int choice,bool desktop,bool menu){
        if(choice<0||choice>=Ids.Length)throw new ArgumentOutOfRangeException("choice");
        return Deploy(false,choice,desktop,menu);
    }
    internal string Update(){return Deploy(true,0,false,false);}
    string Deploy(bool update,int choice,bool desktop,bool menu){
        CheckRoot();
        if(update!=IsUpgrade)throw new IOException("Папка установки изменилась. Откройте мастер заново.");
        if(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace<Identity.Size+33554432)throw new IOException("Недостаточно места на диске установки.");
        bool keep=Owned;
        string id=Guid.NewGuid().ToString("N").Substring(0,10);
        string stage=At(".s-"+id), backup=At("Storm-backup-"+id);
        if(ExistsSafe(stage)||ExistsSafe(backup))throw new IOException("Повторите установку.");
        Directory.CreateDirectory(stage);
        bool cleanup=true,backupCreated=false;
        var undo=new Stack<Action>();
        try{
            var stock=Expand(stage,keep,choice);
            change(96,update?"Обновляем Storm":"Завершаем установку");
            cancel.ThrowIfCancellationRequested();
            CheckRoot(stage);
            if(Owned!=keep||IsUpgrade!=update)throw new IOException("Папка изменилась. Повторите установку.");
            using(var profileLock=keep?LockProfile():null){
                try{
                    if(keep){Directory.CreateDirectory(backup);backupCreated=true;}
                    Switch("app",stage,backup,undo);
                    Switch(Helper,stage,backup,undo);
                    if(keep){
                        foreach(string entry in stock){
                            cancel.ThrowIfCancellationRequested();
                            Switch(entry,stage,backup,undo);
                        }
                    }else{
                        Switch("profile",stage,backup,undo);
                        Switch(Tag,stage,backup,undo);
                    }
                    Switch(VersionTag,stage,backup,undo);
                    change(97,"Проверяем установку");
                    cancel.ThrowIfCancellationRequested();
                    CommitRegistration();
                }catch{
                    while(undo.Count>0){try{undo.Pop()();}catch{cleanup=false;}}
                    if(!cleanup)throw new IOException("Не удалось завершить откат. Сохраните папки .s-"+id+" и Storm-backup-"+id+" для восстановления.");
                    if(backupCreated)TryClean(backup);
                    throw;
                }
            }
        }finally{if(cleanup)TryClean(stage);}
        if(!update){
            try{Link(true,desktop);Link(false,menu);}catch(Exception){return "Не все ярлыки удалось создать. Браузер установлен.";}
        }
        return keep?"Профиль сохранён. Резервная копия: "+Path.GetFileName(backup):"Стартовые обои: «"+Titles[choice]+"».";
    }
    static void TryClean(string path){try{Clean(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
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
