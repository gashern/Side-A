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
    static void Snap(string name,Window form=null){
        if(form==null)form=w;
        form.UpdateLayout();FrameworkElement elem=(FrameworkElement)form.Content;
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
    static Button Find(Window pop,string label){
        return Children<Button>(pop).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label);
    }
    static List<object> Lines(){return ((System.Collections.IEnumerable)Get("autoItems")).Cast<object>().ToList();}
    static string Field(object item,string name){
        var prop=item.GetType().GetProperty(name);
        return prop!=null?(string)prop.GetValue(item,null):(string)item.GetType().GetField(name).GetValue(item);
    }
    static string Status(int n){return Field(Lines()[n],"Status");}
    static async Task CheckPick(string query,string expected){
        var kind=type.GetNestedType("AutoItem",BindingFlags.NonPublic);
        var line=Activator.CreateInstance(kind,new object[]{query,1});
        var matched=await (Task<bool>)Do("MatchLine",line,System.Threading.CancellationToken.None);
        Check(matched&&Field(line,"Url").EndsWith(expected),"automatic pick "+expected+" for "+query);
    }
    static void Dialog(Func<Window,Task> verify,string pasted=null,bool shortcut=false){
        bool ran=false;
        w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async ()=>{
            Window pop=(Window)Get("autoWindow");
            pop.Left=-4300;pop.Top=0;
            try{await verify(pop);ran=true;}
            finally{if(pop.IsVisible)pop.Close();}
        }));
        if(shortcut)Click((Button)Get("autoShortcut"));
        else if(pasted==null)Click((Button)Get("autoListButton"));
        else Do("OpenAutoList",pasted);
        Check(ran&&Get("autoWindow")==null&&!(bool)Get("busy"),"clean dialog exit");
    }
    static async Task Run(bool live){
        Create();await Task.Delay(125);
        var lib=(Library)Get("lib");lib.Output=GetPath("mp3");lib.CombinedSource=4;
        var buttons=(Button[])Get("nav");Click(buttons[4]);
        var search=(TextBox)Get("combinedText");
        string seed=Secondary("Videos night maps waterline");
        Directory.CreateDirectory(Path.GetDirectoryName(seed));File.WriteAllBytes(seed,File.ReadAllBytes("work/qa/catalog/combined.json"));
        search.Text="Night Maps - Waterline";Click((Button)Get("combinedSearch"));await WaitJob();
        Check(lib.History.Count==0&&Selected().EndsWith("001"),"ordinary search stays manual");
        ChooseFilter(0);ChooseFilter(1);ChooseFilter(2);
        lib.CombinedOrder=3;Do("UpdateCombinedFilters");Do("ShowCombinedRows",true);
        Click(Results()[0]);Check(Selected().EndsWith("003"),"visible shortest studio recording");
        Click(Results()[1]);Check(!Selected().EndsWith("003"),"different row selected");
        await CheckPick(search.Text,"003");
        await CheckPick("Night Maps Waterline","003");
        lib.CombinedSource=3;
        await CheckPick("Night Maps Waterline","003");
        lib.CombinedSource=4;
        await CheckPick("https://youtu.be/QA_ONLY_004?list=garbage","004");
        Click((Button)Get("studioToggle"));await CheckPick(search.Text,"007");Click((Button)Get("studioToggle"));
        Snap("combined");w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(100);Snap("narrow");
        Check(((Button)Get("autoListButton")).ActualWidth>90&&search.ActualWidth>200,"new controls fit compact width");
        Dialog(async pop=>{
            var start=Find(pop,"Start downloads");var input=Children<TextBox>(pop).First();
            Check(!start.IsEnabled&&input.AcceptsReturn,"empty multiline editor");
            input.Text="Night Maps - Waterline\r\n\r\nBlue Harbor - Still Water\nhttps://youtu.be/QA_ONLY_004?list=discard";
            await Task.Delay(60);Snap("draft",pop);
            Click(Find(pop,"Clear"));Check(!start.IsEnabled,"clear resets");
        });
        bool gotPaste=false;
        var pasteCheck=w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var pop=(Window)Get("autoWindow");Check(pop!=null,"paste in Combined opens Auto list");
            try{
                var input=Children<TextBox>(pop).First();
                Check(input.Text.Contains("second query")&&!(bool)Get("busy"),"paste waits for Start downloads");
                gotPaste=true;Click(Find(pop,"Clear"));
            }finally{pop.Close();}
        }));
        var data=new DataObject(DataFormats.UnicodeText,"first query\r\nsecond query");
        var pasteEvent=new DataObjectPastingEventArgs(data,false,DataFormats.UnicodeText);
        search.RaiseEvent(pasteEvent);await pasteCheck.Task;await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(gotPaste&&pasteEvent.CommandCancelled&&search.Text=="Night Maps - Waterline","preserve current search on multiline paste");
        string invalid="  Harbor Hall \r\n\n  impossibleterm45672 \nhttps://www.youtube.com/playlist?list=invalid\nC:\\local\\test.txt\nharbor hall\n";
        Dialog(async pop=>{
            var input=Children<TextBox>(pop).First();
            Check(input.Text.Contains("impossibleterm")&&!(bool)Get("busy"),"multiline paste opens a draft");
            Click(Find(pop,"Start downloads"));await WaitJob();
            Check(Lines().Count==5&&Status(0)=="Failed"&&Field(Lines()[0],"Detail").Contains("hidden"),"blank lines ignored, hidden-only search blocked");
            Check(Status(1)=="Failed"&&Field(Lines()[1],"Detail").Contains("No matching"),"continue on missing match");
            Check(Status(2)=="Failed"&&Status(3)=="Failed"&&Status(4)=="Skipped","reject playlist, local path, skip duplicate");
            Check(lib.History.Count==0&&lib.Items.Count==0,"no phantom transfers");
            Snap("errors",pop);Click(Find(pop,"Retry failed"));await WaitJob();Check(Status(0)=="Failed"&&Status(4)=="Skipped","retry skips completed lines");
            Click(Find(pop,"Edit list"));Click(Find(pop,"Clear"));
        },invalid);
        Dialog(async pop=>{
            var input=Children<TextBox>(pop).First();input.Text=String.Join("\n",Enumerable.Range(0,200).Select(n=>"C:\\file"+n));
            Click(Find(pop,"Start downloads"));Check((bool)Get("busy"),"queue active even before first download");
            Click(Find(pop,"Stop"));await WaitJob();
            Check(Status(0)=="Waiting"&&Find(pop,"Resume").IsVisible,"stop before first search");
        });
        Check(Library.Read(dir).AutoList.Lines.Count==200,"stopped queue saved on disk");
        w.Close();Create();await Task.Delay(120);
        buttons=(Button[])Get("nav");search=(TextBox)Get("combinedText");lib=(Library)Get("lib");
        Check((int)Get("page")==1&&((Button)Get("autoShortcut")).IsVisible&&!(bool)Get("busy")&&Status(0)=="Waiting","startup offers saved queue without auto-starting");
        Snap("restart");
        Dialog(async pop=>{
            Check(Find(pop,"Resume").IsVisible,"stopped list survives reopening");Click(Find(pop,"Resume"));await WaitJob();
            Check(Status(199)=="Failed"&&!Find(pop,"Resume").IsVisible,"resume completes with many invalid rows");
            Click(Find(pop,"New list"));Check(Children<TextBox>(pop).First().Text=="","new list opens a blank draft");
        },null,true);
        Check(Library.Read(dir).AutoList==null,"New list clears persisted work");
        Dialog(async pop=>{
            Children<TextBox>(pop).First().Text="First draft line\nSecond draft line";
            await Task.Delay(30);
        });
        w.Close();Create();await Task.Delay(120);buttons=(Button[])Get("nav");lib=(Library)Get("lib");search=(TextBox)Get("combinedText");
        Dialog(async pop=>{
            Check(Children<TextBox>(pop).First().Text.Contains("Second draft line")&&Find(pop,"Start downloads").IsEnabled,"draft survives an app restart");
            Click(Find(pop,"Clear"));await Task.Delay(30);
        },null,true);
        Check(!((Button)Get("autoShortcut")).IsVisible&&Library.Read(dir).AutoList==null,"clear removes persisted draft");
