using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
namespace SideA {
partial class MainView {
    TextBox webText;
    readonly StackPanel presets=Stack(true);
    readonly Grid webHost=new Grid();
    readonly Border intro=Box(null);
    WebView2 view;
    Kind? mode=Kind.Studio;
    string lastUrl;
    Button watch,external,back,bookmark,choose;
    FileSystemWatcher watcher;
    DispatcherTimer watchTimer;
    string nextFile;
    DateTime watchUntil;
    UIElement MakeYouTube(){
        var portal=Col(48,46,0,-1,94);
        var tools=Put(portal,Row(0,-1,0,0,0,0));
        back=Put(tools,Btn("",()=>{if(view!=null&&view.CoreWebView2!=null&&view.CoreWebView2.CanGoBack)view.GoBack();},"\uE72B","border","Back"));back.Margin=M(0,0,8);back.Height=41;back.IsEnabled=false;
        webEntry=Put(tools,SearchBox(out webText,"Paste a YouTube link or search for a video",()=>{CloseWeb();lastUrl=null;external.IsEnabled=false;SyncVideo();}),1);
        webText.KeyDown+=(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){Navigate(false);e.Handled=true;}};
        pasteButton=Put(tools,Btn("Paste link",PasteVideo,"\uE77F","border","Read a video URL from the clipboard"),2);
        webGo=Put(tools,Btn("Search",()=>Navigate(false),null,"dark"),3);webGo.Width=86;
        external=Put(tools,Btn("",()=>Navigate(true),"\uE8A7","border","Open in the default browser"),4);
        bookmark=Put(tools,Btn("Save link",Bookmark,"\uE8A4","border","Bookmark a video and choose its category"),5);
        foreach(Button b in new[]{pasteButton,webGo,external,bookmark}){b.Margin=M(8);b.Height=41;}
        webText.TextChanged+=delegate{
            external.IsEnabled=true;lastUrl=null;lastDownloaded=null;ClearStage();
            if(view!=null && Browse.Video(webText.Text)!=null)CloseWeb();
            SyncVideo();
        };
        var row=Put(portal,Row(-1,0,0,0),0,1);Put(row,presets);presets.VerticalAlignment=VerticalAlignment.Center;
        Put(row,Btn("Sort titles",SortedTitles,"\uE8CB","bare","Compare YouTube results with saved version filters"),1);
        tagButton=Put(row,Btn("Match tags",()=>{
            string current=ActiveVideo();
            if(lastDownloaded!=null&&current==lastDownloaded.VideoUrl&&lib.Items.Contains(lastDownloaded)){OpenCatalog(lastDownloaded,null);return;}
            OpenCatalog(null,current??"");
        },"\uE8D6","link","Choose recording tags from Song search"),2);
        choose=Put(row,Btn("Filters",FilterMenu,"\uE71C","bare","Change which versions to include"),3);
        Put(portal,TagStrip(),0,2);
        Put(portal,webHost,0,3);
        var content=Col(-1,55);
        var p=Put(content,Stack());p.HorizontalAlignment=HorizontalAlignment.Center;p.VerticalAlignment=VerticalAlignment.Center;p.MaxWidth=720;
        var art=Put(p,new Artwork(-1,173){HorizontalAlignment=HorizontalAlignment.Center});
        content.SizeChanged+=delegate{
            double size=Math.Min(173,Math.Max(0,(content.ActualHeight-158)/0.62));
            art.Width=size;art.Height=size*0.62;art.Visibility=size<70?Visibility.Collapsed:Visibility.Visible;
        };
        headline=Put(p,Txt("YouTube to MP3",24,Ink,true));headline.HorizontalAlignment=HorizontalAlignment.Center;headline.Margin=M(0,12,0,6);
        explain=Put(p,Hint("",14));explain.TextAlignment=TextAlignment.Center;explain.MaxHeight=68;explain.TextTrimming=TextTrimming.CharacterEllipsis;
        intro.Child=content;Put(webHost,intro);
        var beneath=alternateSources=Put(content,Stack(true),0,1);beneath.HorizontalAlignment=HorizontalAlignment.Center;
        Put(beneath,Txt("Already have an export?",12,Muted)).Margin=M(0,0,8);
        Put(beneath,Btn("Import file",ChooseFiles,"\uE8E5","border")).Margin=M(0,0,8);
        Put(beneath,Btn("Open Studio",()=>OpenSite(Browse.Studio),"\uE8A7","bare","Manage your own uploads in the default browser"));
        watch=Put(beneath,Btn("Watch Downloads",ToggleWatch,null,"bare","Offer to import the next new MP4 for five minutes"));watch.Margin=M(3);
        Put(portal,MakeDownloadPanel(),0,4);
        SyncVideo();
        return portal;
    }
    void FromLibrary(){
        var val=filter.Text;
        if(downloading){ShowPage(1);return;}
        filter.Clear();
        if(Browse.Video(val)!=null){LoadVideo(Browse.Video(val));return;}
        ShowPage(1);webText.Text=val;webText.Focus();
        if(val.Trim().Length>0)Navigate(false);
    }
    void FilterMenu(){
        if(busy||importing){Info("Finish the current operation first.");return;}
        var menu=new ContextMenu{PlacementTarget=choose,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
        foreach(Kind k in Track.Filters){
            var item=new MenuItem{Header="Include "+Track.Label(k).ToLowerInvariant(),IsCheckable=true,IsChecked=(lib.Hidden&k)==0,StaysOpenOnClick=true};
            item.Click+=delegate{
                if(item.IsChecked)lib.Hidden&=~k;else lib.Hidden|=k;
                foreach(var t in lib.Items)if(!t.Visible(lib.Hidden,""))t.Selected=false;
                RefreshPresets();Save();
                Info("Filters saved. Press Search to apply them to a new query.");
            };menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    void Bookmark(){
        if(busy||importing){Info("Finish the current operation first.");return;}
        string url=ActiveVideo();
        if(url==null){Info("Open a video from the results or paste a video URL, then choose Save link.",true);webText.Focus();return;}
        var prev=lib.Items.FirstOrDefault(t=>t.VideoUrl==url);
        var chosen=PreparedTags(url);
        if(chosen!=null&&prev==null){
            var item=new Track{VideoUrl=url};item.SetMetadata(chosen);
            Edit(item,true);if(lib.Items.Contains(item))ClearStage();return;
        }
        if(prev!=null){Edit(prev);return;}
        string title=Browse.Video(webText.Text)!=null?"":webText.Text.Trim();
        Edit(new Track{VideoUrl=url,Title=title},true);
    }
    void WatchLink(Track t){
        string url=Browse.Video(t.VideoUrl);if(url==null||downloading)return;
        ShowPage(1);webText.Text=url;Navigate(false);
    }
    async void Attach(Track t){
        if(busy||importing)return;
        var dlg=new Microsoft.Win32.OpenFileDialog{Title="Attach your own or authorized audio or video",CheckFileExists=true,Filter="Audio and video|"+String.Join(";",Track.Extensions.Select(x=>"*"+x))};
        if(dlg.ShowDialog(this)!=true)return;
        string path=dlg.FileName;
        if(path.StartsWith(@"\\")||!Track.Accepts(path)){Info("Choose a supported file on this computer.",true);return;}
        if(lib.Items.Any(x=>String.Equals(x.FilePath,path,StringComparison.OrdinalIgnoreCase))){Info("That file is already in your library. Remove its existing entry before attaching it here.",true);return;}
        importing=true;RenderTracks();
        try{
            var local=await Task.Run(()=>Encoder.Inspect(path));if(closing)return;
            t.FilePath=path;t.Seconds=local.Seconds;t.Selected=true;
            if(t.Artist=="")t.Artist=local.Artist;
            if(t.Album=="")t.Album=local.Album;
            Save();Info("Local file attached. The selected recording is ready for export.");
        }catch(Exception e){Info(e.Message,true);}
        finally{importing=false;RenderTracks();}
    }
    void RefreshPresets(){
        if(mode.HasValue && (lib.Hidden&mode.Value)!=0)mode=Kind.Studio;
        choose.Content=lib.Hidden==0?"Filters":"Filters  ("+Track.Filters.Count(k=>(lib.Hidden&k)!=0)+" hidden)";
        choose.Foreground=B(lib.Hidden==0?Muted:Rust);
        presets.Children.Clear();
        Put(presets,Txt("Search for",12,Muted,true)).Margin=M(0,0,11);
        foreach(var k in new Kind?[]{Kind.Studio,Kind.Acoustic,Kind.Live,Kind.Cover,Kind.Remix,Kind.Instrumental,null}){
            if(k.HasValue&&(lib.Hidden&k.Value)!=0)continue;
            string name=k.HasValue?Track.Label(k.Value):"All versions";
            var b=Put(presets,Btn(name,()=>{
                if(mode!=k&&Browse.Video(webText.Text)==null)ClearStage();
                mode=k;RefreshPresets();
                if(Browse.Video(webText.Text)!=null){webText.Focus();webText.SelectAll();Info("A link opens one video. Enter an artist or title to search for versions.");}
                else if(webText.Text.Trim()!="")Navigate(false);else webText.Focus();
            },null,mode==k?"light":"bare"));
            b.Padding=M(6,4,6,4);b.MinHeight=29;b.Margin=M(0,0,2);b.ToolTip=String.IsNullOrWhiteSpace(Term(k))?"Search without extra words.":"Search words  "+Term(k);
        }
    }
    string Term(Kind? k){
        string s=k.HasValue?(k==Kind.Studio?"official audio":k.Value.ToString().ToLowerInvariant()):"";
        foreach(var kind in Track.Filters)if((lib.Hidden&kind)!=0)s+=" -"+kind.ToString().ToLowerInvariant();
        return s.Trim();
    }
    void CloseWeb(){
        if(view!=null){var old=view;view=null;webHost.Children.Remove(old);old.Dispose();}
        intro.Visibility=Visibility.Visible;if(back!=null)back.IsEnabled=false;
    }
    async void Navigate(bool outside){
        var target=Browse.Target(webText.Text,Term(mode));
        if(outside&&lastUrl!=null)target=lastUrl;
        if(target==null){Info("Enter an artist, a title or a valid YouTube video link.",true);webText.Focus();return;}
        if(outside){OpenSite(target);return;}
        if(page!=1)return;
        StopPreview();
        var current=view;
        try{
            if(current==null || current.CoreWebView2==null){
                CloseWeb();
                current=new WebView2{CreationProperties=new CoreWebView2CreationProperties{UserDataFolder=Path.Combine(root,"WebView2"),IsInPrivateModeEnabled=true}};
                view=current;Put(webHost,current);
                Info("Opening YouTube…");
                await current.EnsureCoreWebView2Async();
                if(view!=current||closing)return;
                var core=current.CoreWebView2;
                core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
                core.Settings.IsGeneralAutofillEnabled=false;core.Settings.IsPasswordAutosaveEnabled=false;
                core.Settings.IsStatusBarEnabled=false;core.Settings.IsZoomControlEnabled=true;
                current.AllowExternalDrop=false;
                core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                core.DownloadStarting+=(s,e)=>{e.Cancel=true;Info("For your own videos, use Open Studio in the default browser.");};
                core.NavigationStarting+=(s,e)=>{
                    Uri addr;
                    if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out addr)||!Browse.Allowed(addr)){
                        e.Cancel=true;Info("This page opens outside YouTube. Use Browser for sign-in and external sites.",true);
                    }
                };
                core.NewWindowRequested+=(s,e)=>{
                    e.Handled=true;Uri u;
                    if(e.IsUserInitiated && Uri.TryCreate(e.Uri,UriKind.Absolute,out u)&&Browse.Allowed(u))OpenSite(u.AbsoluteUri);
                };
                core.SourceChanged+=(s,e)=>{
                    if(view!=current)return;
                    Uri u;if(Uri.TryCreate(core.Source,UriKind.Absolute,out u)&&Browse.Allowed(u)){lastUrl=u.AbsoluteUri;
                        var currentVideo=ActiveVideo();
                        if(pendingTags!=null&&currentVideo!=null){
                            if(String.IsNullOrEmpty(pendingLink))pendingLink=currentVideo;
                            else if(pendingLink!=currentVideo)ClearStage();
                        }
                        SyncVideo();}
                };
                core.HistoryChanged+=delegate{if(view==current)back.IsEnabled=core.CanGoBack;};
                core.NavigationCompleted+=(s,e)=>{
                    if(view!=current)return;
                    if(e.IsSuccess&&watcher==null)Info("YouTube   •   Open a video to enable Download MP3. Filters adjust your search terms.");
                    else if(!e.IsSuccess&&e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)Info("YouTube is unavailable here. Try Browser.",true);
                };
            }
            intro.Visibility=Visibility.Collapsed;lastUrl=target;SyncVideo();
            current.CoreWebView2.Navigate(target);
        }catch(Exception e){
            if(view==current){CloseWeb();Info("The built-in browser is unavailable. Choose Browser to continue. "+e.Message,true);}
        }
    }
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid r,uint flags,IntPtr token,out IntPtr path);
    string DownloadsPath(){
        Guid g=new Guid("374DE290-123F-4565-9164-39C4925E467B");IntPtr p;
        int hr=SHGetKnownFolderPath(ref g,0,IntPtr.Zero,out p);
        if(hr!=0)Marshal.ThrowExceptionForHR(hr);
        try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);}
    }
    void ToggleWatch(){
        if(watcher!=null){StopWatching();Info("Stopped watching Downloads.");return;}
        if(busy||importing){Info("Finish the current operation first.");return;}
        try{WatchFolder(DownloadsPath());}
        catch(Exception e){StopWatching();Info("Could not watch Downloads. Use Import file. "+e.Message,true);}
    }
    void WatchFolder(string dir){
        if(dir.StartsWith(@"\\"))throw new IOException("Local folders only.");
        var w=watcher=new FileSystemWatcher(dir,"*.mp4"){NotifyFilter=NotifyFilters.FileName,IncludeSubdirectories=false};
        FileSystemEventHandler onNew=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(watcher==w)nextFile=e.FullPath;}));
        watcher.Created+=onNew;watcher.Renamed+=(s,e)=>onNew(s,e);
        watchUntil=DateTime.UtcNow.AddMinutes(5);
        watchTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};watchTimer.Tick+=CheckFile;
        watcher.EnableRaisingEvents=true;watchTimer.Start();
        watch.Content="Stop watching";watch.Foreground=B(Rust);
        Info("Watching Downloads for 5 minutes. You’ll confirm the new MP4 before it’s converted.");
    }
    void StopWatching(){
        if(watcher!=null){watcher.Dispose();watcher=null;}
        if(watchTimer!=null){watchTimer.Stop();watchTimer=null;}
        nextFile=null;
        if(watch!=null){watch.Content="Watch Downloads";watch.Foreground=B(Ink);}
    }
    async void CheckFile(object sender,EventArgs e){
        if(DateTime.UtcNow>watchUntil){StopWatching();Info("Watch expired. Add your exported MP4 with Import file.");return;}
        if(nextFile==null||busy||importing)return;
        string p=nextFile;
        try{using(var f=File.Open(p,FileMode.Open,FileAccess.Read,FileShare.None)){if(f.Length==0)return;}}
        catch(IOException){return;}catch(UnauthorizedAccessException){return;}
        StopWatching();
        if(MessageBox.Show(this,"Convert this MP4 you own or have permission to use?\n\n"+p+"\n\nSave a "+lib.Bitrate+" kbps MP3 in "+lib.Output+"?","New MP4 in Downloads",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){Info("Skipped the new file.");return;}
        var t=lib.Items.FirstOrDefault(x=>String.Equals(x.FilePath,p,StringComparison.OrdinalIgnoreCase));
        if(t==null){
            importing=true;try{t=await Task.Run(()=>Encoder.Inspect(p));if(closing)return;lib.Items.Add(t);}
            catch(Exception ex){Info(ex.Message,true);return;}
            finally{importing=false;}
        }
        foreach(var x in lib.Items)x.Selected=false;
        t.Selected=true;filter.Clear();ShowPage(0);Save();
        if(!t.Visible(lib.Hidden,"")){t.Selected=false;Info("The new MP4 is hidden by your filters. Enable its category to export.",true);return;}
        StartExport();
    }
}
}
