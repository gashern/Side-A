using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SideA {
partial class MainView {
    readonly StackPanel tracks=Stack(),options=Stack(true);
    readonly ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly HashSet<Kind> collapsed=new HashSet<Kind>();
    readonly TextBlock count=Txt("",13,Muted);
    TextBox filter;
    Button select,remove;
    List<Track> VisibleItems(){
        return lib.Items.Where(t=>t.Visible(lib.Hidden,filter.Text)).OrderBy(t=>Array.IndexOf(Track.Groups,t.Group)).ThenBy(t=>t.Artist).ThenBy(t=>t.Title).ToList();
    }
    List<Track> Selected(){return VisibleItems().Where(t=>!t.IsLink&&t.Selected).ToList();}
    UIElement MakeLibrary(){
        var two=Row(-1,24,316);
        var left=Put(two,Col(42,55,49,-1)); 
        var head=Put(left,Row(0,-1,0,0,0,0));
        var title=Put(head,Txt("Library",29,Ink,true));title.FontWeight=FontWeights.Bold;
        Put(head,count,1);count.Margin=M(13,6);
        playAll=Put(head,Btn("Play all",PlayLibrary,"\uE768","dark","Play the visible files from the beginning"),2);
        playAll.Margin=M(4,0,5);playAll.Height=35;
        libraryShuffle=Put(head,Btn("",ToggleShuffle,"\uE8B1","border","Shuffle"),3);
        libraryShuffle.Height=35;libraryShuffle.Width=36;libraryShuffle.Padding=M(0);libraryShuffle.Margin=M(0,0,4);
        select=Put(head,Btn("Select all",()=>{var set=VisibleItems().Where(t=>!t.IsLink).ToList();bool yes=!set.All(t=>t.Selected);foreach(var t in set)t.Selected=yes;RenderTracks();}),4);
        remove=Put(head,Btn("",RemoveSelected,"\uE74D","bare","Remove selected entries from the library"),5);
        var search=Put(left,Row(-1,0),0,1);
        Put(search,SearchBox(out filter,"Search your files or paste a YouTube link"));
        var web=Put(search,Btn("YouTube",FromLibrary,"\uE8A7","border","Search YouTube with the text on the left"),1);web.Margin=M(9);web.Height=42;
        filter.TextChanged+=delegate{scroll.ScrollToTop();RenderTracks();};
        filter.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){if(Browse.Video(filter.Text)!=null||!VisibleItems().Any())FromLibrary();e.Handled=true;}};
        Put(left,options,0,2);options.VerticalAlignment=VerticalAlignment.Center;
        scroll.Content=tracks;scroll.CanContentScroll=false;
        Put(left,scroll,0,3);scroll.Margin=M(0,7);
        Put(two,MakeLibraryTools(),2);
        AddSongNotice(two);
        return two;
    }
    void RenderFilters(){
        options.Children.Clear();
        var ic=Put(options,Glyph("\uE71C",15));ic.Foreground=B(Muted);ic.Margin=M(0,0,11);ic.ToolTip="Show these recording types. Studio is always first.";
        foreach(var kind in Track.Filters){
            var on=(lib.Hidden&kind)==0;
            var c=Put(options,Btn(Track.Label(kind),()=>{
                lib.Hidden^=kind;
                foreach(var t in lib.Items)if(!t.Visible(lib.Hidden,""))t.Selected=false;
                Save();RenderFilters();RenderTracks();
                Info(Track.Label(kind)+(on?" hidden.":" shown.")+"   •   Filter preferences saved.");
            },on?"\uE73E":"\uE710",on?"light":"border",(on?"Hide ":"Show ")+Track.Label(kind).ToLowerInvariant()+" recordings"));
            c.Margin=M(0,0,6);c.Padding=M(8,5,9,5);c.FontSize=12;c.MinHeight=30;
            if(!on)c.Foreground=B(Muted);
        }
    }
    void LoadExamples(){
        if(busy||importing)return;
        try{Import(Samples.Create(root).ToArray());}
        catch(Exception e){Info(e.Message,true);}
    }
    void RenderTracks(){
        if(filter==null || namePreview==null)return;
        if(page==0)RenderPlaylist();
        var list=VisibleItems();
        playAll.IsEnabled=list.Any(t=>!t.IsLink&&!collapsed.Contains(t.Group)&&File.Exists(t.FilePath));
        bool all=list.Any()&&list.All(t=>t.Selected||t.IsLink);
        count.Text=list.Count+(list.Count==1?" recording":" recordings")+(lib.Items.Count>list.Count?"   •   "+(lib.Items.Count-list.Count)+" hidden":"");
        select.Content=all?"Deselect all":"Select all";select.Visibility=list.Any(t=>!t.IsLink)?Visibility.Visible:Visibility.Collapsed;
        remove.Visibility=list.Any(t=>t.Selected)?Visibility.Visible:Visibility.Collapsed;
        remove.IsEnabled=select.IsEnabled=options.IsEnabled=!busy&&!importing;
        tracks.Children.Clear();trackIndicators.Clear();
        if(!list.Any()){
            bool empty=!lib.Items.Any()&&filter.Text=="";
            var box=Stack();box.HorizontalAlignment=HorizontalAlignment.Center;box.Margin=M(12,23,12,24);
            Put(box,new Artwork(-1,192){HorizontalAlignment=HorizontalAlignment.Center});
            var h=Put(box,Txt(empty?"Drop audio or video here":"No matching recordings",21,Ink,true));h.HorizontalAlignment=HorizontalAlignment.Center;h.Margin=M(0,17,0,5);
            var hint=Put(box,Hint(empty?"MP4, MOV, WAV, M4A, FLAC and more":"Try another search or turn a category back on."));hint.HorizontalAlignment=HorizontalAlignment.Center;
            var buttons=Put(box,Stack(true));buttons.HorizontalAlignment=HorizontalAlignment.Center;buttons.Margin=M(0,20,0,0);
            if(empty){
                var choose=Put(buttons,Btn("Choose files",ChooseFiles,"\uE8E5","dark"));choose.Height=38;
                Put(buttons,Btn("Load test tones",LoadExamples,"\uE9D9","border","Create seven short test tones to try categories and MP3 export")).Margin=M(10);
            }else{
                if(filter.Text!="")Put(buttons,Btn(Browse.Video(filter.Text)!=null?"Prepare MP3":"Search YouTube",FromLibrary,"\uE8A7","dark"));
                Put(buttons,Btn("Reset filters",()=>{lib.Hidden=0;filter.Clear();Save();RenderFilters();RenderTracks();},null,"border")).Margin=M(9);
            }
            Put(tracks,Box(box,White,Line,14));
        }else{
            foreach(var grp in list.GroupBy(t=>t.Group)){
                var k=grp.Key;
                var section=Put(tracks,Row(0,-1,0));section.Margin=M(0,0,0,6);
                bool shut=collapsed.Contains(k);
                var sectionBtn=Put(section,Btn(Track.Label(k)+"   "+grp.Count(),()=>{if(!collapsed.Add(k))collapsed.Remove(k);RenderTracks();},shut?"\uE76C":"\uE70D","bare","Expand or collapse "+Track.Label(k)));
                sectionBtn.Padding=M(1,3,6,3);sectionBtn.FontSize=14;sectionBtn.MinHeight=28;
                if(k==Kind.Studio)Put(section,Txt("Studio first",12,Rust,true),2).Margin=M(0,0,8);
                if(shut)continue;
                var rows=Stack();
                foreach(var t in grp){
                    if(rows.Children.Count>0)Put(rows,new Border{Height=1,Background=B("#EDEDE9"),Margin=M(13,0,13)});
                    Put(rows,TrackRow(t));
                }
                Put(tracks,Box(rows,White,Line,10)).Margin=M(0,0,4,12);
            }
        }
        UpdateExport();
    }
    UIElement TrackRow(Track t){
        var row=Row(34,53,-1,t.IsLink?158:56,42,38,40);row.Height=66;row.Margin=M(15,0,10);
        if(t.IsLink){
            var link=Put(row,Glyph("\uE71B",16));link.Foreground=B(Rust);link.ToolTip=t.VideoUrl;link.HorizontalAlignment=HorizontalAlignment.Left;
        }else{
            var check=Put(row,new CheckBox{IsChecked=t.Selected,VerticalAlignment=VerticalAlignment.Center,IsEnabled=!busy&&!importing,ToolTip="Select for a playlist or MP3 export"});
            System.Windows.Automation.AutomationProperties.SetName(check,"Select "+t.Title);
            check.Click+=delegate{t.Selected=check.IsChecked==true;UpdateExport();};
        }
        Put(row,new Artwork(Array.IndexOf(Track.Groups,t.Group),42){VerticalAlignment=VerticalAlignment.Center},1);
        var desc=Put(row,Stack(),2);desc.VerticalAlignment=VerticalAlignment.Center;desc.Margin=M(0,0,6);desc.ToolTip=t.IsLink?t.VideoUrl:t.FilePath;
        var name=Put(desc,Txt(t.Title,14,Ink,true));
        string meta=(t.Artist!=""?t.Artist+"   ·   ":"")+(t.IsLink?"YouTube link":Path.GetExtension(t.FilePath).TrimStart('.').ToUpperInvariant());
        if(t.Tags!=t.Group)meta+="   ·   "+t.Tags.ToString();
        if(!String.IsNullOrEmpty(t.RecordingId))meta+="   ·   MusicBrainz";
        if(!t.IsLink&&!File.Exists(t.FilePath))meta+="   ·   File missing";
        Put(desc,Txt(meta,12,Muted)).Margin=M(0,2);
        if(t.IsLink){
            var actions=Put(row,Stack(true),3);
            var fromUrl=Put(actions,Btn("Get MP3",()=>OpenVideo(t.VideoUrl),"\uE896","light","Choose MP3 settings for this video"));
            var attach=Put(actions,Btn("",()=>Attach(t),"\uE723","border","Attach an authorized local file"));attach.Margin=M(6);
            actions.IsEnabled=!busy&&!importing;
        }else Put(row,Txt(Track.Duration(t.Seconds),13,Muted),3).HorizontalAlignment=HorizontalAlignment.Center;
        var play=Put(row,Btn("",()=>{if(t.IsLink)WatchLink(t);else Play(t.FilePath);},"\uE768","bare","Preview "+t.Title),4);play.Foreground=B(Rust);
        var mb=Put(row,Btn("",()=>OpenCatalog(t,null),"\uE8D6","bare","Match this recording in Song search"),5);mb.IsEnabled=!busy&&!importing;
        var edit=Put(row,Btn("",()=>Edit(t),"\uE70F","bare","Edit tags and category"),6);edit.IsEnabled=!busy&&!importing;
        if(t.IsLink)return row;
        var surface=Box(row,White,"Transparent",9);
        EnableSongDrag(surface,t);
        AttachSongMenu(surface,t);
        BindPlaybackRow(trackIndicators,t.FilePath,play,surface,name,"Preview "+t.Title);
        return surface;
    }
    void RemoveSelected(){
        if(busy||importing)return;
        var sel=Selected();
        if(!sel.Any()||MessageBox.Show(this,"Remove "+sel.Count+" selected recording(s) from the library? Your original files and MP3s will stay on disk.","Remove recordings",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        RemoveFromPlayback(sel);lib.Items.RemoveAll(sel.Contains);Save();RenderTracks();Info("Removed "+sel.Count+" entries from the library.");
    }
    void Edit(Track t,bool fresh=false){
        var w=new Window{Owner=this,Title="Edit recording",Width=476,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,Background=B(Paper),Icon=Icon,FontFamily=FontFamily};
        var p=Stack();w.Content=p;p.Margin=new Thickness(25);
        Put(p,Txt(fresh?"Save YouTube link":"Recording details",22,Ink,true));
        var file=Put(p,Txt(t.IsLink?t.VideoUrl:Path.GetFileName(t.FilePath),12,Muted));file.ToolTip=t.IsLink?t.VideoUrl:t.FilePath;file.Margin=M(0,5,0,8);
        if(!t.IsLink && !String.IsNullOrEmpty(t.VideoUrl))Put(p,Btn("View linked video",()=>{w.Close();WatchLink(t);},"\uE8A7","link")).HorizontalAlignment=HorizontalAlignment.Left;
        if(!fresh)Put(p,Btn("Match with Song search",()=>{w.Close();OpenCatalog(t,null);},"\uE8D6","link")).HorizontalAlignment=HorizontalAlignment.Left;
        var fields=new List<TextBox>();
        foreach(var name in new[]{"Title","Artist","Album"}){
            Put(p,Txt(name,13,Ink,true)).Margin=M(0,10,0,4);
            fields.Add(Put(p,new TextBox{MaxLength=240,Text=new[]{t.Title,t.Artist,t.Album}[fields.Count]}));
        }
        Put(p,Txt("Recording type",13,Ink,true)).Margin=M(0,16,0,8);
        var types=Put(p,new WrapPanel());var checks=new Dictionary<Kind,CheckBox>();
        foreach(var k in new[]{Kind.Studio,Kind.Live,Kind.Cover,Kind.Remix,Kind.Acoustic,Kind.Instrumental}){
            var c=Put(types,new CheckBox{Content=k.ToString(),IsChecked=(t.Tags&k)!=0,Margin=M(0,4,0,8),Width=137});
            checks[k]=c;
            c.Click+=delegate{if(c.IsChecked!=true)return;if(k==Kind.Studio){foreach(var item in checks.Where(x=>x.Key!=Kind.Studio))item.Value.IsChecked=false;}else checks[Kind.Studio].IsChecked=false;};
        }
        Put(p,Hint(t.IsLink?"Pick a category or leave all unchecked for Unclassified. Get MP3 uses these tags when you download the video.":"Clear all types for Unclassified. Changes stay in Side A and apply to new MP3s.",12)).Margin=M(0,5);
        var foot=Put(p,Stack(true));foot.Margin=M(0,21);foot.HorizontalAlignment=HorizontalAlignment.Right;
        if(!fresh&&t.IsLink)Put(foot,Btn("Remove link",()=>{lib.Items.Remove(t);w.Close();Save();RenderTracks();Info("Link removed.");},null,"link")).Margin=M(0,0,30);
        Put(foot,Btn("Cancel",()=>w.Close())).IsCancel=true;
        var ok=Put(foot,Btn(fresh?"Save link":"Save changes",()=>{
            if(fields[0].Text.Trim()==""){fields[0].Focus();return;}
            t.Edited(fields[0].Text.Trim(),fields[1].Text.Trim(),fields[2].Text.Trim());
            t.Tags=Kind.Other;foreach(var item in checks)if(item.Value.IsChecked==true)t.Tags|=item.Key;
            if(!t.Visible(lib.Hidden,filter.Text))t.Selected=false;
            w.DialogResult=true;
        },null,"dark"));ok.Margin=M(8);ok.IsDefault=true;
        ok.IsEnabled=!String.IsNullOrWhiteSpace(fields[0].Text);
        fields[0].TextChanged+=delegate{ok.IsEnabled=!String.IsNullOrWhiteSpace(fields[0].Text);};
        w.Loaded+=delegate{fields[0].Focus();fields[0].SelectAll();};
        if(w.ShowDialog()==true){
            if(fresh){lib.Items.Add(t);filter.Clear();ShowPage(0);}
            Save();RenderTracks();Info(t.Visible(lib.Hidden,filter.Text)?(fresh?"Link saved. Use Get MP3 to download an authorized recording.":"Recording updated."):"Saved. This recording is now hidden by your filters.");
        }
    }
    void QuickHelp(){
        var w=new Window{Title="Side A  •  Quick help",Owner=this,Width=518,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,Background=B(Paper),Icon=Icon,FontFamily=FontFamily};
        var p=Stack();p.Margin=new Thickness(26);w.Content=p;
        Put(p,Txt("Getting started",23,Ink,true));
        string[] titles={"Download an MP3","Download the top match","Find recordings and compare versions","Library and playlists","Use the music player"};
        string[] notes={
            "In Combined, search or paste a link, select a result, then preview it. Use Edit tags for a catalog match. Set the bitrate and folder. Click Download MP3 or press Ctrl+Enter for permitted downloads.",
            "Combined uses your filters and sort order for Download top. For several searches, open Auto list and enter one per line. Start downloads runs them in order. Your list stays on this PC when you close Side A. Resume continues it.",
            "Use Match tags or the music note in Library. Auto tries MusicBrainz, iTunes and saved results. Sort titles compares YouTube videos. Offline searches saved results. Turn off checked categories to hide them.",
            "Drag in local media. Check songs and click New playlist, or open MP3 export to convert them. Drag rows to reorder a playlist. To keep the playing order, open Queue and click Save as playlist.",
            "Right-click a Library song to play it next, add it to the queue or save it to a playlist. Use Queue to see the playing order. Repeat cycles through off, all and one."
        };
        for(int i=0;i<titles.Length;i++){Put(p,Txt(titles[i],14,Ink,true)).Margin=M(0,15,0,4);Put(p,Hint(notes[i],13));}
        var buttons=Put(p,Stack(true));buttons.Margin=M(0,24);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        var sample=Put(buttons,Btn("Load test tones",()=>{w.Close();LoadExamples();},"\uE9D9","border"));sample.IsEnabled=!busy&&!importing;
        var close=Put(buttons,Btn("Done",()=>w.Close(),null,"dark"));close.Margin=M(9);close.IsDefault=true;close.IsCancel=true;
        w.ShowDialog();
    }
}
}
