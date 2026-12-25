using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

internal sealed partial class Package {
    const string Chrome="profile/chrome", ChromeVersion=Chrome+"/VERSION";
    const string BuildModule=Chrome+"/JS/BladeUpdateBuild.sys.mjs";
    const string BaseTag=".storm-base", RollbackTag=".storm-rollback", IndexTag=".storm-index";
    const long ZipLimit=1L<<30, ExpandedLimit=2L<<30;
    const int MaxEntries=8192;
    static readonly char[] InvalidName=Path.GetInvalidFileNameChars();
    static readonly Encoding Utf8=new UTF8Encoding(false,true);
    internal string LastBackup {get;private set;}
    internal bool RecoveryRequired {get;private set;}

    static bool UnsafePart(string part){
        if(part.Length==0 || part.IndexOfAny(InvalidName)>=0 || part.EndsWith(".") || part.EndsWith(" "))return true;
        string stem=part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL"||stem=="CONIN$"||stem=="CONOUT$"||
            (stem.Length==4 && (stem.StartsWith("COM")||stem.StartsWith("LPT")) && "0123456789¹²³".IndexOf(stem[3])>=0);
    }
    internal static string Absolute(string path){
        if(String.IsNullOrEmpty(path)||path.Length<4||path[1]!=':'||path[2]!='\\'||
           !Same(path,Path.GetFullPath(path))||path.Substring(3).Split('\\').Any(UnsafePart))
            throw new IOException("Укажите абсолютный локальный путь без ссылок.");
        var parents=new Stack<string>();
        for(var f=new DirectoryInfo(path);f!=null;f=f.Parent)parents.Push(f.FullName);
        foreach(string parent in parents)SafeDirectory(parent);
        return path;
    }
    static bool Hex(string value){
        return value!=null && value.Length==64 && value.All(c=>(c>='0'&&c<='9')||(c>='a'&&c<='f')||(c>='A'&&c<='F'));
    }
    static string Small(string root,string name){
        string file=Path.Combine(root,name);
        SafeDirectory(file);
        if(new FileInfo(file).Length>256)throw new IOException("Неверный маркер Storm: "+name);
        return File.ReadAllText(file,Utf8).TrimEnd('\r','\n');
    }
    static Version ParseVersion(string value){
        Version result;
        if(value==null || value.Split('.').Any(x=>x.Length>9) || !Version.TryParse(value,out result) ||
           result.Build<0 || result.Revision>=0 || result.ToString()!=value)throw new IOException("Неверная версия Storm.");
        return result;
    }
    static int ReadBuild(string root){
        const string prefix="export const STORM_BUILD = ";
        string s=Small(root,BuildModule);
        int n;
        if(!s.StartsWith(prefix,StringComparison.Ordinal)||!s.EndsWith(";",StringComparison.Ordinal)||
           !Int32.TryParse(s.Substring(prefix.Length,s.Length-prefix.Length-1),NumberStyles.None,CultureInfo.InvariantCulture,out n)||
           n<=0||s!=prefix+n+";")throw new IOException("Неверный номер сборки Storm.");
        return n;
    }
    static string InstalledVersion(string root){
        string version=Small(root,ChromeVersion);
        CheckVersion(version);
        bool tag=ExistsSafe(Path.Combine(root,VersionTag));
        if(tag && Small(root,VersionTag)!=version)throw new IOException("Версии Storm и оформления не совпадают.");
        bool hasBase=ExistsSafe(Path.Combine(root,BaseTag));
        if(hasBase||ParseVersion(version)>new Version(158,0,5)){
            if(!tag||(hasBase&&!Hex(Small(root,BaseTag))))throw new IOException("Неверная база Storm.");
            ReadBuild(root);
        }
        return version;
    }
    internal void CheckTarget(){
        CheckRoot();
        if(!IsUpgrade)throw new IOException("Не найдена установленная копия Blade Storm.");
    }
    void CheckSpace(long bytes){
        if(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace<bytes+33554432)throw new IOException("Недостаточно места на диске установки.");
    }
    string NewStage(out string backup){
        string id=Guid.NewGuid().ToString("N").Substring(0,10), stage=At(".s-"+id);
        backup=At("Storm-backup-"+id);
        if(ExistsSafe(stage)||ExistsSafe(backup))throw new IOException("Повторите установку.");
        Directory.CreateDirectory(stage);
        return stage;
    }
    List<string> ExpandChrome(string stage,string archive,string sha,string version,int oldBuild){
        var stock=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using(var input=new FileStream(Absolute(archive),FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(!Hex(sha)||input.Length>ZipLimit||!Same(Digest(input),sha))throw new InvalidDataException("Не совпадает SHA-256 архива Storm.");
            input.Position=0;
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                if(zip.Entries.Count>MaxEntries)throw new InvalidDataException("Слишком много файлов в архиве.");
                long total=0;
                foreach(var e in zip.Entries){
                    string name=e.FullName;
                    if(!IsStock(name)||name.Contains("~")||!stock.Add(name)||Target(stage,name).Length>254||
                       (e.ExternalAttributes&0x400)!=0||((e.ExternalAttributes>>16)&0xf000)==0xa000||
                       e.Length<0||e.Length>ExpandedLimit-total)throw new InvalidDataException("Недопустимая запись в архиве Storm.");
                    total+=e.Length;
                }
                foreach(string key in new[]{ChromeVersion,BuildModule,Chrome+"/userChrome.css",Chrome+"/userContent.css"})
                    if(zip.GetEntry(key)==null)throw new InvalidDataException("Неполный архив Storm: "+key);
                CheckSpace(total);
                var data=new byte[131072];
                foreach(var e in zip.Entries){
                    var dst=Target(stage,e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    using(var source=e.Open())using(var file=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        int count;
                        while((count=source.Read(data,0,data.Length))>0){
                            cancel.ThrowIfCancellationRequested();
                            if(count>e.Length-file.Position)throw new InvalidDataException("Превышен размер файла.");
                            file.Write(data,0,count);
                        }
                        if(file.Length!=e.Length)throw new InvalidDataException("Неполный файл: "+e.Name);
                    }
                }
            }
        }
        if(Small(stage,ChromeVersion)!=version||ReadBuild(stage)<=oldBuild)throw new InvalidDataException("Версия архива Storm не подходит.");
        File.WriteAllText(Path.Combine(stage,VersionTag),version,Encoding.ASCII);
        return stock.ToList();
    }
    internal void ChromeUpdate(string archive,string sha,string version){
        CheckTarget();
        string from=InstalledVersion(Root);
        if(!ExistsSafe(At(BaseTag))||Small(Root,BaseTag)!=Identity.Engine||ParseVersion(version)<=ParseVersion(from))
            throw new IOException("Нет подходящего обновления Storm.");
        int oldBuild=ReadBuild(Root);
        if(oldBuild<Identity.Build)throw new IOException("Неверная исходная сборка Storm.");
        string backup,stage=NewStage(out backup);
        try{
            var stock=ExpandChrome(stage,archive,sha,version,oldBuild);
            Commit(stage,backup,stock,false,true,false,from,version);
        }finally{if(!RecoveryRequired)TryClean(stage);}
    }

    // Only stock files go into the backup. Move additions back, including entire
    // private subdirectories, without copying their contents or traversing links.
    void Carry(string saved,string rel,HashSet<string> stock,Stack<Action> undo){
        foreach(string item in Directory.EnumerateFileSystemEntries(Path.Combine(saved,rel))){
            cancel.ThrowIfCancellationRequested();
            SafeDirectory(item);
            string name=rel+"/"+Path.GetFileName(item), dst=At(name);
            bool dir=Directory.Exists(item);
            if(stock.Contains(name)){
                if(dir)throw new IOException("На месте файла Storm обнаружена папка: "+name);
                continue;
            }
            if(dir && (ExistsSafe(dst)||stock.Any(n=>n.StartsWith(name+"/",StringComparison.OrdinalIgnoreCase)))){
                Carry(saved,name,stock,undo);
            }else{
                EnsureParent(dst,undo);
                Move(item,dst,dir);
                undo.Push(()=>Move(dst,item,dir));
            }
        }
    }
    static string BackupDigest(string folder){
        CheckTree(folder);
        using(var data=new MemoryStream()){
            using(var writer=new BinaryWriter(data,Utf8,true)){
                int count=0;
                foreach(string path in Directory.EnumerateFileSystemEntries(folder,"*",SearchOption.AllDirectories).OrderBy(s=>s,StringComparer.Ordinal)){
                    if(++count>65536)throw new IOException("Слишком много файлов в резервной копии.");
                    writer.Write(path.Substring(folder.Length+1));
                    writer.Write(Directory.Exists(path)?"/":FileDigest(path));
                }
            }
            data.Position=0;
            return Digest(data);
        }
    }
    void Seal(string backup,string stage,bool full,string from,string version,List<string> stock,Stack<Action> undo){
        string name=Path.GetFileName(backup);
        if(!full)File.Copy(At(BaseTag),Path.Combine(backup,BaseTag));
        using(var file=new FileStream(Path.Combine(backup,IndexTag),FileMode.CreateNew,FileAccess.Write))
        using(var index=new StreamWriter(file,Utf8)){
            foreach(string line in new[]{Stamp,Root,name,full?"full":"chrome",from,version,ReadBuild(Root).ToString(CultureInfo.InvariantCulture)})index.WriteLine(line);
            foreach(string entry in stock){
                // A new stock file must disappear on rollback, unless subsequently modified.
                string introduced=File.Exists(Path.Combine(backup,entry))?"-":FileDigest(At(entry));
                index.WriteLine(introduced+"\t"+entry);
            }
        }
        string seal=name+":"+BackupDigest(backup);
        File.WriteAllText(Path.Combine(stage,RollbackTag),seal,Encoding.ASCII);
        Switch(RollbackTag,stage,backup,undo);
    }
    internal void Rollback(string backup){
        CheckTarget();
        string name=Path.GetFileName(Absolute(backup));
        if(!Same(Path.GetDirectoryName(backup),Root)||!name.StartsWith("Storm-backup-",StringComparison.Ordinal)||
           name.Length!=23||name.Substring(13).Any(c=>!Uri.IsHexDigit(c)))throw new IOException("Чужая папка резервной копии.");
        string from=InstalledVersion(Root), seal=Small(Root,RollbackTag);
        if(!seal.StartsWith(name+":",StringComparison.Ordinal)||seal!=name+":"+BackupDigest(backup))throw new IOException("Копия повреждена или устарела.");
        string index=Path.Combine(backup,IndexTag);
        if(new FileInfo(index).Length>4*1024*1024)throw new IOException("Неверная опись копии.");
        var lines=File.ReadAllLines(index,Utf8);
        if(lines.Length<8||lines.Length>MaxEntries+7||lines[0]!=Stamp||!Same(lines[1],Root)||lines[2]!=name||
           (lines[3]!="full"&&lines[3]!="chrome")||lines[5]!=from||lines[6]!=ReadBuild(Root).ToString(CultureInfo.InvariantCulture))
            throw new IOException("Резервная копия не соответствует установленной версии.");
        string version=InstalledVersion(backup);
        bool full=lines[3]=="full";
        if(version!=lines[4]||ParseVersion(version)>ParseVersion(from)||
           (full && (FileDigest(Path.Combine(backup,"app/blade.exe"))!=EngineHash||!File.Exists(Path.Combine(backup,Helper)))))
            throw new IOException("Неверная версия резервной копии.");
        var stock=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in lines.Skip(7)){
            string[] parts=line.Split('\t');
            if(parts.Length!=2||!IsStock(parts[1])||!stock.Add(parts[1]))throw new IOException("Неверная опись файлов.");
            string oldFile=Target(backup,parts[1]), current=Target(Root,parts[1]);
            if(parts[0]=="-"){
                if(!File.Exists(oldFile))throw new IOException("Файл отсутствует в копии.");
            }else if(!Hex(parts[0])||ExistsSafe(oldFile)||(ExistsSafe(current)&&FileDigest(current)!=parts[0]))
                throw new IOException("Новый файл изменён после обновления: "+parts[1]);
        }
        if(!stock.Contains(ChromeVersion))throw new IOException("Нет версии в описи файлов.");
        string unused,stage=NewStage(out unused);
        try{
            Commit(backup,stage,stock.ToList(),full,true,true,from,version);
            TryClean(backup);
        }finally{if(!RecoveryRequired)TryClean(stage);}
    }
    // The profile lock spans every rename and the registry commit. The incoming
    // tree and quarantine are always children of Root, hence on the same volume.
    void Commit(string incoming,string saved,List<string> stock,bool full,bool update,bool rollback,string from,string version){
        bool keep=from!=null;
        change(96,rollback?"Восстанавливаем Storm":update?"Обновляем Storm":"Завершаем установку");
        cancel.ThrowIfCancellationRequested();
        CheckRoot(incoming);
        if(Owned!=keep||IsUpgrade!=update||(keep&&InstalledVersion(Root)!=from))throw new IOException("Папка изменилась. Повторите установку.");
        CheckTree(incoming);
        using(var profileLock=keep?LockProfile():null){
            var undo=new Stack<Action>();
            bool created=false;
            try{
                if(keep&&!rollback){
                    if(ExistsSafe(saved))throw new IOException("Папка копии занята.");
                    Directory.CreateDirectory(saved);created=true;
                }
                if(full){
                    Switch("app",incoming,saved,undo);
                    Switch(Helper,incoming,saved,undo);
                    Switch(BaseTag,incoming,saved,undo);
                }
                if(keep){
                    Switch(Chrome,incoming,saved,undo);
                    var managed=new HashSet<string>(stock,StringComparer.OrdinalIgnoreCase);
                    Carry(saved,Chrome,managed,undo);
                    // Never delete or seal a private file that appeared during the rename.
                    string previous=Path.Combine(saved,Chrome);
                    CheckTree(previous);
                    foreach(string file in Directory.EnumerateFiles(previous,"*",SearchOption.AllDirectories))
                        if(!managed.Contains(file.Substring(saved.Length+1).Replace('\\','/')))
                            throw new IOException("Состав папки оформления изменился.");
                    Switch(RollbackTag,incoming,saved,undo);
                }else{
                    Switch("profile",incoming,saved,undo);
                    Switch(Tag,incoming,saved,undo);
                }
                Switch(VersionTag,incoming,saved,undo);
                if(!Owned||InstalledVersion(Root)!=version||FileDigest(Exe)!=EngineHash||!File.Exists(At(Helper)))
                    throw new IOException("Не удалось подтвердить установку.");
                if(update&&!rollback)Seal(saved,incoming,full,from,version,stock,undo);
                change(97,"Проверяем установку");
                cancel.ThrowIfCancellationRequested();
                if(full)CommitRegistration(version);
                LastBackup=rollback?incoming:created?saved:null;
            }catch{
                while(undo.Count>0){try{undo.Pop()();}catch{RecoveryRequired=true;}}
                if(RecoveryRequired)throw new IOException("Откат не завершён. Для восстановления сохраните обе папки: "+incoming+" и "+saved);
                if(created)TryClean(saved);
                throw;
            }
        }
    }