#if LOCAL_FIXTURE
        if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA-LOCAL")))throw new Exception("Requires isolated test build.");
        search.Text="Night Maps - Waterline";Click((Button)Get("combinedSearch"));await WaitJob();Click(Results()[1]);
        Click((Button)Get("downloadFirst"));await WaitJob();
        Check(lib.History.Count==1&&lib.History[0].Ok&&lib.Items.Last().VideoUrl.EndsWith("003"),"download top ignores a lower selection");
        search.Text="Acoustic Session";Click((Button)Get("downloadFirst"));await WaitJob();
        Check(lib.History.Count==2&&lib.History[0].Ok&&lib.Items.Last().VideoUrl.EndsWith("007"),"one click searches and downloads");
        string batch="Night Maps - Waterline\nOfficial Audio\nhttps://youtu.be/QA_ONLY_001?list=bogus\nOFFICIAL   AUDIO\nBlue Hours\nOfficial Music Video\nhttps://youtu.be/QA_ONLY_004";
        Dialog(async pop=>{
            Click(Find(pop,"Start downloads"));
            for(int i=0;i<500&&Status(5)!="Saving"&&(bool)Get("busy");i++)await Task.Delay(50);
            Check(Status(0)=="Skipped"&&Field(Lines()[0],"Detail").Contains("library"),"already saved MP3 skipped");
            Check(Status(1)=="Saved"&&Status(2)=="Skipped"&&Status(3)=="Skipped","canonical and normalized duplicate skips");
            Check(Status(4)=="Failed"&&Status(5)=="Saving"&&Status(6)=="Waiting","automatic advance on failure, sequential downloads");
            var disk=Library.Read(dir);
            Check(disk.AutoList.Lines[1].State=="Saved"&&disk.AutoList.Lines[5].State=="Waiting"&&disk.AutoList.Lines[5].Url.EndsWith("002")&&disk.AutoList.Lines[5].PendingTags!=null,"on-disk checkpoint keeps progress and the active video before Stop");
            Snap("progress",pop);Click(Find(pop,"Stop"));await WaitJob();
            Check(lib.History.Count==3&&Status(5)=="Waiting"&&Status(6)=="Waiting"&&!Directory.EnumerateDirectories(lib.Output,".sidea-*").Any(),"mid-download cancellation cleans partials and keeps finished work");
            Snap("paused",pop);
        },batch);
        // Remove the fixture results so a fresh search could not choose the same recording.
        File.WriteAllText(seed,"[]");
        w.Close();Create();await Task.Delay(180);buttons=(Button[])Get("nav");lib=(Library)Get("lib");search=(TextBox)Get("combinedText");
        Check(Status(0)=="Skipped"&&Status(1)=="Saved"&&Status(4)=="Failed"&&Status(5)=="Waiting"&&Status(6)=="Waiting","all row states restored from disk");
        Check(lib.History.Count==3&&!(bool)Get("busy")&&((Button)Get("autoShortcut")).IsVisible,"no transfers on app restart");
        Dialog(async pop=>{
            Snap("restore",pop);Click(Find(pop,"Resume"));await WaitJob();
            Check(Status(5)=="Saved"&&Status(6)=="Saved"&&lib.History.Count==5,"resume cancelled item and finish remaining queue");
            Check(lib.Items[3].VideoUrl.EndsWith("002")&&lib.Items[3].Artist=="Night Maps"&&lib.Items[4].VideoUrl.EndsWith("004"),"interrupted search and its tags survive a missing cache, exact link follows");
            Check(lib.Items.All(x=>File.Exists(x.FilePath))&&Directory.GetFiles(lib.Output,"*.mp3").Length==5,"all completed MP3s on disk");
            Snap("done",pop);Click(Find(pop,"Edit list"));
            var skip=Children<CheckBox>(pop).First();skip.IsChecked=false;skip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Children<TextBox>(pop).First().Text="https://youtu.be/QA_ONLY_001\nhttps://youtu.be/QA_ONLY_002";
            Click(Find(pop,"Start downloads"));await Task.Delay(170);Check(Status(0)=="Saving","skip preference can be disabled");
            pop.Close();
        },null,true);
        Check(lib.History.Count==5&&!Directory.EnumerateDirectories(lib.Output,".sidea-*").Any(),"window close during work cancels cleanly");
        Check(Library.Read(dir).Items.Count==5&&!Library.Read(dir).SkipSaved,"history and preference stored");
        w.Close();Create();await Task.Delay(180);buttons=(Button[])Get("nav");lib=(Library)Get("lib");search=(TextBox)Get("combinedText");
        Check(Status(0)=="Waiting"&&Status(1)=="Waiting"&&Field(Lines()[0],"Url").EndsWith("001"),"closing while active restores the exact interrupted line");
        Click(buttons[4]);
        Dialog(async pop=>{
            Click(Find(pop,"Edit list"));
            Children<TextBox>(pop).First().Text="https://youtu.be/QA_ONLY_099\nhttps://youtu.be/QA_ONLY_002";
            Click(Find(pop,"Start downloads"));await WaitJob();
            Check(Status(0)=="Failed"&&Status(1)=="Saved"&&!lib.History[1].Ok&&lib.History[0].Ok,"unavailable video fails once and next download succeeds");
            Check(!Directory.EnumerateDirectories(lib.Output,".sidea-*").Any(),"failed item leaves no scratch folders");
            Click(Find(pop,"Retry failed"));await WaitJob();Check(lib.History.Count==8&&lib.Items.Count==6,"retry does not repeat successes");
        });
#endif
        Check((int)Get("page")==4&&((Button)Get("combinedSearch")).IsEnabled,"combined usable after list");
        Click(buttons[1]);Click(buttons[3]);Click(buttons[4]);Check((int)Get("page")==4,"all three tabs remain");
        w.Close();
    }
}
