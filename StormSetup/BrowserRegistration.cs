using System;
using System.IO;
using Microsoft.Win32;
using System.Runtime.InteropServices;

// A candidate, never a default: no UserChoice or extension defaults are written.
internal static class BrowserRegistration {
    const string Name="Blade Storm",Client=@"Software\Clients\StartMenuInternet\BladeStorm";
    const string Apps=@"Software\RegisteredApplications",Capabilities=Client+@"\Capabilities";
    const string Url="BladeStorm.Url",Html="BladeStorm.Html",Classes=@"Software\Classes\";
    const string Owner="BladeStormRoot";
    static readonly string[] Roots={Client,Classes+Url,Classes+Html};
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId,uint flags,IntPtr a,IntPtr b);
    static void Notify(RegistryKey hive){if(hive==Registry.CurrentUser)SHChangeNotify(0x08000000,0,IntPtr.Zero,IntPtr.Zero);}
    static void Put(RegistryKey hive,string path,string key,string value){
        using(var k=hive.CreateSubKey(path))k.SetValue(key,value,RegistryValueKind.String);
    }
    static bool Same(object a,string b){return String.Equals(a as string,b,StringComparison.OrdinalIgnoreCase);}
    internal static bool Check(RegistryKey hive,string root){
        bool found=false;
        foreach(string path in Roots)using(var k=hive.OpenSubKey(path)){
            if(k==null)continue;
            if(!Same(k.GetValue(Owner),root))throw new IOException("Регистрация Storm занята другой установкой: "+path);
            found=true;
        }
        using(var apps=hive.OpenSubKey(Apps)){
            object entry=apps==null?null:apps.GetValue(Name);
            if(entry!=null&&(!Same(entry,Capabilities)||!found))throw new IOException("В Windows уже есть другая запись Blade Storm.");
        }
        return found;
    }
    internal static void Add(RegistryKey hive,string root){
        string exe=Path.Combine(root,@"app\blade.exe"),link=Path.Combine(root,@"app\StormLink.exe");
        if(!File.Exists(exe)||!File.Exists(link))throw new IOException("Не найдены файлы запуска Storm.");
        bool existed=Check(hive,root);
        try{
            foreach(string path in Roots)Put(hive,path,Owner,root);
            string icon="\""+exe+"\",0";
            Put(hive,Client,"",Name); Put(hive,Client+@"\DefaultIcon","",icon);
            Put(hive,Client+@"\shell\open\command","","\""+exe+"\" --profile \""+Path.Combine(root,"profile")+"\" about:newtab");
            Put(hive,Capabilities,"ApplicationName",Name);
            Put(hive,Capabilities,"ApplicationIcon",icon);
            Put(hive,Capabilities,"ApplicationDescription","Blade Storm — браузер со своим профилем, обоями и темами.");
            Put(hive,Capabilities+@"\Startmenu","StartMenuInternet","BladeStorm");
            foreach(string scheme in new[]{"http","https"})Put(hive,Capabilities+@"\URLAssociations",scheme,Url);
            foreach(string ext in new[]{".htm",".html"})Put(hive,Capabilities+@"\FileAssociations",ext,Html);
            foreach(string id in new[]{Url,Html}){
                string path=Classes+id;
                Put(hive,path,"",id==Url?"Blade Storm URL":"Blade Storm HTML");
                if(id==Url)Put(hive,path,"URL Protocol","");
                Put(hive,path+@"\DefaultIcon","",icon);
                Put(hive,path+@"\Application","ApplicationName",Name);
                Put(hive,path+@"\Application","ApplicationIcon",icon);
                Put(hive,path+@"\shell\open\command","","\""+link+"\" "+(id==Url?"--web":"--html")+" \"%1\"");
            }
            Put(hive,Apps,Name,Capabilities);Notify(hive);
        }catch{if(!existed)Remove(hive,root);throw;}
    }
    internal static void Remove(RegistryKey hive,string root){
        bool ownClient;
        using(var c=hive.OpenSubKey(Client))ownClient=c!=null&&Same(c.GetValue(Owner),root);
        if(ownClient)using(var a=hive.OpenSubKey(Apps,true)){
            if(a!=null&&Same(a.GetValue(Name),Capabilities))a.DeleteValue(Name,false);
        }
        foreach(string path in Roots){
            bool own;
            using(var k=hive.OpenSubKey(path))own=k!=null&&Same(k.GetValue(Owner),root);
            if(own)hive.DeleteSubKeyTree(path,false);
        }
        Notify(hive);
    }
}
