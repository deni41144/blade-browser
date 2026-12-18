using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using System.Security.Cryptography;

// Exercise the compiled repair package on an isolated, pristine 158.0.1 fixture.
class VerifyFix {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Expect(bool ok,string message){if(!ok)throw new Exception(message);}
    static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f));}
    static string Get(RegistryKey hive,string path,string name){using(var k=hive.OpenSubKey(path))return k==null?null:k.GetValue(name) as string;}
    static void Main(string[] args){
        string exe=Path.GetFullPath(args[0]),root=Path.GetFullPath(args[1]);
        string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
        Expect(root.StartsWith(temp+"\\",StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(root)=="S","TEMP fixture only");
        Assembly lib=Assembly.LoadFile(exe);Type pkg=lib.GetType("Package");
        object obj=Activator.CreateInstance(pkg,Private,null,new object[]{root,null,CancellationToken.None,true},null);
        string key=@"Software\BladeStormTest-"+Guid.NewGuid().ToString("N");
        string folder=Path.Combine(root,@"profile\chrome\JS"),lockFile=Path.Combine(root,@"profile\parent.lock"),prefs=Path.Combine(root,@"profile\prefs.js");
        string clock=Path.Combine(folder,"BladeHeroClock.uc.js"),menu=Path.Combine(folder,"BladeMenuPopup.uc.js");
        string before=Hash(clock),settings=Hash(prefs),prevMenu=Hash(menu);
        string link=Path.Combine(root,@"app\StormLink.exe");
        Expect(!File.Exists(link)&&!File.Exists(lockFile),"fixture already used");
        try{using(var hive=Registry.CurrentUser.CreateSubKey(key)){
            Action repair=()=>pkg.GetMethod("Repair",Private).Invoke(obj,new object[]{hive});
            Action fail=()=>{try{repair();throw new Exception("missing refusal");}catch(TargetInvocationException e){Expect(e.InnerException is IOException,"unexpected failure: "+e.InnerException);}};
            using(var l=File.Open(lockFile,FileMode.CreateNew,FileAccess.Write,FileShare.None))fail();File.Delete(lockFile);
            byte[] original=File.ReadAllBytes(menu);File.AppendAllText(menu,"// custom");fail();File.WriteAllBytes(menu,original);
            const string Apps=@"Software\RegisteredApplications",Client=@"Software\Clients\StartMenuInternet\BladeStorm";
            using(var k=hive.CreateSubKey(Apps))k.SetValue("Blade Storm","foreign");fail();
            Expect(Get(hive,Apps,"Blade Storm")=="foreign"&&Hash(clock)==before,"foreign application overwritten");
            using(var k=hive.OpenSubKey(Apps,true)){k.DeleteValue("Blade Storm");k.SetValue("Blade Browser","classic");}
            // Fail after multiple replacements and verify rollback.
            using(var l=File.Open(Path.Combine(root,"Remove Storm.exe"),FileMode.Open,FileAccess.Read,FileShare.Read))fail();
            Expect(Hash(clock)==before && Hash(menu)==prevMenu && !File.Exists(link),"rollback");
            Console.WriteLine("PASS locked, custom script, foreign registration, rollback");
            repair();string after=Hash(clock);Expect(after!=before && File.Exists(link),"no patch");
            int n=Directory.GetDirectories(root,"Storm-backup-*").Length;repair();
            Expect(Hash(clock)==after && Hash(prefs)==settings&&n==Directory.GetDirectories(root,"Storm-backup-*").Length,"idempotent repair");
            string caps=Get(hive,Apps,"Blade Storm");Expect(caps==Client+@"\Capabilities","candidate");
            foreach(string protocol in new[]{"http","https"})Expect(Get(hive,caps+@"\URLAssociations",protocol)=="BladeStorm.Url",protocol);
            foreach(string file in new[]{".htm",".html"})Expect(Get(hive,caps+@"\FileAssociations",file)=="BladeStorm.Html",file);
            foreach(string id in new[]{"Url","Html"})Expect(Get(hive,@"Software\Classes\BladeStorm."+id+@"\shell\open\command","")=="\""+link+"\" --"+(id=="Url"?"web":"html")+" \"%1\"","open "+id);
            Expect(Get(hive,Apps,"Blade Browser")=="classic","classic changed");
            var remove=lib.GetType("BrowserRegistration").GetMethod("Remove",BindingFlags.Static|BindingFlags.NonPublic);
            remove.Invoke(null,new object[]{hive,root+"X"});Expect(Get(hive,Apps,"Blade Storm")==caps,"foreign remove");
            remove.Invoke(null,new object[]{hive,root});Expect(Get(hive,Apps,"Blade Storm")==null&&Get(hive,Apps,"Blade Browser")=="classic","unregister");
            Console.WriteLine("PASS Windows candidate, http/s + HTML, idempotence, prefs, unregister; controlled HKCU fixture only");
        }}finally{Registry.CurrentUser.DeleteSubKeyTree(key,false);}
    }
}
