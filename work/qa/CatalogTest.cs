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
    static async Task Wait(string flag){
       for(int i=0;i<120&&(bool)Get(flag);i++)await Task.Delay(125);
       Check(!(bool)Get(flag),"completed "+flag);
    }
    const string title="Waterline",artist="Night Maps";
    static string Id(int i){return "00000000-0000-4000-8000-"+i.ToString("D12");}
    static object Field(object instance,string key){return instance.GetType().GetField(key).GetValue(instance);}
    static string Memo(string path){
        object c=Get("catalog");
        return (string)c.GetType().GetMethod("CacheName",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(c,new object[]{path});
    }
    static string PathFor(string song,string by){
        return (string)Get("catalog").GetType().GetMethod("QueryPath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{song,by,0});
    }
    static void Seed(string path,string name){
        string file=Memo(path);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,File.ReadAllText("work/qa/catalog/"+name+".json"));
    }
    static async Task Settle(){
        for(int i=0;i<5000&&Get("lookupToken")!=null;i++) await Task.Delay(100);
        Check(Get("lookupToken")==null,"lookup finished");
        await Task.Delay(100);
        Console.WriteLine(((TextBlock)Get("queryState")).Text);
    }
    static async Task Search(string name=title,string by=artist){
        ((TextBox)Get("song")).Text=name;
        ((TextBox)Get("performer")).Text=by;
        Click((Button)Get("lookup"));await Settle();
    }
    static List<object> Rows(){return ((System.Collections.IEnumerable)Do("Ordered")).Cast<object>().ToList();}
    static int SkipTag(byte[] bytes){return 10+(bytes[6]<<21)+(bytes[7]<<14)+(bytes[8]<<7)+bytes[9];}
    static async Task Run(bool live){
        Create();await Task.Delay(150);
        var lib=(Library)Get("lib");lib.Output=GetPath("mp3");
        Do("ShowPage",3);Snap("empty");
        if(live){
            Do("OpenVideo","https://youtu.be/jNQXAC9IVRw");Click((Button)Get("tagButton"));
            for(int i=0;i<80&&Get("titleRequest")!=null;i++)await Task.Delay(100);
            Check(((TextBox)Get("song")).Text=="Me at the zoo" && !Rows().Any(),"public video title suggested without auto-searching MusicBrainz");
            Do("OpenCatalog",null,null);
            await Search("Yesterday","The Beatles");Snap("live");
            Check(Rows().Count>0,"real MusicBrainz recordings received");
            foreach(var r in Rows().Take(5))Console.WriteLine(Field(r,"Title")+" - "+Field(r,"Artist")+" "+Field(r,"Tags")+" "+Field(r,"First")+" "+Field(r,"Choice"));
            var primary=Rows().FirstOrDefault(r=>(string)Field(r,"Source")=="MusicBrainz");
            Check(primary!=null,"primary source responded");
            if(!(bool)Field(primary,"Checked")){Do("CheckVersions",primary);await Settle();}
            Check((bool)Field(primary,"Checked"),"actual recording credits received");
            Snap("credits");w.Close();return;
        }
        Seed(PathFor(title,artist),"search");
        Seed("recording/"+Id(2)+"?inc=work-rels+recording-rels&fmt=json","recording");
        Seed("work/"+Id(90)+"?inc=recording-rels&fmt=json","work");
        Check(PathFor(artist+" - "+title,"")==PathFor(title,artist),"artist - title split");
        await Search("https://youtu.be/QA_ONLY_001","");
        Check(!Rows().Any()&&((TextBlock)Get("queryState")).Text.Contains("Paste video"),"video links not sent as searches");
        await Search();
        Check(Rows().Count==6 && (string)Field(Rows()[0],"Id")==Id(2) && (bool)Field(Rows()[0],"Inferred"),"studio first and marked as inferred");
        var first=Get("picked");
        if(!(bool)Field(first,"Checked")){Do("CheckVersions",first);await Settle();}
        var multi=Rows().Single(o=>(string)Field(o,"Id")==Id(3));
        Check((Kind)Field(multi,"Tags")== (Kind.Live|Kind.Cover|Kind.Instrumental),"work credits replace inferred studio with all performance tags");
        Snap("result");
        Action<int> toggle=i=>Click((Button)((StackPanel)Get("typesBar")).Children[i]);
        toggle(1);Check(Rows().Count==4&&!Rows().Contains(multi),"live hidden");toggle(1);
        toggle(2);Check(Rows().Count==4&&!Rows().Contains(multi),"covers hidden");toggle(1);toggle(3);
        Check(Rows().Count==2,"live, covers, remixes excluded together");
        Click((Button)Get("order"));Check(lib.CatalogOrder==1,"changed order");Snap("hidden");
        w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(100);Snap("small");
        Do("SearchFromRecording");
        var browser=(WebView2)Get("view");string nav="";
        browser.NavigationStarting+=(sender,e)=>{nav=e.Uri;e.Cancel=true;};
        for(int i=0;i<150&&nav=="";i++)await Task.Delay(70);
        Check(Uri.UnescapeDataString(nav).Contains(artist+" "+title+" official audio -live -cover -remix")&&((Track)Get("pendingTags")).RecordingId==Id(2),"catalog to YouTube with filter words and pending tags, intercepted before navigation");
        Do("CloseWeb");
        var bookmark=new Track{Title=artist+" - "+title+" (Official Video)",VideoUrl=Browse.Video("https://youtu.be/QA_ONLY_000")};
        lib.Items.Add(bookmark);Do("OpenVideo","https://youtu.be/QA_ONLY_000");
        Click((Button)Get("tagButton"));
        Check(((TextBox)Get("song")).Text==title&&((TextBox)Get("performer")).Text==artist,"prefill and clean saved video title");
        lib.Items.Remove(bookmark);await Search();
        var release=Children<ComboBox>((StackPanel)Get("inspector")).First();
        release.SelectedIndex=1;
        Do("ApplyCatalog");await Task.Delay(120);Snap("prepared");
        var tag=(Track)Get("pendingTags");
        Check(tag.Album=="Ocean Air Deluxe"&&tag.Year=="2008"&&tag.TrackNumber=="4"&&tag.ReleaseId==Id(8)&&(int)Get("page")==1&&((Button)Get("startDownload")).IsEnabled,"chosen edition staged for link");
#if LOCAL_FIXTURE
        if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA-LOCAL")))throw new Exception("Expected isolated test build.");
        Click((Button)Get("startDownload"));await Wait("busy");
        var saved=lib.Items.Last();
        Check(saved.RecordingId==Id(2)&&saved.ReleaseId==Id(8)&&saved.TrackNumber=="4"&&File.Exists(saved.FilePath)&&saved.Title==title&&saved.Tags==Kind.Studio,"selected tags travel through yt-dlp and FFmpeg to the library");
        Check(System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(saved.FilePath)).Contains("http://musicbrainz.org\0"+Id(2)),"downloaded MP3 has selected recording ID");
        Click((Button)Get("tagButton"));Check(Get("matching")==saved,"post-download Match tags selects new library item");
        w.Close();return;
#else
        ((TextBox)Get("webText")).Text="https://youtu.be/QA_ONLY_123";
        Check(Get("pendingTags")==null,"changing the link clears pending tags");
        Do("LoadExamples");await Wait("importing");
        var src=lib.Items.First(t=>t.Group==Kind.Studio);
        var original=File.ReadAllBytes(src.FilePath);
        Do("ShowPage",1);((TextBox)Get("webText")).Text=artist+" - "+title;
        Click((Button)Get("tagButton"));
        Check(((TextBox)Get("song")).Text==title&&((TextBox)Get("performer")).Text==artist,"text search remains independent of existing files");
        Do("OpenCatalog",src,null);await Search();Do("ApplyCatalog");
        Check(src.Title==title&&src.Artist==artist&&src.RecordingId==Id(2)&&src.Album=="Ocean Air"&&File.ReadAllBytes(src.FilePath).SequenceEqual(original),"library application does not modify source");
        foreach(var t in lib.Items)t.Selected=src==t;
        Do("RenderTracks");Click((Button)Get("export"));await Wait("busy");
        var path=Directory.GetFiles(lib.Output,"*.mp3").Single();var audio=File.ReadAllBytes(path);
        Check(System.Text.Encoding.ASCII.GetString(audio).Contains("http://musicbrainz.org\0"+Id(2)),"recording ID in ID3 UFID");
        var mp3=Track.FromPath(path);lib.Items.Add(mp3);
        Do("OpenCatalog",mp3,null);await Search();Snap("copy");
        Children<ComboBox>((StackPanel)Get("inspector")).First().SelectedIndex=1;
        Do("TaggedCopy");await Wait("importing");
        var copy=lib.Items.Last();var bytes=File.ReadAllBytes(copy.FilePath);
        Check(copy.FilePath!=path && copy.ReleaseId==Id(8) && lib.History.First().Path==copy.FilePath && original.SequenceEqual(File.ReadAllBytes(src.FilePath)) && audio.SequenceEqual(File.ReadAllBytes(path)),"separate tagged copy with new release, originals unchanged");
        Check(audio.Skip(SkipTag(audio)).SequenceEqual(bytes.Skip(SkipTag(bytes))),"copied audio identical byte for byte");
        w.Close();Create();await Task.Delay(150);lib=(Library)Get("lib");
        Check(lib.Hidden==(Kind.Live|Kind.Cover|Kind.Remix)&&lib.CatalogOrder==1&&lib.Items.Last().RecordingId==Id(2)&&lib.Items.Last().ReleaseId==Id(8),"catalog settings and IDs persist across restart");
        w.Close();
#endif
    }
}
