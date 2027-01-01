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
            app.Startup+=async delegate{try{await Run(args.Length>1&&args[1]=="live");}catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}};
            app.Run();
        }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
    }
    static async Task WaitJob(){
        for(int i=0;i<300&&(Get("comboJob")!=null||(bool)Get("busy"));i++)await Task.Delay(100);
        Check(Get("comboJob")==null&&!(bool)Get("busy"),"idle");await Task.Delay(100);
    }
    static string Selected(){var pick=Get("comboPick");return pick==null?"":(string)pick.GetType().GetField("Video").GetValue(pick);}
    static List<Button> Results(){return ((StackPanel)Get("combinedRows")).Children.OfType<Button>().ToList();}
    static void ChooseFilter(int n){Click(((StackPanel)Get("combinedFilters")).Children.OfType<Button>().ToArray()[n]);}
    static string Secondary(string key){
        var cat=Get("catalog");return (string)cat.GetType().GetMethod("Secondary",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(cat,new object[]{key});
    }
    static async Task Run(bool live){
        Create();await Task.Delay(120);
        var lib=(Library)Get("lib");lib.Output=GetPath("mp3");
        var buttons=(Button[])Get("nav");
        Check(buttons.Length==5&&(int)Get("page")==1,"YouTube still starts normally");
        Click(buttons[3]);Check((int)Get("page")==3,"Song search retained");
        Click(buttons[4]);Check((int)Get("page")==4,"Combined tab");
        var search=(TextBox)Get("combinedText");var submit=(Button)Get("combinedSearch");var download=(Button)Get("combinedDownload");
        await Task.Delay(120);Snap("start");Check(!download.IsEnabled,"no download before selection");
        if(live){
            search.Text="NASA Mars 2020 spacecraft landing";Click(submit);await WaitJob();
            Check(Results().Count>0&&Browse.Video(Selected())!=null,"real title results");
            await Task.Delay(2500);Snap("public");
            Check(Children<Image>((StackPanel)Get("combinedRows")).Any(i=>i.Source!=null),"public video thumbnails");
            search.Text="https://youtu.be/jNQXAC9IVRw";Click(submit);await WaitJob();await Task.Delay(650);
            Check(Selected().EndsWith("jNQXAC9IVRw")&&((TextBlock)Get("combinedName")).Text=="Me at the zoo","paste nonmusic title metadata");
            Snap("link");
            Click((Button)Get("combinedPlay"));var view=(WebView2)Get("combinedPlayer");
            string nav="";view.NavigationStarting+=(s,e)=>{nav=e.Uri;};
            for(int i=0;i<120&&view.CoreWebView2==null;i++)await Task.Delay(100);
            Check(view.CoreWebView2!=null,"WebView2 preview created");
            view.CoreWebView2.IsMuted=true;
            await Task.Delay(3600);
            Console.WriteLine("Preview: "+nav);
            Check(nav=="https://com.taciousgames.sidea/preview/jNQXAC9IVRw","preview selected ID");
            using(var file=File.Create(GetPath("player.png")))await view.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,file);
            // Exercise the ordinary Play button on the public, non-music demonstration video.
            var msc=System.Globalization.CultureInfo.InvariantCulture;
            string loc="\"x\":"+(view.ActualWidth/2).ToString(msc)+",\"y\":"+(view.ActualHeight/2).ToString(msc);
            foreach(var ev in new[]{"mousePressed","mouseReleased"}){
                await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent","{\"type\":\""+ev+"\","+loc+",\"button\":\"left\",\"clickCount\":1}");
            }
            await Task.Delay(4500);
            using(var file=File.Create(GetPath("playing.png")))await view.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,file);
            Click(buttons[3]);Check(Get("combinedPlayer")==null,"leaving stops the player");
            w.Close();return;
        }
        lib.CombinedSource=4;Do("UpdateCombinedFilters");
        string seed=Secondary("Videos night maps waterline");
        Directory.CreateDirectory(Path.GetDirectoryName(seed));File.WriteAllBytes(seed,File.ReadAllBytes("work/qa/catalog/combined.json"));
        search.Text="Night Maps - Waterline";
        Click(submit);await WaitJob();Snap("results");
        Check(Results().Count>=7&&download.IsEnabled&&Selected().EndsWith("001"),"offline search, studio first, selection ready");
        Click(Results()[3]);Check(!Selected().EndsWith("001"),"select another result");
        Click(Results()[0]);string video=Selected();
        var catalog=Get("catalog");
        string cache=(string)catalog.GetType().GetMethod("CacheName",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(catalog,new object[]{"test releases"});
        File.WriteAllBytes(cache,File.ReadAllBytes("work/qa/catalog/search.json"));
        var dialog=w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async ()=>{

            Window pop=Application.Current.Windows.OfType<Window>().First(x=>x!=w);
            pop.Left=-4000;pop.Top=0;
            var fields=Children<TextBox>(pop).ToArray();
            Click(Children<Button>(pop).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Find tags"));
            var release=Children<ComboBox>(pop).First();
            for(int i=0;i<80&&!release.IsEnabled;i++)await Task.Delay(80);
            Check(release.IsEnabled,"in-place catalog suggestions");
            var match=release.Items.OfType<TextBlock>().First(b=>b.Text.Contains("Ocean Air"));
            release.SelectedItem=match;release.IsDropDownOpen=false;
            Check(fields[2].Text.StartsWith("Ocean Air"),"chosen recording fills the editor");
            fields[0].Text="QA recording";fields[1].Text="Offline artist";fields[2].Text="Demo";fields[3].Text="2024";fields[4].Text="5";
            Click(Children<Button>(pop).First(b=>b.IsDefault));
        }));
        Click((Button)Get("combinedEdit"));await dialog.Task;
        Check(((TextBlock)Get("combinedName")).Text=="QA recording","edited tags");
        Click(Results()[1]);Check(((TextBlock)Get("combinedName")).Text!="QA recording","metadata isolated by video");
        Click(Results()[0]);Check(((TextBlock)Get("combinedName")).Text=="QA recording","edited tags survive reselection");
        ChooseFilter(0);ChooseFilter(1);ChooseFilter(2);Snap("filtered");
        Check(Results().Count==5,"live, covers, remixes hidden");
        Click(((Button[])Get("combinedBits"))[3]);Check(lib.Bitrate==320,"shared quality setting");
        Click((Button)Get("studioToggle"));Check(!lib.StudioFirst,"toggle studio-first off");
        lib.CombinedOrder=3;Do("UpdateCombinedFilters");Do("ShowCombinedRows",true);
        Click(Results()[0]);Check(Selected().EndsWith("007"),"shortest overall");
        Click((Button)Get("studioToggle"));Click(Results()[0]);Check(Selected().EndsWith("003"),"shortest studio first");
        Click(Results()[1]);Check(Selected()==video,"selection before transfer");
        w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(150);Snap("compact");
        var v=(Grid)Get("combinedViewer");Check(v.ActualHeight>=200&&v.ActualWidth>=200,"player fits compact window");
        Check(download.TranslatePoint(new Point(0,download.ActualHeight),w).Y<w.ActualHeight,"MP3 control fits");
