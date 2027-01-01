using System;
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
    Button playAll,libraryShuffle,shuffleButton,previousButton,nextButton,repeatButton,queueButton,muteButton;
    Slider volume;
    TextBlock artistLine,volumeText;
    Border artworkSlot;
    Popup queuePopup;
    readonly DispatcherTimer volumeWrite=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};

    static void NameButton(Button button,string name,string help){
        AutomationProperties.SetName(button,name);
        button.ToolTip=help;
    }
    static void ModeButton(Button button,bool active){
        button.Foreground=B(active?Rust:Muted);
        button.Background=B(active?Peach:"Transparent");
        button.BorderBrush=B(active?"#FFCEBB":"Transparent");
    }
    static StackPanel PlayerLabel(string icon,string label){
        var p=Stack(true);Put(p,Glyph(icon,16));Put(p,new TextBlock{Text=label,Margin=M(6),VerticalAlignment=VerticalAlignment.Center});
        return p;
    }
    Grid MakePlayerControls(){
        var panel=Row(-38,-62,225);panel.Height=94;
        var left=Put(panel,Row(0,-1));left.Margin=M(0,0,18);
        artworkSlot=Put(left,new Border{Width=53,Height=53,VerticalAlignment=VerticalAlignment.Center,Margin=M(0,0,13)});
        var identity=Put(left,Stack(),1);identity.VerticalAlignment=VerticalAlignment.Center;
        Put(identity,playState);Put(identity,songTitle).Margin=M(0,2,0,2);
        songTitle.FontSize=15;artistLine=Put(identity,Txt("",13,Muted));

        var middle=Put(panel,Col(48,28),1);middle.VerticalAlignment=VerticalAlignment.Center;
        var buttons=Put(middle,Stack(true));buttons.HorizontalAlignment=HorizontalAlignment.Center;
        shuffleButton=Put(buttons,Btn("Shuffle",ToggleShuffle,"\uE8B1","bare"));
        shuffleButton.Width=92;
        previousButton=Put(buttons,Btn("",()=>MoveSong(-1),"\uE892","bare","Previous track"));
        NameButton(previousButton,"Previous","Previous track   Ctrl+Left");
        pauseButton=Put(buttons,Btn("",TogglePause,null,"hot"));
        pauseButton.Width=44;pauseButton.Height=40;pauseButton.Padding=M(0);
        nextButton=Put(buttons,Btn("",()=>MoveSong(1),"\uE893","bare","Next track"));
        NameButton(nextButton,"Next","Next track   Ctrl+Right");
        repeatButton=Put(buttons,Btn("",CycleRepeat));
        repeatButton.Width=92;
        foreach(var b in new[]{previousButton,nextButton}){
            b.Width=38;b.Height=36;b.Padding=M(0);b.Margin=M(7,0,7);
        }
        foreach(var b in new[]{repeatButton,shuffleButton}){b.Padding=M(5,3,5,3);b.Height=33;}
        var clock=Put(middle,Row(-1,0),0,1);
        seek=Put(clock,MakeSeekBar());
        Put(clock,time,1).Margin=M(11,0,0);

        var side=Put(panel,Col(40,30),2);side.VerticalAlignment=VerticalAlignment.Center;side.Margin=M(24,0,0);
        var top=Put(side,Row(-1,0));
        queueButton=Put(top,Btn("Queue",ShowQueue,"\uE8FD","border","See the playing order or jump to a track"));
        Put(top,stopButton,1);stopButton.Margin=M(6,0,0);
        stopButton.Click+=delegate{FinishPreview("Playback stopped.",false);};
        var level=Put(side,Row(34,-1,42),0,1);
        muteButton=Put(level,Btn("",ToggleMute));
        muteButton.Padding=M(0);
        volume=Put(level,new Slider{
            Style=(Style)FindResource("SeekBar"),Minimum=0,Maximum=100,Value=lib.Volume,Height=28,VerticalAlignment=VerticalAlignment.Center,
            IsMoveToPointEnabled=true,SmallChange=1,LargeChange=10,IsSnapToTickEnabled=true,TickFrequency=1,ToolTip="Side A volume"
        },1);
        AutomationProperties.SetName(volume,"Side A volume");
        volumeText=Put(level,Txt("",12,Muted,true),2);volumeText.HorizontalAlignment=HorizontalAlignment.Right;
        volume.ValueChanged+=delegate{
            lib.Volume=(int)Math.Round(volume.Value);
            if(lib.Volume>0)lib.Muted=false;
            ApplyVolume();
            volumeWrite.Stop();volumeWrite.Start();
        };
        volumeWrite.Tick+=delegate{volumeWrite.Stop();if(!closing)Save();};
        return panel;
    }
    void ApplyVolume(){
        bool silent=lib.Muted||lib.Volume==0;
        if(playing!=null){player.Volume=lib.Volume/100.0;player.IsMuted=lib.Muted;}
        muteButton.Content=Glyph(silent?"\uE74F":lib.Volume<35?"\uE993":lib.Volume<68?"\uE994":"\uE995",16);
        NameButton(muteButton,silent?"Unmute":"Mute",silent?"Unmute Side A":"Mute Side A");
        volumeText.Text=(silent?0:lib.Volume)+"%";
        volume.Opacity=silent?.5:1;
    }
    void ToggleMute(){
        if(lib.Volume==0){volume.Value=25;return;}
        lib.Muted=!lib.Muted;ApplyVolume();Save();
    }
    void UpdatePlayer(){
        UpdateFooterLayout();
        string shuffleTip=lib.Shuffle?"Shuffle on. Click for library order.":"Shuffle off. Click to mix the playing order.";
        foreach(var b in new[]{libraryShuffle,shuffleButton}){
            ModeButton(b,lib.Shuffle);NameButton(b,lib.Shuffle?"Shuffle on":"Shuffle off",shuffleTip);
        }
        playAll.ToolTip=lib.Shuffle?"Play all visible files in shuffled order":"Play all visible files in library order";
        if(playPlaylist!=null)playPlaylist.ToolTip=lib.Shuffle?"Shuffle is on. Turn it off to hear the saved order.":"Play in saved order";
        if(playing==null||playQueue==null)return;
        bool repeating=lib.Repeat!=RepeatMode.Off;
        ModeButton(repeatButton,repeating);
        string mode=lib.Repeat==RepeatMode.One?"One":lib.Repeat==RepeatMode.All?"All":"Repeat";
        repeatButton.Content=PlayerLabel("\uE8EE",mode);
        NameButton(repeatButton,"Repeat "+lib.Repeat.ToString().ToLowerInvariant(),
            lib.Repeat==RepeatMode.Off?"Repeat off. Click to repeat the queue.":lib.Repeat==RepeatMode.All?"Repeat all. Click to repeat this song.":"Repeat one. Click to turn repeat off.");
        string action=paused?"Resume":"Pause";
        pauseButton.Content=Glyph(paused?"\uE768":"\uE769",18);
        NameButton(pauseButton,action,action+"   Ctrl+Space");
        previousButton.IsEnabled=playQueue.CanMove(-1,lib.Repeat);
        nextButton.IsEnabled=playQueue.CanMove(1,lib.Repeat);
        var track=playQueue.Current;
        int group=Array.IndexOf(Track.Groups,track.Group);
        artworkSlot.Child=new Artwork(group<0?6:group,53);
        songTitle.Text=String.IsNullOrWhiteSpace(track.Title)?Path.GetFileNameWithoutExtension(playing):track.Title;
        songTitle.ToolTip=songTitle.Text;
        artistLine.Text=String.Join("   ·   ",new[]{track.Artist,track.Album}.Where(s=>!String.IsNullOrWhiteSpace(s)));
        if(artistLine.Text=="")artistLine.Text=playQueue.PlaylistName??(playQueue.FromHistory?"History":"Library");
        artistLine.ToolTip=artistLine.Text;
        playState.Text=(paused?"Paused":"Now playing")+"   ·   "+(playQueue.Index+1)+" of "+playQueue.Songs.Count;
        ApplyVolume();
        if(queuePopup!=null&&queuePopup.IsOpen)FillQueue();
    }

    ListBox queueRows;
    TextBlock queueTitle;
    Button saveQueueButton;
    void FillQueue(){
        if(songDrag!=null&&songDrag.Source==queueRows)CancelSongDrag();
        var entries=playQueue.Songs.Select((t,i)=>MakeSongRow(t,i,false,i==playQueue.Index)).ToList();
        queueTitle.Text=(playQueue.PlaylistName??(playQueue.FromHistory?"History":"Library"))+" queue   ·   "+entries.Count;
        queueTitle.ToolTip=queueTitle.Text;
        queueRows.ItemsSource=entries;
        queueRows.SelectedIndex=playQueue.Index;
        queueRows.ScrollIntoView(entries[playQueue.Index]);
    }
    void JumpToSong(int index){
        if(playQueue==null||index<0||index>=playQueue.Songs.Count)return;
        if(queuePopup!=null)queuePopup.IsOpen=false;
        playQueue.Index=index;StartCurrent(false,1);
    }
    void ShowQueue(){
        if(playQueue==null)return;
        if(queuePopup==null){
            queuePopup=new Popup{PlacementTarget=queueButton,Placement=PlacementMode.Top,StaysOpen=false,
                AllowsTransparency=true,PopupAnimation=PopupAnimation.Fade,VerticalOffset=-6};
            var body=Col(42,0,48);body.Width=366;
            var header=Put(body,Row(-1,0));
            queueTitle=Put(header,Txt("",16,Ink,true));queueTitle.Margin=M(10);
            Put(header,Btn("",()=>queuePopup.IsOpen=false,"\uE711","bare","Close queue"),1);
            queueRows=Put(body,MakeSongList("Playing order"),0,1);
            queueRows.MaxHeight=280;
            var tools=Put(body,Row(-1,0),0,2);
            Put(tools,Txt("Drag to reorder",12,Muted)).Margin=M(10);
            saveQueueButton=Put(tools,Btn("Save as playlist",SavePlayingOrder,"\uE74E","light","Save all songs in the displayed order"),1);
            saveQueueButton.Margin=M(0,0,5);
            queuePopup.Child=Box(body,White,"#C8CAC4",12,6);
            queuePopup.Closed+=delegate{CancelSongDrag();queueRows.ItemsSource=null;};
        }
        FillQueue();queuePopup.IsOpen=true;
        queueRows.Focus();
    }
}
}
