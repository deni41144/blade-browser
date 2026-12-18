using System;
using System.Diagnostics;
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
using System.Windows.Threading;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
[assembly: AssemblyTitle("Blade Storm")]
[assembly: AssemblyProduct("Blade Storm")]
[assembly: AssemblyCompany("Blade Creations")]
[assembly: AssemblyVersion("158.0.0.0")]
[assembly: AssemblyFileVersion("158.0.0.0")]

internal sealed class Wizard {
    internal readonly Window win;
    readonly Button[] cards = new Button[6];
    readonly CancellationTokenSource source=new CancellationTokenSource();
    internal readonly bool remove;
    int chosen;
    bool running,finished,finishing,stop;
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
        bool existing=File.Exists(Path.Combine(root,".storm-install")),keep=existing && Directory.Exists(Path.Combine(root,"profile"));
        Get<FrameworkElement>("Thumbs").IsEnabled=!keep;
        Show("Existing",keep);Text("Current",keep?"Сохранить мои":Package.Titles[chosen]);
        Text("ActionText",existing?"Переустановить":"Установить");
        Text("Space","Для установки нужно 765 МБ свободного места");Text("Alert","");
    }
    void Drag(object sender,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left && e.LeftButton==MouseButtonState.Pressed)win.DragMove();}
    internal Wizard(bool uninstall,bool preview){
        remove=uninstall;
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
        Get<Button>("Change").Click+=delegate{
            using(var picker=new Forms.FolderBrowserDialog{Description="Выберите папку. В ней будет создана отдельная папка Blade Storm.",ShowNewFolderButton=true}){
                if(picker.ShowDialog()==Forms.DialogResult.OK){var folder=picker.SelectedPath;SetFolder(String.Equals(Path.GetFileName(folder),"Blade Storm",StringComparison.OrdinalIgnoreCase)?folder:Path.Combine(folder,"Blade Storm"));}
            }
        };
        Get<Button>("Go").Click+=delegate{Run();};
        Get<FrameworkElement>("Bar").MouseLeftButtonDown+=Drag;Get<FrameworkElement>("Art").MouseLeftButtonDown+=Drag;
        Get<Button>("Min").Click+=delegate{win.WindowState=WindowState.Minimized;};Get<Button>("Close").Click+=delegate{win.Close();};
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;win.Close();}};
        win.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!running)return;e.Cancel=true;if(!finishing&&!remove){stop=true;source.Cancel();Text("Alert","Отменяем установку…");}};
        win.Closed+=delegate{source.Dispose();};
    }
    internal void Update(int value,string stage){
        Show("Options",false);Show("Status",true);Text("Headline",remove?"Удаление":"Установка");Text("Intro",remove?"Сохраняем ваш профиль на этом компьютере.":"Можно свернуть окно. Мы сообщим, когда всё будет готово.");
        Text("Percent",value+"%");Get<Border>("Fill").Width=462*value/100.0;Text("Stage",stage);
        finishing=remove||value>=96;Show("Go",!finishing);Text("ActionText","Отменить");
    }
    internal void Done(string message){
        finished=true;Show("Options",false);Show("Status",true);Show("Go",true);Text("Alert","");
        Text("Headline",remove?"Storm удалён":"Всё готово");Text("Intro",remove?"Закладки, история и настройки остались на компьютере.":"Браузер установлен. Обои, плитки и звук можно менять в меню B на панели браузера.");
        Text("Percent","100%");Get<Border>("Fill").Width=462;Text("Stage",message);Text("ActionText",remove?"Закрыть":"Открыть Blade");
    }
    async void Run(){
        if(running){if(!finishing&&!remove){stop=true;source.Cancel();Text("Alert","Отменяем установку…");}return;}
        if(finished){try{if(!remove)new Package(root,null,CancellationToken.None).Launch();win.Close();}catch(Exception){Text("Alert","Не удалось запустить браузер. Проверьте папку установки.");}return;}
        bool desk=Get<CheckBox>("Desktop").IsChecked==true,menu=Get<CheckBox>("Menu").IsChecked==true;
        running=true;Text("Alert","");Update(0,"Подготовка…");
        try{
            var pkg=new Package(root,(n,msg)=>win.Dispatcher.Invoke(new Action(()=>Update(n,msg))),source.Token);
            string note=await Task.Run(()=>{if(remove){pkg.Remove();return "Ваши данные сохранены.";}return pkg.Install(chosen,desk,menu);});
            Done(note);
        }catch(OperationCanceledException){stop=true;}
        catch(Exception ex){
            stop=false;Show("Go",true);Show("Status",false);Show("Options",!remove);Text("Headline",remove?"Удаление":"Blade Storm");
            Text("Intro","Проверьте папку и попробуйте ещё раз.");Text("Alert",ex.Message);Text("ActionText","Повторить");
        }finally{running=false;if(stop&&!finished)win.Close();}
    }
    [STAThread] static int Main(){
        bool created;
        using(var gate=new Mutex(true,@"Local\BladeStormInstaller158",out created)){
            if(!created)return 2;
            try{
                var app=new Application();
#if REPAIR
                string root=Package.Registered;
                if(String.IsNullOrEmpty(root))throw new InvalidOperationException("Установите Blade Storm для текущего пользователя.");
                if(MessageBox.Show("Закройте Blade Storm. Исправить часы, погодные эффекты и добавить браузер в список Windows?\n\n"+root+"\n\nПриложение по умолчанию не изменится.","Blade Storm · 158.0.2",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return 2;
                new Package(root,null,CancellationToken.None).Repair(Microsoft.Win32.Registry.CurrentUser);
                if(MessageBox.Show("Патч установлен. Открыть параметры Windows для выбора Blade Storm?","Blade Storm",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes){
                    using(var shell=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=Blade%20Storm"){UseShellExecute=true})){}
                }
                return 0;
#elif UNINSTALL
                return app.Run(new Wizard(true,false).win);
#else
                return app.Run(new Wizard(false,false).win);
#endif
            }catch(Exception exception){MessageBox.Show(exception.GetBaseException().Message,"Blade Storm",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}
            finally{gate.ReleaseMutex();}
        }
    }
}
