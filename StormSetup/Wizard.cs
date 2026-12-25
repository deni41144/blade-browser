using System;
using System.Reflection;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
[assembly: AssemblyTitle("Blade Storm")]
[assembly: AssemblyProduct("Blade Storm")]
[assembly: AssemblyCompany("Blade Creations")]
[assembly: AssemblyVersion("158.0.6.0")]
[assembly: AssemblyFileVersion("158.0.6.0")]

internal sealed class Wizard {
    internal readonly Window win;
    readonly Button[] cards = new Button[6];
    readonly CancellationTokenSource source=new CancellationTokenSource();
    internal readonly bool remove;
    readonly bool previewOnly;

    int chosen;
    bool upgrade,running,finished,finishing,stop;
    string root;
    T Get<T>(string id) where T:FrameworkElement {return (T)win.FindName(id);}
    void Text(string id,string value){Get<TextBlock>(id).Text=value;}
    void Show(string id,bool visible){Get<FrameworkElement>(id).Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
    static BitmapImage ImageFrom(string id){
        using(var s=Package.Resource(id)){
            var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=s;b.EndInit();b.Freeze();return b;
        }
    }
    static SolidColorBrush ColorOf(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
    internal void Scene(int id){
        chosen=id;
        var tint=ColorOf(Package.Colors[id]);win.Resources["Tint"]=tint;
        Get<Image>("Hero").Source=ImageFrom("hero"+id);
        Text("SceneName",Package.Titles[id]);Text("SceneNote",Package.Notes[id]);Text("Current",Package.Titles[id]);
        Text("Index","0"+(id+1)+"   /   06");
        for(int i=0;i<cards.Length;i++){
            cards[i].BorderBrush=i==id?tint:Brushes.Transparent;
            cards[i].Opacity=i==id?1:.74;
            System.Windows.Automation.AutomationProperties.SetName(cards[i],Package.Titles[i]+(i==id?", выбрано":""));
        }
    }
    internal void SetFolder(string path){
        root=path;var f=Get<TextBox>("Folder");f.Text=path;f.ToolTip=path;f.CaretIndex=f.Text.Length;f.ScrollToEnd();
        bool keep=false;upgrade=false;Text("Alert","");
        if(!previewOnly)try{
            var package=new Package(path,null,CancellationToken.None);
            upgrade=package.IsUpgrade;
            keep=upgrade || (package.Owned && package.HasProfile);
        }catch(Exception error){Text("Alert",error.Message);}
        Show("Scenes",!keep);Show("Existing",keep);Show("Shortcuts",!upgrade);
        Text("Headline",upgrade?"Обновить Storm?":"Blade Storm");
        Text("Intro",upgrade?"Закройте Storm. Обновим браузер и встроенное оформление до "+Identity.Version+". Ярлыки останутся прежними.":"Установка для текущего пользователя. У Storm будет отдельный профиль с закладками и настройками.");
        Text("ActionText",upgrade?"Обновить":"Установить");
        Text("Space","Нужно свободного места: "+((Identity.Size+33554432+1048575)/1048576)+" МБ");
    }
    void Drag(object sender,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left && e.LeftButton==MouseButtonState.Pressed)win.DragMove();}
    internal Wizard(bool uninstall,bool preview){
        remove=uninstall;previewOnly=preview;
        using(var r=Package.Resource("view"))win=(Window)XamlReader.Load(r);
        win.Icon=ImageFrom("mark");win.Title=remove?"Удаление Blade Storm":"Установка Blade Storm";
        if(!preview){double scale=Math.Min(1,Math.Min((SystemParameters.WorkArea.Width-16)/1000,(SystemParameters.WorkArea.Height-16)/652));win.Width=1000*scale;win.Height=652*scale;}
        var host=Get<Panel>("Thumbs");
        for(int k=0;k<6;k++){
            int n=k;var pic=new ImageBrush(ImageFrom("thumb"+k)){Stretch=Stretch.UniformToFill};pic.Freeze();
            var c=new Button{ToolTip=Package.Titles[k],Padding=new Thickness(2),Margin=new Thickness(3,0,3,0),BorderThickness=new Thickness(2),HorizontalContentAlignment=HorizontalAlignment.Stretch};
            var thumb=new Border{Background=pic,CornerRadius=new CornerRadius(5),Width=62,Height=48};
            c.Content=thumb;c.Click+=delegate{Scene(n);};host.Children.Add(c);cards[k]=c;
        }
        Scene(0);SetFolder(preview?@"C:\Users\Denis\AppData\Local\Programs\Blade Storm":Package.DefaultPath);
        if(remove){root=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);Text("Headline","Удалить Storm?");Text("Intro","Удалим браузер и его ярлыки. Закладки, историю и настройки оставим в папке профиля.");Show("Options",false);Show("Status",true);Text("Percent","Профиль");Text("Stage",Path.Combine(root,"profile"));Text("ActionText","Удалить");}
        else if(!preview && Package.Registered!=null)Get<Button>("Change").IsEnabled=false;
        if(!preview)Get<Button>("Change").Click+=delegate{
            using(var picker=new Forms.FolderBrowserDialog{Description="Выберите папку. В ней будет создана отдельная папка Blade Storm.",ShowNewFolderButton=true}){
                if(picker.ShowDialog()==Forms.DialogResult.OK)try{var folder=picker.SelectedPath;SetFolder(new Package(folder,null,CancellationToken.None).IsUpgrade||String.Equals(Path.GetFileName(folder),"Blade Storm",StringComparison.OrdinalIgnoreCase)?folder:Path.Combine(folder,"Blade Storm"));}catch(Exception ex){Text("Alert",ex.Message);}
            }
        };
        if(!preview)Get<Button>("Go").Click+=delegate{Run();};
        Get<FrameworkElement>("Bar").MouseLeftButtonDown+=Drag;Get<FrameworkElement>("Art").MouseLeftButtonDown+=Drag;
        Get<Button>("Min").Click+=delegate{win.WindowState=WindowState.Minimized;};Get<Button>("Close").Click+=delegate{win.Close();};
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;win.Close();}};
        win.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!running)return;e.Cancel=true;if(!finishing&&!remove){stop=true;source.Cancel();Text("Alert","Отменяем установку…");}};
        win.Closed+=delegate{source.Dispose();};

    }
    internal void Update(int value,string stage){
        Show("Options",false);Show("Status",true);Text("Headline",remove?"Удаление":upgrade?"Обновление":"Установка");Text("Intro",remove?"Сохраняем ваш профиль на этом компьютере.":"Можно свернуть окно. Мы сообщим, когда всё будет готово.");
        Text("Percent",value+"%");Get<Border>("Fill").Width=462*value/100.0;Text("Stage",stage);
        finishing=remove||value>=96;Show("Go",!finishing);Text("ActionText","Отменить");
    }
    internal void Done(string message){
        finished=true;Show("Options",false);Show("Status",true);Show("Go",true);Text("Alert","");
        Text("Headline",remove?"Storm удалён":"Всё готово");Text("Intro",remove?"Закладки, история и настройки остались на компьютере.":upgrade?"Storm обновлён. Ваши данные и настройки сохранены.":"Браузер установлен. Обои, плитки и звук можно менять в меню B на панели браузера.");
        Text("Percent","100%");Get<Border>("Fill").Width=462;Text("Stage",message);Text("ActionText",remove?"Закрыть":"Открыть Blade");

    }
    async void Run(){
        if(running){if(!finishing&&!remove){stop=true;source.Cancel();Text("Alert","Отменяем установку…");}return;}
        if(finished){try{if(!remove)new Package(root,null,CancellationToken.None).Launch();win.Close();}catch(Exception){Text("Alert","Не удалось запустить браузер. Проверьте папку установки.");}return;}
        bool desk=Get<CheckBox>("Desktop").IsChecked==true,menu=Get<CheckBox>("Menu").IsChecked==true;
        running=true;Text("Alert","");Update(0,"Подготовка…");
        try{
            var pkg=new Package(root,(n,msg)=>win.Dispatcher.Invoke(new Action(()=>Update(n,msg))),source.Token);
            string note=await Task.Run(()=>{if(remove){pkg.Remove();return "Ваши данные сохранены.";}return upgrade?pkg.Update():pkg.Install(chosen,desk,menu);});
            Done(note);
        }catch(OperationCanceledException){stop=true;}
        catch(Exception ex){
            stop=false;Show("Go",true);Show("Status",false);Show("Options",!remove);Text("Headline",remove?"Удаление":"Blade Storm");
            Text("Intro","Проверьте папку и попробуйте ещё раз.");Text("Alert",ex.Message);Text("ActionText","Повторить");
        }finally{running=false;if(stop&&!finished)win.Close();}
    }
    [STAThread] static int Main(string[] args){
        args=args??new string[0];
        bool created;
        bool testing=Array.IndexOf(args,"--testing")>=0;
        using(var gate=new Mutex(true,testing?@"Local\BladeStormInstallerTest158":@"Local\BladeStormInstaller158",out created)){
            try{
                if(args.Length!=0)return Package.Command(args,created);
                if(!created)return 2;
#if UNINSTALL
                return new Application().Run(new Wizard(true,false).win);
#else
                return new Application().Run(new Wizard(false,false).win);
#endif
            }catch(Exception exception){
                if(args.Length==0)MessageBox.Show(exception.GetBaseException().Message,"Blade Storm",MessageBoxButton.OK,MessageBoxImage.Error);
                else Console.Error.WriteLine(exception.Message);
                return 1;
            }finally{if(created)gate.ReleaseMutex();}
        }
    }
}
