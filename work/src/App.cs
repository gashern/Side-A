using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
[assembly:AssemblyTitle("Side A")]
[assembly:AssemblyDescription("Personal audio library and MP3 converter")]
[assembly:AssemblyVersion("0.9.0.0")]
namespace SideA {
class Program {
    [STAThread] static void Main(string[] args){
        using(var instance=new Mutex(false,@"Local\SideA.Preview.08A37.01")){
            try{if(!instance.WaitOne(0)){MessageBox.Show("Side A is already open. Drop files into the existing window.","Side A");return;}}catch(AbandonedMutexException){}
            try{
                MainView.SetCurrentProcessExplicitAppUserModelID(MainView.DesktopId);
                var app=new Application();
                using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme"))app.Resources=(ResourceDictionary)XamlReader.Load(s);
                var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Side A");
                var win=new MainView(dir);
                if(args.Length!=0)win.Loaded+=delegate {
                    if(args.Length==1&&args[0]=="--combined")win.ShowPage(4);
                    else if(args.Length==1&&args[0]=="--library")win.ShowPage(0);
                    else if(args.Length==1 && Browse.Video(args[0])!=null)win.OpenVideo(args[0]);else win.Import(args);
                };
                app.Run(win);
            }catch(Exception e){MessageBox.Show("Side A couldn't start. "+e.GetBaseException().Message,"Side A");}
            finally{instance.ReleaseMutex();}
        }
    }
}
partial class MainView:Window {
    const string Ink="#212421", Muted="#646863",Faint="#747973",Line="#E0E1DB",Paper="#F6F5F1",White="#FFFFFF",Hot="#FA6038",Rust="#BB3918", Peach="#FFE7DE",Green="#156447";
    static readonly Dictionary<string,Brush> palette=new Dictionary<string,Brush>();
    static Brush B(string s){
        if(!palette.ContainsKey(s)){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));b.Freeze();palette[s]=b;}return palette[s];
    }
    static Thickness M(double x,double y=0,double r=0,double b=0){return new Thickness(x,y,r,b);}
    static T Put<T>(Panel p,T o,int col=0,int row=0)where T:UIElement{Grid.SetColumn(o,col);Grid.SetRow(o,row);p.Children.Add(o);return o;}
    static Grid Cells(bool cols,params double[] sizes){
        var g=new Grid();
        foreach(double n in sizes){
            var unit=n==0?GridLength.Auto:n<0?new GridLength(-n,GridUnitType.Star):new GridLength(n);
            if(cols)g.ColumnDefinitions.Add(new ColumnDefinition{Width=unit});else g.RowDefinitions.Add(new RowDefinition{Height=unit});
        }return g;
    }
    static Grid Row(params double[] c){return Cells(true,c);}
    static Grid Col(params double[] c){return Cells(false,c);}
    static StackPanel Stack(bool horiz=false){return new StackPanel{Orientation=horiz?Orientation.Horizontal:Orientation.Vertical};}
    static Border Box(UIElement child,string bg=White,string line=Line,double radius=12,double padding=0){
        return new Border{Child=child,Background=B(bg),BorderBrush=B(line),BorderThickness=new Thickness(line=="Transparent"?0:1),CornerRadius=new CornerRadius(radius),Padding=new Thickness(padding)};
    }
    static TextBlock Txt(string s,double size=14,string color=Ink,bool bold=false){
        return new TextBlock{Text=s,FontFamily=new FontFamily("Segoe UI"),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,FontSize=size,Foreground=B(color),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    static TextBlock Hint(string s,double size=13){
        var t=Txt(s,size,Muted);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;return t;
    }
    static TextBlock Glyph(string s,double size=16){
        return new TextBlock{Text=s,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,FontWeight=FontWeights.Normal};
    }
    static Button Btn(string title,Action act,string icon=null,string mode="bare",string tip=null){
        var b=new Button{MinHeight=32,VerticalAlignment=VerticalAlignment.Center};
        if(icon==null)b.Content=title;
        else{
            var p=Stack(true);Put(p,Glyph(icon));if(title!="")Put(p,new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,Margin=M(8)});else b.Padding=new Thickness(8,6,8,6);
            b.Content=p;
        }
        if(mode=="dark"){b.Background=B(Ink);b.Foreground=B(White);}
        if(mode=="hot"){b.Background=B(Hot);b.Foreground=B("#241610");}
        if(mode=="border"){b.Background=B(White);b.BorderBrush=B("#D6D7D0");}
        if(mode=="light"){b.Background=B(Peach);b.Foreground=B(Rust);}
        if(mode=="link")b.Foreground=B(Rust);
        if(tip!=null)b.ToolTip=tip;
        System.Windows.Automation.AutomationProperties.SetName(b,title==""?tip??"Action":title);
        if(act!=null)b.Click+=delegate{act();};
        return b;
    }
    static void Separate(Panel p,double space=15){
        Put(p,new Border{Height=1,Margin=M(0,space,0,space),Background=B(Line)});
    }
    static Grid SearchBox(out TextBox field,string placeholder,Action clear=null){
        var g=new Grid{Height=42};var f=new TextBox{Padding=M(38,4,36,4),MaxLength=1024,AllowDrop=false};
        field=Put(g,f);
        var icon=Put(g,Glyph("\uE721",16));icon.HorizontalAlignment=HorizontalAlignment.Left;icon.Margin=M(14);icon.Foreground=B(Muted);icon.IsHitTestVisible=false;
        var hint=Put(g,Txt(placeholder,14,Faint));hint.Margin=M(40,0,35);hint.IsHitTestVisible=false;
        var x=Put(g,Btn("",()=>{f.Text="";if(clear!=null)clear();f.Focus();},"\uE711","bare","Clear search"));x.HorizontalAlignment=HorizontalAlignment.Right;x.Visibility=Visibility.Collapsed;x.Margin=M(0,0,5);
        f.TextChanged+=delegate{hint.Visibility=f.Text==""?Visibility.Visible:Visibility.Collapsed;x.Visibility=f.Text!=""?Visibility.Visible:Visibility.Collapsed;};
        System.Windows.Automation.AutomationProperties.SetName(f,placeholder);
        return g;
    }
    readonly string root;
    readonly Library lib;
    readonly Grid pages=new Grid();
    readonly Button[] nav=new Button[5];
    readonly Border[] bars=new Border[5];
    readonly TextBlock status=Txt("",13,Muted);
    readonly Button add,folder;
    int page;
    bool busy,importing,closing;
    CancellationTokenSource stop;
    bool firstError=true,lastSaveOk=true;
    internal MainView(string dataFolder){
        root=dataFolder;
        lib=Library.Read(root);
        RestoreAutoList();
        if(String.IsNullOrWhiteSpace(lib.Output))lib.Output=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"Side A");
        Title="Side A  ·  Personal audio  ·  0.9.0";Width=1150;Height=780;MinWidth=985;MinHeight=648;
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-16);Height=Math.Min(Height,SystemParameters.WorkArea.Height-16);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=B(Paper);FontFamily=new FontFamily("Segoe UI");UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Mark"))Icon=new IconBitmapDecoder(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
        var main=Col(73,-1,0);main.Background=B(Paper);Content=main;
        var header=Row(0,0,0,-1,0,0);header.Margin=M(30,0,30);
        var hb=Put(main,Box(header,White,Line,0));hb.BorderThickness=M(0,0,0,1);
        Put(header,new Artwork(-2,36){VerticalAlignment=VerticalAlignment.Center});
        var brand=Put(header,Txt("Side A",23,Ink,true),1);brand.FontWeight=FontWeights.Bold;brand.Margin=M(10,0,38);
        var menus=Put(header,Stack(true),2);
        foreach(int i in new[]{0,1,3,4,2}){
            int index=i;var part=Put(menus,new Grid{Margin=M(0,0,4)});
            nav[i]=Put(part,Btn(new[]{"Library","YouTube","History","Song search","Combined"}[i],()=>ShowPage(index),new[]{"\uE8F1","\uE714","\uE81C","\uE8D6","\uE721"}[i]));
            nav[i].FontSize=14;nav[i].Height=42;nav[i].Padding=M(9,7,9,7);
            bars[i]=Put(part,new Border{Background=B(Hot),Height=3,VerticalAlignment=VerticalAlignment.Bottom,Margin=M(9,0,9)});
        }
        folder=Put(header,Btn("Add folder",AddFolder,"\uE8B7","border","Import supported files from a folder"),4);folder.Height=38;folder.Margin=M(0,0,10);
        add=Put(header,Btn("Add files",ChooseFiles,"\uE710","hot","Add local audio or video   Ctrl+O"),5);add.Height=38;add.Padding=M(16,6,16,6);
        Put(main,pages,0,1);pages.Margin=M(30,24,30,20);
        Put(pages,MakeLibrary());Put(pages,MakeYouTube());Put(pages,MakeHistory());Put(pages,MakeCatalog());Put(pages,MakeCombined());Put(main,MakeFooter(),0,2);
        ShowPage(1);Info("Ready   •   Paste a video link to get started.");
        Loaded+=delegate{if(page==1)webText.Focus();};
        AllowDrop=true;
        PreviewDragOver+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=busy||importing?DragDropEffects.None:DragDropEffects.Copy;e.Handled=true;}};
        PreviewDrop+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Handled=true;Import((string[])e.Data.GetData(DataFormats.FileDrop));}};
        PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape&&songDrag!=null){CancelSongDrag();e.Handled=true;return;}
            if(HandlePlaybackKey(e)){e.Handled=true;return;}
            if(e.Key==Key.F1){e.Handled=true;QuickHelp();return;}
            if(Keyboard.Modifiers==ModifierKeys.Control){
                if(e.Key==Key.O){ChooseFiles();e.Handled=true;}
                else if(e.Key==Key.L && page==4){e.Handled=true;OpenAutoList(null);}
                else if(e.Key==Key.F){if(page==4){combinedText.Focus();combinedText.SelectAll();}else if(page==3){song.Focus();song.SelectAll();}else if(page==1){webText.Focus();webText.SelectAll();}else{ShowPage(0);filter.Focus();filter.SelectAll();}e.Handled=true;}
                else if(e.Key==Key.Enter && page==0 && !busy){if(Browse.Video(filter.Text)!=null){FromLibrary();DownloadVideo(ActiveVideo());}else StartExport();e.Handled=true;}
                else if(e.Key==Key.Enter && page==4 && !busy){StartCombined();e.Handled=true;}
                else if(e.Key==Key.Enter && page==1 && !busy){DownloadVideo(ActiveVideo());e.Handled=true;}
            }
        };
        Closing+=OnClosing;
    }
    void OnClosing(object sender,CancelEventArgs args){
        if(busy){args.Cancel=true;if(MessageBox.Show(this,"Cancel the remaining exports and close? Completed files will stay in your output folder.","Export in progress",MessageBoxButton.YesNo)==MessageBoxResult.Yes){closing=true;stop.Cancel();}return;}
        if(autoWindow!=null)RememberAutoList();
        songNoticeTimer.Stop();CancelSongDrag();closing=true;LeaveCombined();StopLookup();StopPreview();StopWatching();CloseWeb();Save();
    }
    void Info(string text,bool warn=false){status.Text=text;status.ToolTip=text;status.Foreground=B(warn?Rust:Muted);}
    void Save(){
        try{lib.Save(root);lastSaveOk=true;}
        catch(Exception e){lastSaveOk=false;Info("Could not save changes. "+e.Message,true);if(firstError){firstError=false;MessageBox.Show(autoWindow!=null&&autoWindow.IsVisible?(Window)autoWindow:this,status.Text,"Side A");}}
    }
    internal void ShowPage(int index){
        if(page==4&&index!=4)LeaveCombined();
        page=index;
        pages.Margin=index==4?M(26,12,26,6):M(30,24,30,20);
        for(int i=0;i<nav.Length;i++){
            bool active=index==i;
            nav[i].Foreground=B(active?Ink:Muted);bars[i].Visibility=active?Visibility.Visible:Visibility.Collapsed;
            pages.Children[i].Visibility=active?Visibility.Visible:Visibility.Collapsed;
        }
        if(index!=1)CloseWeb();else{RefreshPresets();SyncVideo();}
        if(index==0){
            RenderFilters();RenderTracks();
            if(!busy&&!importing)Info("Right-click a song to play it next, add it to the queue or choose a playlist.");
        }
        if(index==2)RenderHistory();
        if(index==3)EnterCatalog();else StopLookup();
        if(index==4)EnterCombined();
        UpdateFooterLayout();
    }
    void OpenSite(string url){
        Uri u;
        if(Uri.TryCreate(url,UriKind.Absolute,out u)&&(Browse.Allowed(u)||url==Browse.Studio))
            try{Process.Start(new ProcessStartInfo(u.AbsoluteUri){UseShellExecute=true});}
            catch(Exception ex){Info(ex.Message,true);}
    }
    void OpenDirectory(string path){
        try{
            if(!Directory.Exists(path))throw new DirectoryNotFoundException("The folder is no longer available.");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+Path.GetFullPath(path)+"\""){UseShellExecute=false});
        }catch(Exception e){Info(e.Message,true);}
    }
    string PickFolder(string heading,string start){
        using(var f=new System.Windows.Forms.FolderBrowserDialog{Description=heading,SelectedPath=Directory.Exists(start)?start:"",ShowNewFolderButton=true}){
            if(f.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return null;
            if(f.SelectedPath.StartsWith(@"\\")){Info("Select a local folder.",true);return null;}
            return f.SelectedPath;
        }
    }
    void AddFolder(){
        if(importing||busy)return;string p=PickFolder("Add audio and video from this folder (top level only)","");
        if(p!=null)Import(new[]{p});
    }
    void ChooseFiles(){
        if(importing||busy)return;
        var dlg=new OpenFileDialog{Title="Add authorized audio and video",Multiselect=true,CheckFileExists=true,Filter="Audio and video|"+String.Join(";",Track.Extensions.Select(e=>"*"+e))+"|All files|*.*"};
        if(dlg.ShowDialog(this)==true)Import(dlg.FileNames);
    }
    internal async void Import(string[] sources){
        if(importing||busy||sources==null)return;
        importing=true;add.IsEnabled=folder.IsEnabled=false;
        ShowPage(0);filter.Clear();UpdateExport();
        try{
            var list=await Task.Run(()=>{
                var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(string path in sources){
                    var p=Path.GetFullPath(path);
                    if(p.StartsWith(@"\\"))continue;
                    if(Directory.Exists(p)){
                        foreach(var f in Directory.EnumerateFiles(p))if(Track.Accepts(f))files.Add(f);
                    }else if(Track.Accepts(p)&&File.Exists(p))files.Add(p);
                }return files;
            });
            if(!list.Any()){Info("No supported local media found. Try MP4, M4A, WAV, MOV or FLAC.",true);return;}
            var index=lib.Items.Where(t=>!t.IsLink).ToDictionary(t=>t.FilePath,StringComparer.OrdinalIgnoreCase);
            int done=0,hidden=0;
            foreach(var path in list){
                if(closing)return;
                Info("Reading "+(++done)+" of "+list.Count+"   •   "+Path.GetFileName(path));
                Track t;
                if(!index.TryGetValue(path,out t)){
                    t=await Task.Run(()=>Encoder.Inspect(path));if(closing)return;
                    lib.Items.Add(t);
                }
                t.Selected=t.Visible(lib.Hidden,"");
                if(!t.Selected)hidden++;
                collapsed.Remove(t.Group);
            }
            Info((done-hidden)+" of "+done+" selected."+(hidden>0?"   "+hidden+" hidden by your filters.":"   Use the pencil to adjust tags or categories."));
            Save();
        }catch(Exception e){Info("Couldn't add the files. "+e.Message,true);}
        finally{importing=false;add.IsEnabled=folder.IsEnabled=true;RenderTracks();SyncVideo();}
    }
}
}
