using System.Net;
using System.Net.Http;
using System.Threading;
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
        for(int i=0;i<1000&&Get("lookupToken")!=null;i++) await Task.Delay(100);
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
    sealed class Limited:HttpMessageHandler{
        internal int count,apple;
        internal bool block;
        internal List<DateTime> times=new List<DateTime>();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage m,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            bool store=m.RequestUri.Host=="itunes.apple.com";
            if(store)apple++;
            else {count++;times.Add(DateTime.UtcNow);}
            if(block||!store&&count==1){
                var busy=new HttpResponseMessage(HttpStatusCode.ServiceUnavailable){Content=new StringContent("{}")};
                busy.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
                return Task.FromResult(busy);
            }
            string body;
            if(store)body=File.ReadAllText("work/qa/catalog/store.json");
            else if(m.RequestUri.AbsolutePath.EndsWith("/recording/"))body=File.ReadAllText("work/qa/catalog/search.json");
            else if(m.RequestUri.AbsolutePath.Contains("/work/"))body=File.ReadAllText("work/qa/catalog/work.json");
            else body=File.ReadAllText("work/qa/catalog/recording.json");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body)});
        }
    }
    static void Source(int n){Click((Button)((StackPanel)Get("sourceBar")).Children[n]);}
    static bool Has(string label){return Rows().Any(x=>(string)Field(x,"Source")==label);}
    static void WriteTitles(string key){
        var cat=Get("catalog");
        var path=(string)cat.GetType().GetMethod("Secondary",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(cat,new object[]{key});
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        // A copy inherits the archive timestamp and expires the 30-minute cache.
        File.WriteAllBytes(path,File.ReadAllBytes("work/qa/catalog/video.json"));
    }
    static async Task Run(bool live){
        Create();await Task.Delay(160);w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(120);Snap("small");
        var lib=(Library)Get("lib");
        Do("ShowPage",3);Snap("start");
        if(live){
            Source(1);await Search("Yesterday","The Beatles");
            Check(Has("iTunes")&&Rows().Count>2,"live iTunes catalog search");
            Check(Rows().Any(r=>(long)Field(r,"Seconds")>0&&Field(r,"Choice")!=null),"durations and album metadata");Snap("store");
            Do("ShowPage",1);
            ((TextBox)Get("webText")).Text="NASA Mars 2020 spacecraft landing";
            Do("SortedTitles");await Settle();
            Check(Has("YouTube")&&Rows().Count>0&&Rows().All(r=>Browse.Video((string)Field(r,"Video"))!=null),"metadata-only public video search");
            Snap("video");int count=Rows().Count;Source(3);await Settle();Check(Rows().Count>=count,"exact offline repeat keeps the original set");await Search("","");Snap("offline");
            Check(Has("iTunes")&&Has("YouTube"),"both live result sets saved for offline use");
            w.Close();return;
        }
        var http=new Limited();var cat=Get("catalog").GetType();
        cat.GetField("Client",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,new HttpClient(http));
        var pauses=(int[])cat.GetField("Backoff",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        Check(pauses.SequenceEqual(new[]{10,30,90}),"production retry schedule");
        ((TextBox)Get("song")).Text=title;((TextBox)Get("performer")).Text=artist;Click((Button)Get("lookup"));
        for(int i=0;i<60&&!Has("iTunes");i++)await Task.Delay(80);
        Check(Has("iTunes")&&http.count==1&&Get("lookupToken")!=null&&((TextBox)Get("song")).IsEnabled,"503 fall back to iTunes while background retry pending");
        Check(Rows().Count==5&&(Kind)Field(Rows()[0],"Tags")==Kind.Studio,"backup places studio first");
        var chosen=Rows().First();
        var metadata=(Track)chosen.GetType().GetMethod("Metadata").Invoke(chosen,null);
        Check(metadata.RecordingId==""&&metadata.ReleaseId==""&&metadata.Year=="2001"&&metadata.TrackNumber=="4"&&metadata.Album=="Ocean","basic metadata carries no false MusicBrainz IDs");
        var widgets=Children<Button>((StackPanel)Get("matches")).Where(b=>b.ToolTip!=null&&b.ToolTip.ToString().Contains("Ocean")).ToList();
        Click(widgets.First());chosen=Get("picked");
        for(int i=1;i<4;i++)Click((Button)((StackPanel)Get("typesBar")).Children[i]);
        Click((Button)Get("order"));
        Check(Rows().Count==2,"filters and order work during downtime");Snap("fallback");
        await Settle();
        Check(http.times.Count>=2&&(http.times[1]-http.times[0]).TotalSeconds>=9.95,"real 10-second retry");
        Check(Has("iTunes")&&Has("MusicBrainz")&&Get("picked")==chosen,"recovered primary does not displace selected backup");
        Check(!Directory.GetFiles(GetPath("Catalog cache/Titles")).Any(f=>File.ReadAllText(f).Contains("preview")),"no preview data in cache");
        w.Width=1150;w.Height=780;await Task.Delay(120);Snap("recovery");
        int network=http.count+http.apple;
        WriteTitles("Videos night maps waterline");
        Do("CompareVideos");await Settle();Check(Rows().Count==2&&Has("YouTube"),"title classification applies saved filters");
        var item=Rows().First();
        Check((Kind)Field(item,"Tags")==Kind.Studio,"official audio prioritized");
        var open=Children<Button>((StackPanel)Get("inspector")).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Use this video");
        Click(open);Check((string)Do("ActiveVideo")==Browse.Video("https://youtu.be/QA_ONLY_001")&&!(bool)Get("busy"),"one video link handed off without auto-download");
        var applied=(Track)Get("pendingTags");
        Check(applied!=null&&applied.Album=="Ocean"&&applied.Year=="2001"&&applied.RecordingId=="","selected iTunes details carried to the chosen video");
        Check(lib.CatalogSource==0,"temporary video comparison leaves the default source alone");
        Do("ShowPage",3);lib.Items.Add(new Track{Artist=artist,Title=title+" (Acoustic)",FilePath=GetPath("local.wav")});
        foreach(var file in Directory.GetFiles(GetPath("Catalog cache"),"*.json",SearchOption.AllDirectories))File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-55));
        File.WriteAllText(Path.Combine(GetPath("Catalog cache"),new string('E',64)+".json"),"{bad json");
        Source(3);await Settle();await Search("water","");
        Check(Has("MusicBrainz")&&Has("iTunes")&&Has("YouTube")&&Has("Library"),"partial offline search includes old and new caches and library");
        Check(!Rows().Any(x=>((Kind)Field(x,"Tags")&(Kind.Live|Kind.Cover|Kind.Remix))!=0),"hidden groups absent offline");
        Check(network==http.count+http.apple,"no requests made for cached video titles or offline search");
        Snap("offline");
        w.Close();Create();await Task.Delay(100);lib=(Library)Get("lib");Do("ShowPage",3);
        Check(lib.CatalogSource==3&&lib.CatalogOrder==1&&lib.Hidden==(Kind.Live|Kind.Cover|Kind.Remix),"source, sort, filters saved");
        await Search("","");Check(Has("iTunes")&&Has("YouTube")&&Has("Library")&&network==http.count+http.apple,"browse offline after restart");
        Source(0);http.block=true;
        ((TextBox)Get("song")).Text="second example";Click((Button)Get("lookup"));await Task.Delay(1900);
        Check(Get("lookupToken")!=null,"retry is scheduled after another failure");
        ((TextBox)Get("song")).Text="new search";
        Check(Get("lookupToken")==null,"editing cancels old requests");
        for(int i=0;i<pauses.Length;i++)pauses[i]=1;
        int start=http.count;
        await Search("impossible","");
        Check(http.count==start+4&&Rows().Count==0,"persistent failure stops after three retries, no stale matches");
        w.Close();
    }
}
