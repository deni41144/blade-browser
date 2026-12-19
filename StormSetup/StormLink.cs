using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;
[assembly: AssemblyTitle("Blade Storm")]
[assembly: AssemblyProduct("Blade Storm")]
[assembly: AssemblyCompany("Blade Creations")]
[assembly: AssemblyFileVersion("158.0.3.0")]

// Only addresses and local web documents cross the shell boundary. Firefox
// expects -osint as its first flag and won't combine it with --profile.
internal static class StormLink {
    internal static string Target(string[] args) {
        if(args.Length!=2 || string.IsNullOrWhiteSpace(args[1])) return null;
        string input=args[1];
        if(input.Length>30000 || input.IndexOf('"')>=0 || Array.Exists(input.ToCharArray(),char.IsControl)) return null;
        if(args[0]=="--web") {
            Uri url;
            if(!Uri.TryCreate(input,UriKind.Absolute,out url) || (url.Scheme!="https" && url.Scheme!="http") || url.Host.Length==0) return null;
            return url.AbsoluteUri;
        }
        if(args[0]!="--html" || input.Length<4 || input[1]!=':' || input[2]!='\\' || !File.Exists(input)) return null;
        string ext=Path.GetExtension(input).ToLowerInvariant();
        if(ext!=".html" && ext!=".htm") return null;
        return new Uri(Path.GetFullPath(input)).AbsoluteUri;
    }
    [STAThread] static int Main(string[] args) {
        try {
            string app=AppDomain.CurrentDomain.BaseDirectory;
            string root=Directory.GetParent(app.TrimEnd('\\')).FullName;
            string profile=Path.Combine(root,"profile"),exe=Path.Combine(app,"blade.exe");
            if(!File.Exists(exe)||!Directory.Exists(profile)||File.ReadAllText(Path.Combine(root,".storm-install"))!="Blade Storm 158.0 / 5e71b998-1744-4d26-b332-d95c9b378703")return 3;
            if(args.Length==1 && args[0]=="--defaults"){
                using(var settings=Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=Blade%20Storm"){UseShellExecute=true}))return 0;
            }
            string target=Target(args);if(target==null)return 2;
            string cmd="--profile \""+profile+"\" -url \""+target+"\"";
            using(var child=Process.Start(new ProcessStartInfo(exe,cmd){WorkingDirectory=app,UseShellExecute=false}))return child==null?4:0;
        }catch(Exception ex){MessageBox.Show(ex.Message,"Blade Storm",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
    }
}
