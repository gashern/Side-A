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
    static async Task Run(bool live){
        Create();await Task.Delay(100);
        var lib=(Library)Get("lib");
        var path=Path.GetFullPath("work/qa/long.wav");
        var title="Test signal";
        lib.Items.Add(new Track{Title=title,Artist="Side A",FilePath=path});
        lib.History.Add(new Result{Title=title,Path=path,Ok=true,Message="Synthetic audio",When="Today"});
        var nav=(Button[])Get("nav");
        lib.Muted=true;
        var seek=(Slider)Get("seek");var pause=(Button)Get("pauseButton");var stop=(Button)Get("stopButton");
        Click(nav[0]);Click(Find("tracks","Preview "+title));
        var player=(MediaPlayer)Get("player");
        await WaitFor(()=>seek.IsEnabled&&seek.Maximum>10&&seek.Value>0.25,"duration and playback progress");
        Check(Label(pause)=="Pause"&&stop.IsVisible,"pause and stop are available");
        Click(pause);var then=player.Position.TotalSeconds;await Task.Delay(650);
        Check(Label(pause)=="Resume"&&(bool)Get("paused")&&Math.Abs(player.Position.TotalSeconds-then)<0.2,"pause freezes audio position");
        double middle=seek.Maximum/2.0;
        var rail=seek.Template.FindName("PART_Track",seek) as System.Windows.Controls.Primitives.Track;
        Check(rail!=null&&rail.Thumb.ActualWidth>0,"playback thumb rendered");
        var grip=rail.Thumb;
        grip.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
        seek.Value=middle;await Task.Delay(180);
        Check(Math.Abs(player.Position.TotalSeconds-then)<0.3,"drag previews the new time without moving playback yet");
        grip.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(0,0,false){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
        await Task.Delay(300);
        Check(Math.Abs(player.Position.TotalSeconds-middle)<0.4,"seek while paused");
        Check(((TextBlock)Get("time")).Text.Contains(" / "),"position and duration displayed");
        Snap("paused");
        Click(nav[2]);w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(160);
        Check(seek.ActualWidth>155&&stop.IsVisible&&(bool)Get("paused"),"compact width retains seek and buttons in History");
        Click(pause);await WaitFor(()=>seek.Value>middle+0.5,"resume continues from selected position");
        Snap("playing");
        seek.Value=seek.Maximum*.25;await Task.Delay(360);
        Check(Math.Abs(player.Position.TotalSeconds-seek.Maximum*.25)<1.5,"seek while playing");
        Click(pause);Click(Find("history","Resume preview"));await Task.Delay(200);
        Check(!(bool)Get("paused")&&Label(pause)=="Pause","resume from row");
        Click(stop);
        Check(Get("playing")==null&&!seek.IsVisible&&seek.Value==0&&!(bool)Get("paused")&&!((DispatcherTimer)Get("ticker")).IsEnabled,"stop resets footer and timer");
        Click(Find("history","Preview output"));await WaitFor(()=>seek.IsEnabled&&seek.Value>0,"start directly from History");
        seek.Value=seek.Maximum-.55;await WaitFor(()=>Get("playing")==null,"end of file clears player");
        Check(!pause.IsVisible&&!stop.IsVisible,"end returns to ordinary footer");
        Click(nav[0]);Click(Find("tracks","Preview "+title));await WaitFor(()=>seek.IsEnabled,"play again");
        Click(pause);Click(nav[4]);Check(Get("playing")!=null&&seek.IsVisible&&(bool)Get("paused"),"Combined keeps local queue paused until a preview opens");Click(stop);
        Check((string)type.GetMethod("ClockText",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{3671.1})=="1:01:11","long duration format");
        w.Close();
    }
}
