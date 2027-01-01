using System;
using System.IO;
using System.Windows.Input;
using Popup=System.Windows.Controls.Primitives.Popup;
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
    static ListBox Songs(){return (ListBox)Get("playlistRows");}
    static Playlist Active(){return (Playlist)Get("currentPlaylist");}
    static void ExpectOrder(Playlist p,params Track[] tracks){
        Check(p.Songs.Select(t=>t.FilePath).SequenceEqual(tracks.Select(t=>t.FilePath)),"saved order "+String.Join(", ",tracks.Select(t=>t.Title)));
    }
    static void NameDialog(Action launch,string name,string command,bool duplicate=false){
        bool ran=false;
        w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var pop=Application.Current.Windows.OfType<Window>().First(x=>x!=w);
            pop.Left=-4300;pop.Top=0;
            var field=Children<TextBox>(pop).Single();
            var save=Children<Button>(pop).Single(b=>Label(b)==command);
            field.Text="  ";Check(!save.IsEnabled,"empty name rejected");
            if(duplicate){field.Text=" Road mix ";Check(!save.IsEnabled,"duplicate name rejected without touching the playlist");}
            field.Text=name;ran=true;
            if(command=="Save playlist")Snap("save",pop);
            Click(save);
        }));
        launch();Check(ran,"name dialog completed");
    }

    static Border Row(Track t){
        var check=Children<CheckBox>((StackPanel)Get("tracks")).First(ch=>System.Windows.Automation.AutomationProperties.GetName(ch)=="Select "+t.Title);
        return (Border)LogicalTreeHelper.GetParent(LogicalTreeHelper.GetParent(check));
    }
    static string Name(MenuItem item){return item.Header is TextBlock?((TextBlock)item.Header).Text:item.Header as string;}
    static MenuItem Item(ItemsControl menu,string name){return menu.Items.OfType<MenuItem>().Single(i=>Name(i)==name);}
    static void SnapMenu(string name,FrameworkElement elem){
        elem.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)elem.ActualWidth,(int)elem.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(elem);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var f=File.Create(GetPath(name+".png")))png.Save(f);
    }
    static async Task<ContextMenu> Open(Track t){
        var row=Row(t);var menu=row.ContextMenu;
        var title=Children<TextBlock>(row).First(x=>x.Text==t.Title);
        var opening=(ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),BindingFlags.NonPublic|BindingFlags.Instance,null,new object[]{title,true,7d,5d},null);
        title.RaiseEvent(opening);
        Check(!opening.Handled&&menu.Items.Count==4,"right-click routes from title to song");
        menu.PlacementTarget=row;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen=true;await Task.Delay(90);
        Check(menu.IsOpen&&menu.Items.Count==4,"Library menu for "+t.Title);
        return menu;
    }
    static void Invoke(MenuItem item){
        Check(item.IsEnabled,"available "+Name(item));
        typeof(MenuItem).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(item,null);
    }
    static async Task Choose(Track t,string action,string list=null){
        var menu=await Open(t);
        var item=Item(menu,action);
        if(list!=null){
            item.IsSubmenuOpen=true;await Task.Delay(80);
            Check(item.IsSubmenuOpen,"playlist submenu opens");
            if(list=="Mix_2"){
                SnapMenu("menu",menu);
                SnapMenu("lists",(FrameworkElement)PresentationSource.FromVisual(Item(item,list)).RootVisual);
            }
            item=Item(item,list);
        }
        Invoke(item);await Task.Delay(130);
        Check(!menu.IsOpen,"menu dismissed on choice");
    }
    static void QueueIs(params Track[] order){Check(Order().SequenceEqual(order),"queue "+String.Join(", ",order.Select(t=>t.Title)));}
    static async Task Run(bool live){
        Create();await Task.Delay(125);
        var lib=(Library)Get("lib");var nav=(Button[])Get("nav");
        var a=MakeTrack("Amber Light");var b=MakeTrack("Cloudline");var c=MakeTrack("Winter Road");var d=MakeTrack("Blue River");
        var missing=new Track{Title="Missing",Tags=Kind.Studio,FilePath=GetPath("gone.mp3")};
        lib.Muted=true;lib.Items.AddRange(new[]{a,b,c,d,missing});
        lib.Items.Add(new Track{Title="Bookmark",VideoUrl="https://youtu.be/QA_ONLY_001"});
        a.Selected=true;
        Click(nav[0]);
        Check(!Children<Border>((StackPanel)Get("tracks")).Any(x=>x.ContextMenu!=null&&Children<Button>(x).Any(y=>Label(y)=="Preview Bookmark")),"no queue actions on bookmarks");
        var menu=await Open(missing);
        Check(!Item(menu,"Play next").IsEnabled&&!Item(menu,"Add to queue").IsEnabled,"missing file cannot be queued");
        menu.IsOpen=false;await Task.Delay(100);
        menu=await Open(b);
        var lists=Item(menu,"Add to playlist");
        Check(lists.Items.Count==1,"New playlist available even with no saved lists");
        var create=Item(lists,"New playlist…");
        menu.IsOpen=false;await Task.Delay(100);
        NameDialog(()=>create.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)),"Morning","Create playlist");
        var morning=Active();ExpectOrder(morning,b);
        var other=new Playlist{Name="Mix_2"};lib.Playlists.Add(other);
        await Choose(a,"Add to playlist","Morning");
        ExpectOrder(morning,b,a);Check(Songs().Items.Count==2&&a.Selected,"active playlist updates and selection remains");
        Hit("playPlaylist");await WaitTrack(b);Seek().Value=4;await Task.Delay(220);
        var engine=Engine();var pos=engine.Position;
        menu=await Open(b);
        Check(!Item(menu,"Play next").IsEnabled&&!Item(menu,"Add to queue").IsEnabled&&Item(menu,"Add to playlist").IsEnabled,"current song can still join playlists");
        var present=Item(Item(menu,"Add to playlist"),"Morning");
        Check(present.IsChecked&&!present.IsEnabled,"playlist membership displayed");
        menu.IsOpen=false;await Task.Delay(90);
        await Choose(c,"Play next");QueueIs(b,c,a);
        await Choose(d,"Add to queue");QueueIs(b,c,a,d);
        await Choose(a,"Add to queue");QueueIs(b,c,d,a);
        await Choose(b,"Add to playlist","Mix_2");ExpectOrder(other,b);
        Check(Active()==morning&&lib.CurrentPlaylist=="Morning"&&a.Selected&&!b.Selected,"inactive target preserves selection and active playlist");
        await Choose(d,"Add to playlist","Morning");ExpectOrder(morning,b,a,d);QueueIs(b,c,d,a);
        var disk=Library.Read(dir);ExpectOrder(disk.Playlists[0],b,a,d);ExpectOrder(disk.Playlists[1],b);
        Check(engine==Engine()&&engine.Position>pos&&pos.TotalSeconds>=3.5&&Song()==b.FilePath&&!(bool)Get("paused"),"playing session uninterrupted with advancing position");
        Snap("notice");await EndTrack(c);
        Hit("pauseButton");await Task.Delay(180);
        engine=Engine();pos=engine.Position;
        await Choose(b,"Play next");QueueIs(c,b,d,a);
        await Choose(b,"Add to queue");QueueIs(c,d,a,b);
        await Choose(a,"Play next");QueueIs(c,a,d,b);
        Hit("shuffleButton");Check(Order()[0]==c&&Order()[1]==a,"reserved next survives shuffle");
        Hit("shuffleButton");QueueIs(c,a,d,b);
        Check(engine==Engine()&&Math.Abs((pos-engine.Position).TotalSeconds)<.1&&(bool)Get("paused")&&Song()==c.FilePath,"paused position preserved when moving played items");
        Hit("repeatButton");Hit("repeatButton");
        Hit("pauseButton");await EndTrack(a);await EndTrack(a);
        Check(lib.Repeat==RepeatMode.One,"Play next overrides Repeat One only once");
        Hit("repeatButton");Hit("stopButton");
        await Choose(d,"Add to queue");await WaitTrack(d);QueueIs(d);
        await Choose(b,"Play next");QueueIs(d,b);
        Check((bool)Get("paused")&&Engine().Position.TotalSeconds<.1,"idle queue waits silently");
        Hit("pauseButton");await EndTrack(b);
        Hit("stopButton");w.Close();
    }
}
