using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace SideA {
partial class MainView {
    Playlist currentPlaylist;
    Button playlistsTab,exportTab,createPlaylist,playlistPicker,playlistActions,addSongs,playPlaylist,emptyCreate;
    TextBlock playlistTitle,playlistSummary,playlistNote,playlistCount;
    Grid playlistPanel,playlistEmpty,playlistBody;
    UIElement exportPanel;
    ListBox playlistRows;
    List<Track> playlistTracks=new List<Track>();

    UIElement MakeLibraryTools(){
        currentPlaylist=lib.Playlists.FirstOrDefault(x=>x.Name==lib.CurrentPlaylist)??lib.Playlists.FirstOrDefault();
        var panels=Col(40,11,-1);
        var switcher=Row(-1,-1);
        Put(panels,Box(switcher,"#E9E8E3","Transparent",10,3));
        playlistsTab=Put(switcher,Btn("Playlists",()=>ShowLibraryTools(false),"\uE8FD"));
        exportTab=Put(switcher,Btn("MP3 export",()=>ShowLibraryTools(true),"\uE896"),1);
        foreach(var b in new[]{playlistsTab,exportTab}){b.Padding=M(6,4,6,4);b.Height=34;}
        exportPanel=Put(panels,MakeExport(),0,2);
        playlistPanel=new Grid();
        playlistEmpty=Put(playlistPanel,Col(-1,0,0,0,0,-1));
        playlistEmpty.Background=B("Transparent");
        Put(playlistEmpty,new Artwork(-1,144){HorizontalAlignment=HorizontalAlignment.Center},0,1);
        var title=Put(playlistEmpty,Txt("Make your first playlist",18,Ink,true),0,2);
        title.HorizontalAlignment=HorizontalAlignment.Center;title.Margin=M(0,14,0,8);
        var help=Put(playlistEmpty,Hint("Check songs in Library or drag a song here to start a playlist."),0,3);
        help.TextAlignment=TextAlignment.Center;help.Margin=M(30,0,30,18);
        emptyCreate=Put(playlistEmpty,Btn("New playlist",CreateFromLibrary,"\uE710","hot"),0,4);
        emptyCreate.HorizontalAlignment=HorizontalAlignment.Center;emptyCreate.Height=38;
        var card=Box(playlistPanel);
        Put(panels,card,0,2);
        playlistCard=card;

        playlistBody=Put(playlistPanel,Col(54,39,40,1,-1,1,39));
        playlistBody.Margin=M(12,5,12,1);
        var header=Put(playlistBody,Row(-1,0,0));
        playlistPicker=Put(header,Btn("",ChoosePlaylist,null,"bare","Choose a saved playlist"));
        playlistPicker.HorizontalContentAlignment=HorizontalAlignment.Stretch;playlistPicker.Padding=M(3,3,3,3);
        var label=Row(-1,0);
        playlistTitle=Put(label,Txt("",18,Ink,true));
        Put(label,Glyph("\uE70D",12),1).Margin=M(7,0,2);
        playlistPicker.Content=label;
        createPlaylist=Put(header,Btn("",CreateFromLibrary,"\uE710","border","New playlist"),1);
        playlistActions=Put(header,Btn("",ManagePlaylist,"\uE712","bare","Rename or delete playlist"),2);
        foreach(var b in new[]{createPlaylist,playlistActions}){b.Width=33;b.Padding=M(0);b.Margin=M(3);}
        var actions=Put(playlistBody,Row(-1,7,-1.53),0,1);
        playPlaylist=Put(actions,Btn("Play",()=>PlaySaved(null),"\uE768","dark"));
        addSongs=Put(actions,Btn("Add selected",AddSelectedSongs,null,"light"),2);
        foreach(var b in new[]{playPlaylist,addSongs}){b.Height=35;b.Padding=M(4,4,4,4);}
        var info=Put(playlistBody,Row(-1,0),0,2);
        playlistCount=Put(info,Txt("",12,Muted,true));playlistCount.Margin=M(4);
        playlistSummary=Put(info,Txt("Drag to reorder",12,Muted),1);playlistSummary.Margin=M(4,0,3);
        Put(playlistBody,new Border{Background=B(Line)},0,3);
        playlistRows=Put(playlistBody,MakeSongList("Playlist songs"),0,4);
        playlistRows.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>{
            var b=e.OriginalSource as Button;
            if(b==null||b.Tag as string!="RemoveSong")return;
            e.Handled=true;
            int at=IndexFor(playlistRows,b);if(at>=0)RemoveSong(at);
        }));
        playlistRows.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Delete&&playlistRows.SelectedIndex>=0){e.Handled=true;RemoveSong(playlistRows.SelectedIndex);}
        };
        var prompt=Put(playlistBody,Hint("Drag songs here or check them in Library and choose Add selected."),0,4);
        prompt.Margin=M(18);prompt.TextAlignment=TextAlignment.Center;prompt.IsHitTestVisible=false;
        emptySongs=prompt;
        Put(playlistBody,new Border{Background=B(Line)},0,5);
        playlistNote=Put(playlistBody,Txt("",12,Muted),0,6);playlistNote.Margin=M(4,0,2);
        ShowLibraryTools(false);
        return panels;
    }
    Border playlistCard;
    TextBlock emptySongs;

    void ShowLibraryTools(bool exporting){
        if(playlistPanel==null)return;
        exportPanel.Visibility=exporting?Visibility.Visible:Visibility.Collapsed;
        playlistCard.Visibility=exporting?Visibility.Collapsed:Visibility.Visible;
        foreach(var b in new[]{playlistsTab,exportTab}){
            bool active=b==(exporting?exportTab:playlistsTab);
            b.Background=B(active?White:"Transparent");b.Foreground=B(active?Ink:Muted);
            b.BorderBrush=B(active?Line:"Transparent");
        }
        if(!exporting)RenderPlaylist();
    }
    void UpdatePlaylistSelection(int countSelected){
        if(addSongs==null)return;
        addSongs.Content=countSelected==0?"Add selected":"Add selected ("+countSelected+")";
        addSongs.IsEnabled=currentPlaylist!=null&&countSelected>0&&!busy&&!importing;
        addSongs.ToolTip="Add checked files to this playlist. Existing entries are skipped.";
        ToolTipService.SetShowOnDisabled(addSongs,true);
        emptyCreate.IsEnabled=createPlaylist.IsEnabled=playlistActions.IsEnabled=!busy&&!importing;
        emptyCreate.ToolTip=countSelected==0?"Create an empty playlist":"Create a playlist with "+countSelected+" checked songs";
    }
    void PlaylistNote(string message,bool warn=false){
        playlistNote.Text=message;playlistNote.ToolTip=message;playlistNote.Foreground=B(warn?Rust:Muted);
    }
    void RenderPlaylist(int focus=-1){
        if(playlistRows==null)return;
        bool empty=currentPlaylist==null;
        playlistEmpty.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
        playlistBody.Visibility=empty?Visibility.Collapsed:Visibility.Visible;
        UpdatePlaylistSelection(Selected().Count);
        if(empty){playlistRows.ItemsSource=null;playlistTracks.Clear();return;}
        playlistTitle.Text=currentPlaylist.Name;
        NameButton(playlistPicker,"Choose playlist",currentPlaylist.Name+"   ·   Choose playlist");
        var byPath=new Dictionary<string,Track>(StringComparer.OrdinalIgnoreCase);
        foreach(var t in lib.Items)if(!t.IsLink)byPath[t.FilePath]=t;
        playlistTracks=currentPlaylist.Songs.Select(x=>x.Resolve(byPath)).ToList();
        var entries=playlistTracks.Select((t,i)=>MakeSongRow(t,i,true,SameFile(playing,t.FilePath))).ToList();
        playlistRows.ItemsSource=entries;
        int count=entries.Count;
        if(focus>=0&&focus<count){
            playlistRows.SelectedIndex=focus;playlistRows.ScrollIntoView(entries[focus]);
        }
        playPlaylist.IsEnabled=entries.Any(t=>!t.Missing);
        playPlaylist.ToolTip=lib.Shuffle?"Shuffle is on. Turn it off to hear the saved order.":"Play in saved order";
        playlistCount.Text=count+(count==1?" song":" songs");
        if(count>0&&playlistTracks.All(t=>t.Seconds>0))playlistCount.Text+="   ·   "+Track.Duration(playlistTracks.Sum(t=>t.Seconds));
        emptySongs.Visibility=count==0?Visibility.Visible:Visibility.Collapsed;
        playlistSummary.Visibility=count>1?Visibility.Visible:Visibility.Collapsed;
        int missing=entries.Count(t=>t.Missing);
        PlaylistNote(missing>0?missing+" missing   ·   Unavailable files are skipped":"Changes save automatically",missing>0);
    }
    void ChoosePlaylist(){
        var menu=new ContextMenu{PlacementTarget=playlistPicker,Placement=PlacementMode.Bottom,MinWidth=238,MaxHeight=380};
        playlistPicker.ContextMenu=menu;menu.Closed+=delegate{playlistPicker.ContextMenu=null;};
        foreach(var p in lib.Playlists){
            var item=new MenuItem{Header=Txt(p.Name+"   ·   "+p.Songs.Count,13),IsChecked=p==currentPlaylist,MaxWidth=360};
            item.Click+=delegate{currentPlaylist=p;RememberPlaylist();};
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    void ManagePlaylist(){
        if(currentPlaylist==null)return;
        var menu=new ContextMenu{PlacementTarget=playlistActions,Placement=PlacementMode.Bottom};
        var rename=new MenuItem{Header="Rename playlist"};
        rename.Click+=delegate{PromptPlaylist(null,true,false);};
        var delete=new MenuItem{Header="Delete playlist",Foreground=B(Rust)};
        delete.Click+=delegate{
            if(MessageBox.Show(this,"Delete “"+currentPlaylist.Name+"” from Playlists? Your files and Library entries will stay in place.","Delete playlist",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            lib.Playlists.Remove(currentPlaylist);currentPlaylist=lib.Playlists.FirstOrDefault();
            RememberPlaylist();
        };
        menu.Items.Add(rename);menu.Items.Add(delete);menu.IsOpen=true;
    }
    void RememberPlaylist(int focus=-1,string note=null){
        lib.CurrentPlaylist=currentPlaylist==null?"":currentPlaylist.Name;
        Save();RenderPlaylist(focus);
        if(!lastSaveOk)PlaylistNote("Save failed. Check folder access.",true);
        else if(note!=null)PlaylistNote(note);
    }
    void CreateFromLibrary(){PromptPlaylist(Selected(),false,false);}
    void SavePlayingOrder(){
        if(playQueue==null)return;
        var songs=playQueue.Songs.ToList();
        queuePopup.IsOpen=false;
        PromptPlaylist(songs,false,true);
    }
    void PromptPlaylist(List<Track> songs,bool rename,bool fromQueue){
        string title=rename?"Rename playlist":fromQueue?"Save queue as playlist":"New playlist";
        var win=new Window{Title="Side A  ·  "+title,Owner=this,Width=438,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Icon=Icon,Background=B(Paper)};
        var shell=new Grid{Background=B(Paper)};win.Content=shell;
        var block=Put(shell,Stack());block.Margin=new Thickness(23);
        Put(block,Txt(title,22,Ink,true));
        Put(block,Txt("Playlist name",13,Muted,true)).Margin=M(0,18,0,6);
        var field=Put(block,new TextBox{Text=rename?currentPlaylist.Name:"",MaxLength=80,Height=39});
        AutomationProperties.SetName(field,"Playlist name");
        var feedback=Put(block,Hint(""));feedback.Margin=M(0,6,0,8);
        CheckBox include=null;
        if(!rename&&songs.Count>0){
            string count=songs.Count+(songs.Count==1?" song":" songs");
            if(fromQueue)Put(block,Hint("Save all "+count+" in the order shown, including songs already played."));
            else include=Put(block,new CheckBox{IsChecked=true,Content="Include "+count+" from Library"});
        }
        var actions=Put(block,Stack(true));actions.Margin=M(0,19);actions.HorizontalAlignment=HorizontalAlignment.Right;
        var cancel=Put(actions,Btn("Cancel",()=>win.Close(),null,"border"));cancel.IsCancel=true;
        var save=Put(actions,Btn(rename?"Rename":fromQueue?"Save playlist":"Create playlist",()=>win.DialogResult=true,null,"hot"));
        save.IsDefault=true;save.Margin=M(8);save.Height=cancel.Height=37;
        Action validate=()=>{
            string name=field.Text.Trim();
            bool duplicate=lib.Playlists.Any(p=>(!rename||p!=currentPlaylist)&&String.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
            bool invalid=QueueText(name)!=name||name.Any(Char.IsControl);
            feedback.Text=duplicate?"That name is already in use.":invalid?"Enter a name without control characters.":"";
            feedback.Foreground=B(Rust);save.IsEnabled=name!=""&&!duplicate&&!invalid;
        };
        field.TextChanged+=delegate{validate();};validate();
        win.Loaded+=delegate{field.Focus();field.SelectAll();};
        if(win.ShowDialog()!=true)return;
        string chosen=field.Text.Trim();
        if(rename)currentPlaylist.Name=chosen;
        else{
            currentPlaylist=new Playlist{Name=chosen};
            if(include==null||include.IsChecked==true)currentPlaylist.Insert(songs,0);
            lib.Playlists.Add(currentPlaylist);
        }
        if(page!=0)ShowPage(0);
        ShowLibraryTools(false);RememberPlaylist(0,rename?"Playlist renamed":fromQueue?"Saved the full playing order":"Playlist created");
    }
    void AddSelectedSongs(){
        if(currentPlaylist!=null)InsertSongs(Selected(),currentPlaylist.Songs.Count);
    }
    void InsertSongs(List<Track> songs,int gap){
        if(currentPlaylist==null){PromptPlaylist(songs,false,false);return;}
        int added=currentPlaylist.Insert(songs,gap);
        if(added==0){PlaylistNote("Already in this playlist");return;}
        RememberPlaylist(gap,added+(added==1?" song added":" songs added")+(added<songs.Count?"   ·   Duplicates skipped":""));
    }
    void RemoveSong(int index){
        if(currentPlaylist==null||index<0||index>=currentPlaylist.Songs.Count)return;
        currentPlaylist.Songs.RemoveAt(index);
        RememberPlaylist(Math.Min(index,currentPlaylist.Songs.Count-1),"Removed from this playlist");
    }
    void PlaySaved(int? index){
        if(currentPlaylist==null||index.HasValue&&(index.Value<0||index.Value>=playlistTracks.Count))return;
        string path=index.HasValue?playlistTracks[index.Value].FilePath:null;
        if(path!=null&&!File.Exists(path)){PlaylistNote("This file is unavailable.",true);return;}
        BeginListening(playlistTracks,path,false,currentPlaylist.Name);
    }
}
}
