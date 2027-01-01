using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace SideA {
partial class MainView {
    MediaPlayer player=new MediaPlayer();
    readonly DispatcherTimer ticker=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
    readonly Button stopButton=Btn("Stop",null,"\uE71A","bare","Stop playback and clear the queue");
    readonly TextBlock time=Txt("",12,Muted,true);
    readonly TextBlock songTitle=Txt("",14,Ink,true),playState=Txt("Now playing",12,Rust,true);
    Button pauseButton;
    Slider seek;
    Grid transport,normalFooter;
    string playing;
    bool paused,updatingSeek,dragging;

    UIElement MakeFooter(){
        var bar=Col(0,0);bar.Margin=M(26,0,26);
        normalFooter=Put(bar,Row(0,-1,0,0),0,1);
        var logo=Put(normalFooter,Glyph("\uE9D9"));logo.Foreground=B(Rust);logo.Margin=M(0,0,10);
        Put(normalFooter,status,1);
        autoShortcut=Put(normalFooter,Btn("",ReopenAutoList,null,"light","Open the saved Auto list"),2);
        autoShortcut.Margin=M(10);UpdateAutoShortcut();
        Put(normalFooter,Btn("Quick help",QuickHelp,"\uE897","bare","Using Side A and loading test tones"),3).Margin=M(14);
        transport=Put(bar,MakePlayerControls());
        ticker.Tick+=delegate{RefreshTime();};
        UpdatePlayer();
        var b=Box(bar,White,Line,0);b.BorderThickness=M(0,1);return b;
    }
    void UpdateFooterLayout(){
        if(transport==null)return;
        bool active=playing!=null;
        transport.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        normalFooter.Height=active?34:52;
        normalFooter.Visibility=!active||page!=0&&page!=2?Visibility.Visible:Visibility.Collapsed;
    }
    Slider MakeSeekBar(){
        var bar=new Slider{
            Style=(Style)FindResource("SeekBar"),Minimum=0,Maximum=1,Height=28,VerticalAlignment=VerticalAlignment.Center,
            IsMoveToPointEnabled=true,IsEnabled=false,SmallChange=5,LargeChange=15,ToolTip="Seek through this track"
        };
        AutomationProperties.SetName(bar,"Playback position in seconds");
        bar.ValueChanged+=delegate{
            if(updatingSeek||!bar.IsEnabled||playing==null)return;
            ShowTime(bar.Value);
            if(!dragging)SeekToPosition();
        };
        bar.AddHandler(Thumb.DragStartedEvent,new DragStartedEventHandler((s,e)=>{dragging=true;}));
        bar.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((s,e)=>{
            dragging=false;if(playing!=null&&bar.IsEnabled)SeekToPosition();
        }));
        return bar;
    }
    static string ClockText(double seconds){
        var t=TimeSpan.FromSeconds(Math.Floor(Math.Max(0,seconds)));
        return t.TotalHours>=1?((int)t.TotalHours)+t.ToString(@"\:mm\:ss"):t.ToString(@"m\:ss");
    }
    void ShowTime(double position){
        time.Text=ClockText(position)+"  /  "+(seek.IsEnabled?ClockText(seek.Maximum):"–:––");
    }
    void RefreshTime(){
        if(playing==null||dragging)return;
        double position=player.Position.TotalSeconds;
        var total=player.NaturalDuration;
        updatingSeek=true;
        try{
            seek.IsEnabled=total.HasTimeSpan&&total.TimeSpan.TotalSeconds>0;
            if(seek.IsEnabled){seek.Maximum=total.TimeSpan.TotalSeconds;seek.Value=Math.Min(position,seek.Maximum);}
            ShowTime(position);
        }finally{updatingSeek=false;}
    }
    void SeekToPosition(){
        try{
            player.Position=TimeSpan.FromSeconds(seek.Value);
            ShowTime(seek.Value);
        }catch(InvalidOperationException){RefreshTime();}
    }
    // Track changes should not rebuild the library, recheck every file on
    // disk, move keyboard focus or disturb the user's selection.
    readonly List<Action> trackIndicators=new List<Action>(),historyIndicators=new List<Action>();
    void BindPlaybackRow(List<Action> indicators,string path,Button control,Border surface,TextBlock title,string hint){
        int previous=-1;
        Action refresh=()=>{
            bool current=SameFile(playing,path);
            int state=current?(paused?2:1):0;
            if(state==previous)return;
            previous=state;
            surface.Background=B(current?Peach:White);
            title.Foreground=B(current?Rust:Ink);
            control.Content=Glyph(current&&!paused?"\uE71A":"\uE768");
            string action=current?(paused?"Resume preview":"Stop preview"):hint;
            NameButton(control,action,action);
        };
        indicators.Add(refresh);refresh();
    }
    void RefreshPlaybackRows(){
        if(page==0){foreach(var refresh in trackIndicators)refresh();RefreshPlaylistIndicators();}
        if(page==2)foreach(var refresh in historyIndicators)refresh();
    }
    void TogglePause(){
        if(playing==null)return;
        if(paused){player.Play();ticker.Start();}
        else{player.Pause();ticker.Stop();RefreshTime();}
        paused=!paused;UpdatePlayer();RefreshPlaybackRows();
    }
    void ResetMedia(){
        playing=null;paused=false;dragging=false;ticker.Stop();
        if(player!=null)player.Close();
        if(seek==null)return;
        seek.IsEnabled=false;seek.Value=0;seek.Maximum=1;
        time.Text="";songTitle.Text="";songTitle.ToolTip=null;
    }
    void StopPreview(){
        if(queuePopup!=null)queuePopup.IsOpen=false;
        playQueue=null;ResetMedia();
        if(transport!=null)UpdatePlayer();
    }
    void FinishPreview(string message,bool warn){
        StopPreview();RefreshPlaybackRows();Info(message,warn);
    }
    // Each open owns its callbacks. An event from an old file must not
    // advance or stop a newer track after rapid Next clicks.
    void StartCurrent(bool hold,int direction){
        if(playQueue!=null)playQueue.ClearRequest();
        ResetMedia();
        while(playQueue!=null&&!closing){
            var track=playQueue.Current;
            if(File.Exists(track.FilePath)){
                var current=new MediaPlayer{Volume=lib.Volume/100.0,IsMuted=lib.Muted};
                player=current;playing=track.FilePath;paused=hold;
                current.MediaOpened+=delegate{
                    if(player==current&&playing!=null)RefreshTime();
                };
                current.MediaEnded+=delegate{
                    if(player==current&&playing!=null)SongEnded();
                };
                current.MediaFailed+=delegate{
                    if(player!=current||playing==null||playQueue==null||closing)return;
                    if(playQueue.SkipBroken(direction,lib.Repeat))StartCurrent(paused,direction);
                    else FinishPreview("No more playable tracks. Check the file or audio codec.",true);
                };
                try{
                    current.Open(new Uri(track.FilePath,UriKind.Absolute));
                    if(hold)current.Pause();
                    else{current.Play();ticker.Start();}
                }catch(Exception){
                    ResetMedia();
                    if(!playQueue.SkipBroken(direction,lib.Repeat))break;
                    continue;
                }
                UpdatePlayer();ShowTime(0);RefreshPlaybackRows();
                return;
            }
            if(!playQueue.SkipBroken(direction,lib.Repeat))break;
        }
        FinishPreview("No more playable tracks. A file may have moved.",true);
    }
}
}
