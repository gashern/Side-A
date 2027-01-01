using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SideA {
partial class MainView {
    sealed class QueueRow : INotifyPropertyChanged {
        public Track Song;
        public string Name {get;set;}
        public string Artist {get;set;}
        public string Number {get;set;}
        public string Color {get;private set;}
        public string Surface {get;private set;}
        public Visibility Remove {get;set;}
        public bool Missing;
        public event PropertyChangedEventHandler PropertyChanged;
        public void Mark(bool current){
            string bg=current?Peach:White;
            if(bg==Surface)return;
            Surface=bg;Color=current?Rust:Missing?Muted:Ink;
            if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));
        }
    }
    QueueRow MakeSongRow(Track t,int index,bool saved,bool current){
        bool missing=saved&&!File.Exists(t.FilePath);
        var row=new QueueRow{
            Song=t,Missing=missing,Number=(index+1).ToString(),
            Name=String.IsNullOrWhiteSpace(t.Title)?Path.GetFileNameWithoutExtension(t.FilePath):t.Title,
            Artist=missing?"File missing":String.IsNullOrWhiteSpace(t.Artist)?Path.GetFileName(t.FilePath):t.Artist,
            Remove=saved?Visibility.Visible:Visibility.Collapsed
        };
        row.Mark(current);return row;
    }
    void RefreshPlaylistIndicators(){
        if(playlistRows==null)return;
        foreach(QueueRow item in playlistRows.Items)item.Mark(SameFile(item.Song.FilePath,playing));
    }
    ListBox MakeSongList(string label){
        var list=new ListBox{BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,
            ItemTemplate=(DataTemplate)FindResource("QueueTrack"),ItemContainerStyle=(Style)FindResource("SongItem"),
            Background=B(White),SelectionMode=SelectionMode.Single};
        AutomationProperties.SetName(list,label);
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list,true);
        list.PreviewKeyDown+=(s,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            int index=list.SelectedIndex;
            if(key==Key.Escape){
                e.Handled=true;
                if(songDrag!=null)CancelSongDrag();
                else if(list==queueRows)queuePopup.IsOpen=false;
            }else if(index>=0&&(key==Key.Up||key==Key.Down)&&Keyboard.Modifiers==ModifierKeys.Alt){
                e.Handled=true;
                MoveSongRow(list,index,index+(key==Key.Up?-1:1));
            }else if(key==Key.Enter&&index>=0&&!OnButton(e.OriginalSource as DependencyObject,list)){
                e.Handled=true;ActivateSong(list,index);
            }
        };
        EnableSongDrag(list,null);
        return list;
    }
    static bool OnButton(DependencyObject o,DependencyObject stopAt){
        while(o!=null&&o!=stopAt){
            if(o is ButtonBase||o is ScrollBar||o is Thumb)return true;
            o=o is Visual?VisualTreeHelper.GetParent(o):LogicalTreeHelper.GetParent(o);
        }
        return false;
    }
    static int IndexFor(ListBox list,DependencyObject source){
        if(source==null)return -1;
        var box=ItemsControl.ContainerFromElement(list,source) as ListBoxItem;
        return box==null?-1:list.ItemContainerGenerator.IndexFromContainer(box);
    }
    void ActivateSong(ListBox list,int index){
        if(index<0||index>=list.Items.Count)return;
        if(list==queueRows)JumpToSong(index);
        else PlaySaved(index);
    }
    void MoveSongRow(ListBox list,int from,int to){
        if(to<0||to>=list.Items.Count||from<0||from>=list.Items.Count||from==to)return;
        if(list==queueRows){
            if(playQueue==null)return;
            playQueue.Move(from,to,lib.Shuffle);
            UpdatePlayer();
        }else{
            if(currentPlaylist==null)return;
            var songs=currentPlaylist.Songs;
            var row=songs[from];songs.RemoveAt(from);songs.Insert(to,row);
            RememberPlaylist(to,"Order saved");
        }
        list.SelectedIndex=to;list.ScrollIntoView(list.Items[to]);
        list.UpdateLayout();
        var item=list.ItemContainerGenerator.ContainerFromIndex(to) as ListBoxItem;
        if(item!=null)item.Focus();
    }

    // Keep drag data inside the player. File drops from Explorer still use the
    // ordinary import path, and a drag never copies or moves a file on disk.
    sealed class Gesture {
        public FrameworkElement Source;
        public ListBox Target;
        public Track LibraryTrack;
        public Point Origin;
        public int Index,Gap=-1;
        public bool Moving;
        public ListBoxItem Mark;
        public ScrollViewer Scroll;
        public DispatcherTimer Timer;
    }
    Gesture songDrag;
    void EnableSongDrag(FrameworkElement source,Track libraryTrack){
        var list=source as ListBox;
        source.PreviewMouseDown+=(s,e)=>{
            if(e.ChangedButton!=MouseButton.Left||OnButton(e.OriginalSource as DependencyObject,source))return;
            if(libraryTrack!=null&&(!playlistCard.IsVisible||busy||importing))return;
            int index=list==null?-1:IndexFor(list,e.OriginalSource as DependencyObject);
            if(list!=null&&index<0)return;
            CancelSongDrag();
            if(list!=null){list.SelectedIndex=index;list.Focus();}
            // Popup normally owns mouse capture. Hand it to the song list
            // until release so the popup stays visible through a reorder.
            if(source==queueRows)queuePopup.StaysOpen=true;
            if(!Mouse.Capture(source,CaptureMode.SubTree)){
                if(source==queueRows)queuePopup.StaysOpen=false;
                return;
            }
            songDrag=new Gesture{Source=source,Target=list??playlistRows,Index=index,LibraryTrack=libraryTrack,Origin=e.GetPosition(source)};
            e.Handled=true;
        };
        source.PreviewMouseMove+=(s,e)=>{
            var g=songDrag;
            if(g==null||g.Source!=source)return;
            if(e.LeftButton!=MouseButtonState.Pressed){CancelSongDrag();return;}
            Point point=e.GetPosition(source);
            if(!g.Moving&&Math.Abs(point.X-g.Origin.X)<SystemParameters.MinimumHorizontalDragDistance&&
                Math.Abs(point.Y-g.Origin.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            if(!g.Moving)StartSongDrag(g);
            ShowSongDrop(g,Mouse.GetPosition(DropArea(g)));
            e.Handled=true;
        };
        source.PreviewMouseUp+=(s,e)=>{
            if(e.ChangedButton!=MouseButton.Left)return;
            var g=songDrag;
            if(g==null||g.Source!=source)return;
            e.Handled=true;
            if(g.Moving){
                ShowSongDrop(g,e.GetPosition(DropArea(g)));
                FinishSongDrag(g);return;
            }
            CancelSongDrag();
            if(list!=null&&IndexFor(list,e.OriginalSource as DependencyObject)==g.Index)ActivateSong(list,g.Index);
        };
        source.LostMouseCapture+=delegate{if(songDrag!=null&&songDrag.Source==source&&Mouse.Captured!=source)CancelSongDrag();};
        source.Unloaded+=delegate{if(songDrag!=null&&songDrag.Source==source)CancelSongDrag();};
    }
    FrameworkElement DropArea(Gesture g){
        return g.LibraryTrack!=null&&currentPlaylist==null?(FrameworkElement)playlistEmpty:g.Target;
    }
    void StartSongDrag(Gesture g){
        g.Moving=true;g.Source.Cursor=Cursors.SizeAll;
        playlistCard.BorderBrush=B(g.LibraryTrack==null?Line:Hot);
        g.Timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
        g.Timer.Tick+=delegate{
            if(songDrag!=g||!g.Target.IsVisible)return;
            Point point=Mouse.GetPosition(g.Target);
            if(point.X<0||point.X>g.Target.ActualWidth||point.Y<0||point.Y>g.Target.ActualHeight)return;
            if(point.Y>22&&point.Y<g.Target.ActualHeight-22)return;
            if(g.Scroll==null)g.Scroll=FindScroll(g.Target);
            if(g.Scroll==null)return;
            if(point.Y<22)g.Scroll.LineUp();else g.Scroll.LineDown();
            g.Target.UpdateLayout();ShowSongDrop(g,point);
        };
        g.Timer.Start();
    }
    static ScrollViewer FindScroll(DependencyObject parent){
        var viewer=parent as ScrollViewer;
        if(viewer!=null)return viewer;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var found=FindScroll(VisualTreeHelper.GetChild(parent,i));if(found!=null)return found;
        }
        return null;
    }
    void ShowSongDrop(Gesture g,Point point){
        if(g.Mark!=null){g.Mark.Tag=null;g.Mark=null;}
        g.Gap=-1;
        var area=DropArea(g);
        if(point.X<0||point.Y<0||point.X>area.ActualWidth||point.Y>area.ActualHeight)return;
        var list=g.Target;
        if(area!=list||list.Items.Count==0){g.Gap=0;return;}
        // Hit test at the centre of the row so its handle and remove button
        // are both valid drop positions.
        var hit=list.InputHitTest(new Point(list.ActualWidth*.5,point.Y)) as DependencyObject;
        int row=IndexFor(list,hit);
        if(row<0)row=point.Y<2?0:list.Items.Count-1;
        var target=list.ItemContainerGenerator.ContainerFromIndex(row) as ListBoxItem;
        if(target==null)return;
        double top=target.TranslatePoint(new Point(0,0),list).Y;
        bool after=point.Y>=top+target.ActualHeight/2;
        g.Gap=after?row+1:row;
        g.Mark=target;target.Tag=after?"Below":"Above";
    }
    void FinishSongDrag(Gesture g){
        CancelSongDrag();
        if(g.Gap<0)return;
        if(g.LibraryTrack!=null)InsertSongs(new List<Track>{g.LibraryTrack},g.Gap);
        else MoveSongRow(g.Target,g.Index,g.Gap>g.Index?g.Gap-1:g.Gap);
    }
    void CancelSongDrag(){
        var g=songDrag;songDrag=null;
        if(g==null)return;
        if(g.Timer!=null)g.Timer.Stop();
        if(g.Mark!=null)g.Mark.Tag=null;
        if(g.Moving){g.Source.ClearValue(CursorProperty);playlistCard.BorderBrush=B(Line);}
        if(Mouse.Captured==g.Source)Mouse.Capture(null);
        if(g.Source==queueRows)queuePopup.StaysOpen=false;
    }
}
}