#if LOCAL_FIXTURE
        if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA-LOCAL")))throw new Exception("Requires isolated sandbox.");
        Click(download);Check((bool)Get("combinedTransfer"),"combined transfer started");Snap("busy");
        await WaitJob();
        Check((int)Get("page")==4&&Selected()==video&&lib.History.Count==1&&lib.History[0].Ok&&File.Exists(lib.History[0].Path),"local test click to verified MP3 in history");
        var t=lib.Items.Last();
        Check(t.Title=="QA recording"&&t.Artist=="Offline artist"&&t.Album=="Demo"&&t.Year=="2024"&&t.TrackNumber=="5"&&t.VideoUrl==video,"MP3 library metadata");
        Check(((TextBox)Get("webText")).Text=="","original tab unaffected");
        Snap("complete");
        Click(Results()[2]);Click(download);await Task.Delay(180);Click(download);await WaitJob();
        Check(lib.History.Count==1&&!Directory.EnumerateDirectories(lib.Output,".sidea-*").Any(),"combined transfer cancels safely");
#endif
        search.Text="another";Check(Selected()==""&&!download.IsEnabled,"changed input clears stale selection");
        search.Text="https://www.youtube.com/playlist?list=invalid";Click(submit);Check(!download.IsEnabled,"reject playlist");
        search.Text="https://youtu.be/QA_ONLY_099?list=bogus";Click(submit);await WaitJob();
        Check(Selected()==Browse.Video(search.Text)&&download.IsEnabled,"single canonical link works without title metadata");
        Click(buttons[1]);Click(buttons[3]);Click(buttons[4]);Check(Selected().EndsWith("099"),"existing tabs and new selection coexist");
        w.Close();Create();await Task.Delay(120);lib=(Library)Get("lib");
        Check(lib.Bitrate==320&&lib.Hidden==(Kind.Live|Kind.Cover|Kind.Remix)&&lib.CombinedOrder==3&&lib.StudioFirst&&lib.CombinedSource==4,"preferences persist");
        w.Close();
    }
}
