using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Threading.Tasks;
using System.Linq;
using System.Reflection;
using System.Windows.Threading;
using System.Collections.Generic;
using SideA;
using Microsoft.Web.WebView2.Wpf;
class UI {
    static Window w;
    static Type type;
    static string dir;
    static string GetPath(string f){return Path.Combine(dir,f);}
    static object Get(string name){return type.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(w);}
    static object Do(string fn,params object[] args){return type.GetMethod(fn,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,args);}
    static void Check(bool b,string desc){if(!b)throw new Exception("FAIL "+desc);Console.WriteLine("PASS "+desc);}
    static void Click(Button b){Check(b.IsEnabled,"Button enabled "+System.Windows.Automation.AutomationProperties.GetName(b));b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static IEnumerable<T> Children<T>(DependencyObject o) where T:DependencyObject{
        if(o is T)yield return (T)o;
        foreach(var item in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
            foreach(var child in Children<T>(item))yield return child;
    }
    static void Snap(string name){
        w.UpdateLayout();FrameworkElement elem=(FrameworkElement)w.Content;
        var bitmap=new RenderTargetBitmap((int)elem.ActualWidth,(int)elem.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(elem);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var f=File.Create(GetPath(name+".png")))png.Save(f);
    }
    static void Create(){
        w=(Window)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{dir},null);
        w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-4200;w.Top=10;w.ShowActivated=false;w.ShowInTaskbar=false;
        w.Show();
    }
    [STAThread] static void Main(string[] args){
        try{
            dir=Path.GetFullPath(args[0]);Directory.CreateDirectory(dir);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var main=typeof(SideA.Library).Assembly;
            type=main.GetType("SideA.MainView");
            using(var s=main.GetManifestResourceStream("Theme"))app.Resources=(ResourceDictionary)XamlReader.Load(s);
            app.DispatcherUnhandledException+=(s,e)=>{Console.Error.WriteLine(e.Exception);e.Handled=true;Environment.Exit(2);};
            app.Startup+=async delegate{try{await Run();}catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}};
            app.Run();
        }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
    }
    static async Task Wait(string flag){
       for(int i=0;i<120&&(bool)Get(flag);i++)await Task.Delay(125);
       Check(!(bool)Get(flag),"completed "+flag);
    }
    static async Task Run(){
        Create();await Task.Delay(180);Snap("empty");
        var lib=(Library)Get("lib");lib.Output=GetPath("mp3");
        var box=(TextBox)Get("webText");
        var button=(Button)Get("startDownload");
        Check(!button.IsEnabled && (int)Get("page")==1,"opens on YouTube and starts idle");
        box.Text="https://www.youtube.com/playlist?list=unrelated";
        Check(!button.IsEnabled,"rejects playlists");
        box.Text="https://youtu.be/QA_ONLY_000?si=abc&list=ignored";
        Check(button.IsEnabled && (string)Do("ActiveVideo")=="https://www.youtube.com/watch?v=QA_ONLY_000","paste makes a single canonical video ready");
        Click(((Button[])Get("webRates"))[3]);
        Check(lib.Bitrate==320,"shared download bitrate");
        Snap("ready");box.Clear();
        Do("LoadExamples");await Wait("importing");await Task.Delay(50);
        Check(lib.Items.Count==7,"samples");Snap("library");
        var controls=(StackPanel)Get("options");
        for(int i=0;i<3;i++)Click((Button)controls.Children[i+1]);
        Check(((List<Track>)Do("Selected")).Count==3,"filter selection");
        var q=(TextBox)Get("filter");q.Text="studio";
        Check(((List<Track>)Do("Selected")).Count==1,"search scopes export");q.Clear();
        Click(((Button[])Get("rates"))[2]);Click((Button)Get("naming"));Snap("filtered");
        Click((Button)Get("export"));await Wait("busy");await Task.Delay(50);
        Check(Directory.GetFiles(lib.Output,"*.mp3").Length==3 && lib.History.All(h=>h.Ok),"UI exports");
        Do("ShowPage",2);Snap("history");Do("ShowPage",1);Snap("youtube");
        Do("WatchFolder",lib.Output);
        File.WriteAllBytes(Path.Combine(lib.Output,"empty.mp4"),new byte[0]);await Task.Delay(260);
        Check(Get("nextFile")!=null,"MP4 watch");Do("StopWatching");
        var browser=new WebView2{CreationProperties=new CoreWebView2CreationProperties{UserDataFolder=GetPath("qaweb"),IsInPrivateModeEnabled=true}};
        ((Grid)Get("webHost")).Children.Add(browser);
        await browser.EnsureCoreWebView2Async();Check(browser.CoreWebView2!=null,"private web view initialized");
        browser.Dispose();
        var search=(TextBox)Get("webText");search.Text="Recorder test & demo";
        string nav="";
        Do("Navigate",false);
        var active=(WebView2)Get("view");
        active.NavigationStarting+=(s,e)=>{nav=e.Uri;e.Cancel=true;};
        for(int i=0;i<100&&nav=="";i++)await Task.Delay(75);
        Console.WriteLine(nav);
        Check(Uri.UnescapeDataString(nav).Contains("Recorder test & demo official audio -live -cover -remix"),"search preset and exclusion keywords, intercepted before navigation");
        Do("CloseWeb");
        search.Text="https://youtu.be/QA_ONLY_000";
        var pendingDialog=w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            Window dialog=Application.Current.Windows.OfType<Window>().First(x=>x!=w);
            dialog.Left=-4200;dialog.Top=10;
            var fields=Children<TextBox>(dialog).ToArray();
            fields[0].Text="Reference recording";fields[1].Text="QA example";
            Children<CheckBox>(dialog).First().IsChecked=true;
            var action=Children<Button>(dialog).First(b=>b.IsDefault);
            Click(action);
        }));
        Click((Button)Get("bookmark"));
        await pendingDialog.Task;
        Check(lib.Items.Count==8 && lib.Items.Last().IsLink && lib.Items.Last().Tags==Kind.Studio,"saved and categorized video link");
        Click((Button)Get("select"));
        Check(((List<Track>)Do("Selected")).Count==3,"link excluded from local export");
        await Task.Delay(100);Snap("link");
        w.Close();Create();await Task.Delay(180);
        lib=(Library)Get("lib");
        Check(lib.Naming==1&&lib.Bitrate==256&&lib.Items.Count==8&&lib.Items.Last().VideoUrl.Contains("QA_ONLY_000")&&lib.History.Count==3&&lib.Hidden==(Kind.Cover|Kind.Remix|Kind.Live),"persisted history, preferences, library and link");
        w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(80);Snap("small");
        var testPath=Path.GetFullPath("work/qa");
        Do("Import",(object)new[]{Path.Combine(testPath,"short.mp4"),Path.Combine(testPath,"silent.mp4"),Path.Combine(testPath,"audio.m4a")});
        await Wait("importing");Click((Button)Get("export"));await Wait("busy");
        Check((int)Get("page")==2&&lib.History.Count==6&&lib.History.Count(h=>!h.Ok)==1&&Directory.GetFiles(lib.Output,"*.mp3").Length==5,"silent video error, remaining exports finish");
        Do("OpenVideo","https://www.youtube.com/shorts/QA_ONLY_000");
        Check(((Button)Get("startDownload")).IsEnabled,"saved link opens for download");
        Snap("small-ready");
#if LOCAL_FIXTURE
        if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA-LOCAL")))throw new Exception("Expected isolated test build.");
        Click((Button)Get("startDownload"));
        Check((bool)Get("busy"),"started authorized download");
        Snap("running");
        await Wait("busy");await Task.Delay(75);
        Snap("done");
        Check(lib.History[0].Ok && File.Exists(lib.History[0].Path) && lib.History[0].Path.EndsWith("Reference recording.mp3"),"full click to MP3 path with local media");
        Check(lib.Items.Count(x=>x.VideoUrl.EndsWith("QA_ONLY_000"))==1 && !lib.Items.First(x=>x.VideoUrl.EndsWith("QA_ONLY_000")).IsLink,"replaces bookmark with playable MP3");
        Do("OpenVideo","https://youtu.be/QA_ONLY_001");
        Click((Button)Get("startDownload"));await Task.Delay(300);Click((Button)Get("stopDownload"));await Wait("busy");
        Check(!Directory.EnumerateDirectories(lib.Output,".sidea-*").Any()&&lib.History.Count==7,"cancel button cleans up and preserves library");
#endif
        w.Close();
    }
}
