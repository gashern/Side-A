using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SideA {
partial class MainView {
    // Library hides its status line while the playback controls are visible.
    readonly DispatcherTimer songNoticeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2.5)};
    Border songNotice;
    TextBlock songNoticeText;
    void AddSongNotice(Grid library){
        songNoticeText=Txt("",13,White,true);
        songNotice=Put(library,Box(songNoticeText,Ink,Ink,10));
        Grid.SetColumnSpan(songNotice,3);
        songNotice.IsHitTestVisible=false;
        songNotice.HorizontalAlignment=HorizontalAlignment.Center;
        songNotice.VerticalAlignment=VerticalAlignment.Bottom;
        songNotice.Margin=M(0,0,0,10);songNotice.Padding=M(16,10,16,10);
        songNotice.MaxWidth=480;songNotice.Visibility=Visibility.Collapsed;
        songNoticeTimer.Tick+=delegate{songNoticeTimer.Stop();songNotice.Visibility=Visibility.Collapsed;};
    }
    void NotifySong(string message){
        songNoticeTimer.Stop();
        songNoticeText.Text=message;songNotice.Visibility=Visibility.Visible;
        songNoticeTimer.Start();
    }
    static void DisableOption(MenuItem item,string reason){
        item.IsEnabled=false;item.ToolTip=reason;ToolTipService.SetShowOnDisabled(item,true);
    }
    void AttachSongMenu(Border surface,Track song){
        var menu=new ContextMenu{MinWidth=205,FontFamily=FontFamily,FontSize=14};
        surface.ContextMenu=menu;
        // Playback and playlists can change without redrawing the Library rows.
        surface.ContextMenuOpening+=delegate{FillSongMenu(menu,song);};
        menu.Opened+=delegate{if(menu.Items.Count==0)FillSongMenu(menu,song);};
        menu.Closed+=delegate{menu.Items.Clear();};
    }
    void FillSongMenu(ContextMenu menu,Track song){
        menu.Items.Clear();
        bool missing=!File.Exists(song.FilePath);
        bool current=SameFile(song.FilePath,playing);
        var next=new MenuItem{Header="Play next",Icon=Glyph("\uE893",15)};
        var end=new MenuItem{Header="Add to queue",Icon=Glyph("\uE8FD",15)};
        next.Click+=delegate{QueueLibrarySong(song,true);};
        end.Click+=delegate{QueueLibrarySong(song,false);};
        foreach(var action in new[]{next,end}){
            if(missing)DisableOption(action,"This file has moved or was deleted.");
            else if(current)DisableOption(action,"This is the current song.");
            menu.Items.Add(action);
        }
        menu.Items.Add(new Separator());
        var lists=new MenuItem{Header="Add to playlist",Icon=Glyph("\uE90B",15)};
        foreach(var list in lib.Playlists){
            var item=new MenuItem{Header=Txt(list.Name,13),MaxWidth=350};
            System.Windows.Automation.AutomationProperties.SetName(item,list.Name);
            if(list.Songs.Any(t=>SameFile(t.FilePath,song.FilePath))){
                item.IsChecked=true;DisableOption(item,"Already in this playlist");
            }else{
                item.ToolTip=list.Name;
                item.Click+=delegate{AddSongToPlaylist(song,list);};
            }
            lists.Items.Add(item);
        }
        if(lists.Items.Count>0)lists.Items.Add(new Separator());
        var create=new MenuItem{Header="New playlist…",Icon=Glyph("\uE710",14)};
        create.Click+=delegate{PromptPlaylist(new List<Track>{song},false,false);};
        lists.Items.Add(create);
        menu.Items.Add(lists);
    }
    void QueueLibrarySong(Track song,bool next){
        if(closing)return;
        if(!File.Exists(song.FilePath)){NotifySong("File unavailable   ·   "+song.Title);return;}
        if(SameFile(playing,song.FilePath)){NotifySong("Already the current song");return;}
        if(playQueue==null||playing==null){
            // Make a queue available without starting audio unexpectedly.
            var queue=new PlayQueue(new[]{song},false,shuffleRandom);
            if(!queue.Arrange(song.FilePath,false)){NotifySong("File unavailable   ·   "+song.Title);return;}
            playQueue=queue;StartCurrent(true,1);
            if(playing!=null)NotifySong("Queued   ·   Press Resume to start");
            return;
        }
        playQueue.Enqueue(song,next);
        UpdatePlayer();
        NotifySong((next?"Next up   ·   ":"At end of queue   ·   ")+song.Title);
    }
    void AddSongToPlaylist(Track song,Playlist list){
        if(closing||!lib.Playlists.Contains(list))return;
        if(list.Insert(new[]{song},list.Songs.Count)==0){NotifySong("Already in "+list.Name);return;}
        Save();
        if(list==currentPlaylist)RenderPlaylist(list.Songs.Count-1);
        NotifySong(lastSaveOk?"Added to "+list.Name:"Could not save playlist. Check folder access.");
    }
}
}