    static string Json(string text){
        if(text==null)return "null";
        var result=new StringBuilder("\"");
        foreach(char c in text){
            if(c<' '||c=='"'||c=='\\'||Char.IsSurrogate(c))result.Append("\\u").Append(((int)c).ToString("x4"));
            else result.Append(c);
        }
        return result.Append('"').ToString();
    }
    void LogExit(string mode,string version,int code,string error,bool restarted){
        try{
            CheckFolder(Root);
            if(!Owned)return;
            SafeDirectory(At("profile"));
            string path=At("profile/storm-update.jsonl");
            ExistsSafe(path);
            string line="{\"time\":"+Json(DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture))+",\"phase\":\"exit\",\"mode\":"+Json(mode)+
                ",\"version\":"+Json(version)+",\"exitCode\":"+code+",\"error\":"+Json(error)+",\"backup\":"+Json(LastBackup)+
                ",\"restarted\":"+(restarted?"true":"false")+"}\n";
            File.AppendAllText(path,line,Utf8);
        }catch(Exception e){Console.Error.WriteLine("Storm log: "+e.Message);}
    }
    bool BrowserExited(int pid){
        if(Testing||pid<=0)return true;
        try{
            using(var process=Process.GetProcessById(pid)){
                try{
                    if(process.HasExited)return true;
                    using(var module=process.MainModule)if(!Same(module.FileName,Exe))throw new IOException("Указан другой процесс.");
                    return process.WaitForExit(120000);
                }catch(System.ComponentModel.Win32Exception){if(process.HasExited)return true;throw;}
            }
        }catch(ArgumentException){return true;}catch(InvalidOperationException){return true;}
    }
    internal static int Command(string[] args,bool gate){
        const int invalid=4;
        string mode=args[0],source=null,root=null,sha=null,version=null;
        bool chrome=mode=="--chrome-update", rollback=mode=="--rollback",testing=false;
#if UNINSTALL
        if(!chrome)return invalid;
#else
        if(mode!="--self-update"&&!rollback)return invalid;
#endif
        int pos=1,pid=-1;
        if(chrome||rollback){if(pos==args.Length||args[pos].StartsWith("--",StringComparison.Ordinal))return invalid;source=args[pos++];}
        var seen=new HashSet<string>();
        while(pos<args.Length){
            string arg=args[pos++];
            if(!seen.Add(arg))return invalid;
            if(arg=="--testing"){testing=true;continue;}
            if(arg=="--quiet")continue;
            if(pos==args.Length||args[pos].StartsWith("--",StringComparison.Ordinal))return invalid;
            string value=args[pos++];
            if(arg=="--root")root=value;
            else if(arg=="--wait-pid"&&!rollback){if(!Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out pid))return invalid;}
            else if(chrome&&arg=="--sha256")sha=value;
            else if(chrome&&arg=="--version")version=value;
            else return invalid;
        }
        if(chrome&&(root==null||sha==null||version==null))return invalid;
        if(testing&&!chrome&&!rollback&&pid<0)pid=0;
        if(!rollback && (pid<0||(!testing&&pid==0)))return invalid;
        if(!chrome&&!rollback)version=Identity.Version;
        Package pkg=null;
        int code=0;
        bool restart=false,restarted=false;
        string error=null;
        try{
            if(root==null&&rollback)root=Path.GetDirectoryName(Absolute(source));
            if(root==null&&!testing)root=Registered;
            root=Absolute(root);
            if(testing&&!root.StartsWith(Path.GetTempPath().TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))return invalid;
            if(!testing){
                string registered=Registered;
                if(registered!=null&&!Same(registered,root))return invalid;
            }
            if(chrome&&!Same(Assembly.GetExecutingAssembly().Location,Path.Combine(root,Helper)))return invalid;
            pkg=new Package(root,(n,msg)=>{},CancellationToken.None,testing);
            if(!gate){code=2;throw new IOException("Уже идёт установка Storm.");}
            if(!pkg.IsUpgrade){code=invalid;throw new IOException("Не найдена установка Storm.");}
            if(!pkg.BrowserExited(pid)){code=3;throw new TimeoutException("Браузер не закрылся за 120 секунд.");}
            pkg.CheckTarget();
            restart=!testing;
            if(chrome)pkg.ChromeUpdate(source,sha,version);
            else if(rollback){pkg.Rollback(source);version=InstalledVersion(root);}
            else pkg.Update();
        }catch(Exception e){
            if(code==0)code=1;
            error=e.Message;
        }
        if(restart&&!pkg.RecoveryRequired){
            try{pkg.Launch();restarted=true;}
            catch(Exception e){if(code==0)code=5;error=(error==null?"":error+" ")+"Не удалось запустить Storm: "+e.Message;}
        }
        if(pkg!=null)pkg.LogExit(mode.Substring(2),version,code,error,restarted);
        if(error!=null)Console.Error.WriteLine(error);
        return code;
    }
}
