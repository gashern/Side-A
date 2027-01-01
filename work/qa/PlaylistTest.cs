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
    static T VisualChild<T>(DependencyObject parent)where T:DependencyObject{
        var candidate=parent as T;if(candidate!=null)return candidate;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var found=VisualChild<T>(VisualTreeHelper.GetChild(parent,i));if(found!=null)return found;
        }
        return null;
    }
    static ListBoxItem Row(ListBox list,int index){
        list.ScrollIntoView(list.Items[index]);list.UpdateLayout();return (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index);
    }
    static void Drag(ListBox list,int from,int target,bool below,Track external=null){
        FrameworkElement source;
        if(external==null)source=Row(list,from);
        else{
            var b=Find("tracks","Preview "+external.Title);
            source=(FrameworkElement)LogicalTreeHelper.GetParent(LogicalTreeHelper.GetParent(b));
        }
        source.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent});
        var drag=Get("songDrag");
        Check(drag!=null,"pointer down starts drag capture");
        Do("StartSongDrag",drag);
        var row=Row(list,target);
        Point targetPoint=row.TranslatePoint(new Point(70,below?row.ActualHeight-6:6),list);
        Do("ShowSongDrop",drag,targetPoint);
        Check((string)row.Tag==(below?"Below":"Above"),"insertion mark hits correct edge");
        Do("FinishSongDrag",drag);
        Check(Get("songDrag")==null,"drag capture cleared");
    }
    static async Task Run(bool live){
        Create();await Task.Delay(120);
        var lib=(Library)Get("lib");var nav=(Button[])Get("nav");
        Track a=MakeTrack("Amber Light"),b=MakeTrack("Cloudline"),c=MakeTrack("Winter Road"),d=MakeTrack("Blue River",Kind.Acoustic,"Alder");
        var hidden=MakeTrack("Snowfall",Kind.Live);
        lib.Hidden=Kind.Live;lib.Muted=true;
        lib.Items.AddRange(new[]{c,d,a,b,hidden});
        lib.Items.Add(new Track{Title="Bookmark",VideoUrl="https://youtu.be/QA_ONLY_001"});
        lib.AutoList=new SavedQueue{Draft="Offline test draft"};
        a.Selected=c.Selected=true;
        Click(nav[0]);
        Check(ButtonField("emptyCreate").IsVisible,"playlists available in Library");
        Hit("exportTab");w.UpdateLayout();await Task.Delay(60);Snap("export");Check(ButtonField("export").IsVisible,"MP3 export remains available");
        Hit("playlistsTab");
        NameDialog(()=>Hit("emptyCreate"),"  Road Mix  ","Create playlist");
        Check(Active().Name=="Road Mix"&&lib.Playlists.Count==1,"playlist named and persisted");
        ExpectOrder(Active(),a,c);
        b.Selected=true;Do("UpdateExport");Hit("addSongs");ExpectOrder(Active(),a,c,b);
        Hit("addSongs");Check(Active().Songs.Count==3,"duplicate additions ignored");
        w.UpdateLayout();Snap("created");
        Drag(Songs(),0,2,true);ExpectOrder(Active(),c,b,a);
        Drag(Songs(),2,1,false);ExpectOrder(Active(),c,a,b);
        Drag(Songs(),0,1,false,d);ExpectOrder(Active(),c,d,a,b);
        ExpectOrder(Library.Read(dir).Playlists[0],c,d,a,b);
        Hit("playPlaylist");await WaitTrack(c);
        Check(Order().SequenceEqual(new[]{c,d,a,b}),"playlist starts in custom order");
        Hit("nextButton");await WaitTrack(d);
        var player=Engine();
        Drag(Songs(),1,2,true);ExpectOrder(Active(),c,a,d,b);
        Check(Engine()==player&&Song()==d.FilePath&&Order()[1]==d,"editing a saved list does not change the active queue");
        Snap("playlist");
        Hit("shuffleButton");Hit("pauseButton");Seek().Value=4;await Task.Delay(250);
        var original=Order().ToList();var keep=original[0];
        await OpenQueue();var rows=(ListBox)Get("queueRows");
        Drag(rows,0,2,true);
        Check(((Popup)Get("queuePopup")).IsOpen,"queue remains open after drag");
        Check(Engine()==player&&Song()==keep.FilePath&&Math.Abs(player.Position.TotalSeconds-4)<.45&&(bool)Get("paused"),"moving current song keeps audio, position and pause");
        Check(Order().SequenceEqual(new[]{original[1],original[2],keep,original[3]}),"queue order changed");
        var queue=Order().ToArray();
        NameDialog(()=>Hit("saveQueueButton"),"Evening Drive","Save playlist",true);
        Check(lib.Playlists.Count==2&&Active().Name=="Evening Drive","full queue saved under a second name");
        ExpectOrder(Active(),queue);ExpectOrder(lib.Playlists[0],c,a,d,b);
        Check(Song()==keep.FilePath&&Engine()==player,"saving queue does not interrupt playback");
        Hit("nextButton");await WaitTrack(queue[3]);
        Hit("previousButton");await WaitTrack(keep);
        Hit("stopButton");Hit("libraryShuffle");
        NameDialog(()=>Do("PromptPlaylist",null,true,false),"Late Shift","Rename",true);
        Check(Active().Name=="Late Shift"&&lib.CurrentPlaylist=="Late Shift","rename and remembered playlist");
        w.Width=w.MinWidth;w.Height=w.MinHeight;await Task.Delay(100);Snap("compact");
        w.Close();Create();await Task.Delay(150);nav=(Button[])Get("nav");lib=(Library)Get("lib");Click(nav[0]);
        Check(lib.Playlists.Count==2&&Active().Name=="Late Shift"&&Song()==null,"restart restores playlists without starting audio");
        ExpectOrder(Active(),queue);ExpectOrder(lib.Playlists[0],c,a,d,b);
        Check(lib.AutoList.Draft=="Offline test draft","download list stays independent");
        Hit("playPlaylist");await WaitTrack(queue[0]);await EndTrack(queue[1]);Hit("stopButton");
        var remove=VisualChild<Button>(Row(Songs(),1));Click(remove);
        Check(Active().Songs.Count==3&&File.Exists(queue[1].FilePath)&&lib.Items.Count==6,"remove only changes playlist");
        Check(lib.Playlists[0].Songs.Count==4,"first playlist still intact");
        Hit("playlistPicker");await Task.Delay(80);
        var menu=ButtonField("playlistPicker").ContextMenu;
        ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));menu.IsOpen=false;
        Check(Active().Name=="Road Mix"&&Library.Read(dir).CurrentPlaylist=="Road Mix","picker switches saved lists");
        w.UpdateLayout();
        var item=Row(Songs(),0);
        item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent});
        item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseUpEvent});
        await WaitTrack(c);Hit("stopButton");
        Check(Get("songDrag")==null,"simple click starts playlist track and releases capture");
        foreach(var entry in lib.Items)entry.Selected=false;
        Do("RenderTracks");
        NameDialog(()=>Hit("createPlaylist"),"Blank list","Create playlist");
        Check(Active().Songs.Count==0&&!ButtonField("playPlaylist").IsEnabled,"empty list supported");
        w.Close();
    }
}
