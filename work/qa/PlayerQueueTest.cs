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
    static string Label(Button b){return System.Windows.Automation.AutomationProperties.GetName(b);}
    static Button Find(string stack,string label){return Children<Button>((DependencyObject)Get(stack)).First(x=>Label(x)==label);}
    static async Task WaitFor(Func<bool> done,string label){
        for(int i=0;i<120&&!done();i++)await Task.Delay(60);
        if(!done())Console.WriteLine("Playback status "+((TextBlock)Get("status")).Text);
        Check(done(),label);
    }
    static string Song(){return (string)Get("playing");}
    static Button ButtonField(string name){return (Button)Get(name);}
    static void Hit(string name){Click(ButtonField(name));}
    static MediaPlayer Engine(){return (MediaPlayer)Get("player");}
    static Slider Seek(){return (Slider)Get("seek");}
    static List<Track> Order(){
        var queue=Get("playQueue");return (List<Track>)queue.GetType().GetField("Songs").GetValue(queue);
    }
    static Track MakeTrack(string title,Kind group=Kind.Studio,string artist="Aster Bay",string fixture="standard"){
        string path=GetPath(title+".mp3");File.Copy(GetPath(fixture+".mp3"),path);
        return new Track{Title=title,Artist=artist,Album="Signal Test",FilePath=path,Tags=group,Seconds=fixture=="short"?1:16};
    }
    static async Task WaitTrack(Track t){
        await WaitFor(()=>Song()==t.FilePath&&Seek().IsEnabled,"playing "+t.Title);
    }
    static async Task EndTrack(Track target){
        var before=Engine();
        Seek().Value=Seek().Maximum-.38;
        await WaitFor(()=>Engine()!=before&&Song()==target.FilePath&&Seek().IsEnabled,"automatic transition to "+target.Title);
    }
    static async Task OpenQueue(){
        Hit("queueButton");await Task.Delay(120);
        var popup=(System.Windows.Controls.Primitives.Popup)Get("queuePopup");
        var rows=(ListBox)Get("queueRows");
        Check(popup.IsOpen&&rows.Items.Count==Order().Count&&rows.SelectedIndex>=0,"queue popup and highlighted current song");
        var child=(FrameworkElement)popup.Child;child.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)child.ActualWidth,(int)child.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(child);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var f=File.Create(GetPath("queue.png")))png.Save(f);
    }
    static async Task Run(bool live){
        Create();await Task.Delay(120);
        var lib=(Library)Get("lib");var nav=(Button[])Get("nav");
        Check(!lib.Shuffle&&lib.Repeat==RepeatMode.Off&&lib.Volume==25,"default player settings");
        var first=MakeTrack("Amber Light",Kind.Studio,"Aster Bay","short");
        var second=MakeTrack("Cloudline");
        var third=MakeTrack("Winter Road",Kind.Studio,"North Coast");
        var fourth=MakeTrack("River Walk",Kind.Acoustic,"Cedar Lane");
        var hidden=MakeTrack("Hillside",Kind.Live);
        var folded=MakeTrack("Low Tide",Kind.Instrumental);
        var missing=new Track{FilePath=GetPath("unavailable.mp3"),Title="Lost Signal",Artist="Aster Bay",Tags=Kind.Studio};
        var link=new Track{VideoUrl="https://youtu.be/QA_ONLY_001",Title="Sample bookmark",Tags=Kind.Studio};
        lib.Items.AddRange(new[]{third,fourth,link,hidden,second,first,folded,missing});
        lib.Hidden=Kind.Live;
        ((HashSet<Kind>)Get("collapsed")).Add(Kind.Instrumental);
        Click(nav[0]);Snap("library");Hit("playAll");
        await WaitTrack(first);
        Check(Order().SequenceEqual(new[]{first,second,third,fourth}),"display order, hidden and collapsed groups, missing files and links");
        Check(!ButtonField("previousButton").IsEnabled,"previous boundary with repeat off");
        await WaitTrack(second);
        Check(Seek().Value<3,"natural end advances without a user action");
        Hit("nextButton");await WaitTrack(third);Hit("previousButton");await WaitTrack(second);
        Seek().Value=5;await Task.Delay(240);Snap("standard");
        Hit("pauseButton");Hit("nextButton");await WaitTrack(third);
        Check((bool)Get("paused")&&!((DispatcherTimer)Get("ticker")).IsEnabled&&Seek().Value<1,"manual next while paused stays paused");
        Hit("previousButton");await WaitTrack(second);Hit("pauseButton");
        Hit("repeatButton");Check(lib.Repeat==RepeatMode.All,"repeat all enabled");
        await OpenQueue();
        var rows=(ListBox)Get("queueRows");
        var choice=(ListBoxItem)rows.ItemContainerGenerator.ContainerFromIndex(3);
        choice.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});
        choice.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.Input.Mouse.PreviewMouseUpEvent});
        await WaitTrack(fourth);
        Check(!((System.Windows.Controls.Primitives.Popup)Get("queuePopup")).IsOpen,"clicking a queue row starts it and closes the popup");
        await OpenQueue();
        rows.SelectedIndex=1;
        rows.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(rows),0,System.Windows.Input.Key.Enter){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
        await WaitTrack(second);
        Check(!((System.Windows.Controls.Primitives.Popup)Get("queuePopup")).IsOpen,"Enter on a selected queue row starts playback");
        Do("JumpToSong",3);await WaitTrack(fourth);
        await EndTrack(first);
        Hit("previousButton");await WaitTrack(fourth);
        Hit("repeatButton");Check(lib.Repeat==RepeatMode.One,"repeat one enabled");
        await EndTrack(fourth);Hit("previousButton");await WaitTrack(third);
        Hit("nextButton");await WaitTrack(fourth);
        Hit("repeatButton");Check(lib.Repeat==RepeatMode.Off&&!ButtonField("nextButton").IsEnabled,"repeat off at final song");
        Seek().Value=Seek().Maximum-.4;await WaitFor(()=>Song()==null,"stops at the end of a pass");
        Click(Find("tracks","Preview "+second.Title));await WaitTrack(second);
        var original=Engine();Hit("shuffleButton");
        Check(lib.Shuffle&&Order()[0]==second&&original==Engine(),"shuffle keeps the current song and playback position");
        var order=Order().ToArray();
        Check(order.Distinct().Count()==4&&order.Contains(first)&&order.Contains(fourth),"shuffle contains each eligible file once");
        Hit("nextButton");Hit("previousButton");await WaitTrack(second);
        Hit("nextButton");await WaitTrack(order[1]);
        Hit("repeatButton");Hit("pauseButton");
        w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(130);Snap("compact");
        Check(Seek().ActualWidth>155&&ButtonField("repeatButton").ActualWidth>=80&&ButtonField("previousButton").IsEnabled,"compact player fits");
        Hit("shuffleButton");Check(Order().SequenceEqual(new[]{first,second,third,fourth})&&Song()==order[1].FilePath,"shuffle off restores normal order");
        Hit("repeatButton");Hit("repeatButton");Hit("stopButton");
        var filter=(TextBox)Get("filter");filter.Text="Aster Bay";
        Click(Find("tracks","Preview "+second.Title));await WaitTrack(second);
        Check(Order().SequenceEqual(new[]{first,second}),"text search limits queue");
        filter.Text="North Coast";Check(Order().Count==2,"browsing does not replace queue");
        Click(nav[3]);Click(nav[4]);await Task.Delay(100);Snap("browse");Check(Song()==second.FilePath,"music continues while browsing");
        Click(nav[0]);filter.Clear();Hit("stopButton");
        var gone=MakeTrack("Blue Drift");
        var bad=MakeTrack("Broken Signal");File.WriteAllText(bad.FilePath,"invalid test file");
        lib.Items.Add(gone);lib.Items.Add(bad);Do("RenderTracks");
        Click(Find("tracks","Preview "+first.Title));await WaitTrack(first);
        File.Move(gone.FilePath,GetPath("moved.mp3"));
        Hit("nextButton");await WaitTrack(second);
        Check(!Order().Contains(gone)&&!Order().Contains(bad),"missing and undecodable files skipped safely");
        Hit("stopButton");
        lib.History.Add(new Result{Title="Done",Path=third.FilePath,Ok=true,Message="Saved"});
        lib.History.Add(new Result{Title="No recording",Ok=false,Message="Skipped"});
        lib.History.Add(new Result{Title="Done",Path=second.FilePath,Ok=true,Message="Saved"});
        Click(nav[2]);Click(Find("history","Preview output"));await WaitTrack(third);
        Check(Order().SequenceEqual(new[]{third,second}),"History uses successful files in displayed order");
        Hit("nextButton");await WaitTrack(second);Click(nav[0]);Hit("stopButton");
        filter.Text="Cloudline";Hit("libraryShuffle");Hit("playAll");await WaitTrack(second);Hit("repeatButton");
        Check(lib.Shuffle&&lib.Repeat==RepeatMode.All&&!ButtonField("nextButton").IsEnabled,"single song queue boundaries");
        await EndTrack(second);
        var volume=(Slider)Get("volume");volume.Value=43;
        Check(Math.Abs(Engine().Volume-.43)<.001,"local volume");
        Hit("muteButton");Check(Engine().IsMuted,"player mute");Hit("muteButton");Check(!Engine().IsMuted,"unmute");
        Hit("muteButton");Hit("stopButton");await Task.Delay(350);
        Check(Song()==null&&Get("playQueue")==null,"Stop clears queue even with repeat enabled");
        w.Close();Create();await Task.Delay(180);lib=(Library)Get("lib");
        Check(lib.Muted&&lib.Volume==43&&lib.Shuffle&&lib.Repeat==RepeatMode.All&&Song()==null,"settings restored without starting audio");
        w.Close();
    }
}
