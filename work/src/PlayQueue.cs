using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace SideA {
partial class MainView {
    static bool SameFile(string a,string b){
        return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    }

    // Capture the displayed order once. Typing in Search or switching tabs
    // while listening should not silently replace the remaining songs.
    sealed class PlayQueue {
        readonly List<Track> original;
        readonly Random random;
        public readonly List<Track> Songs=new List<Track>();
        public readonly bool FromHistory;
        public string PlaylistName;
        public int Index;
        Track requestedNext;
        public bool HasRequest {get{return requestedNext!=null&&Index+1<Songs.Count&&Songs[Index+1]==requestedNext;}}
        public void ClearRequest(){requestedNext=null;}
        public Track Current {get{return Songs[Index];}}

        public PlayQueue(IEnumerable<Track> source,bool history,Random rng){
            FromHistory=history;random=rng;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            original=source.Where(t=>!t.IsLink&&seen.Add(t.FilePath)&&File.Exists(t.FilePath)).ToList();
        }
        public bool Arrange(string start,bool shuffle){
            Songs.Clear();Songs.AddRange(original);
            if(Songs.Count==0)return false;
            Index=start==null?0:Songs.FindIndex(x=>SameFile(x.FilePath,start));
            if(Index<0)return false;
            if(!shuffle)return true;
            // A single permutation gives Previous and Next a stable order.
            // Pin an explicitly selected track first. Shuffle the whole list for Play all.
            if(start!=null)Swap(0,Index);
            int first=start==null?0:1;
            for(int i=Songs.Count-1;i>first;i--)Swap(i,random.Next(first,i+1));
            Index=0;
            if(requestedNext!=null)Position(Songs,Current,requestedNext,true);
            return true;
        }
        // A queue can originate from Library, History or a saved playlist.
        // Match by path even when those views use different Track objects.
        static void Position(List<Track> list,Track keep,Track requested,bool next){
            list.RemoveAll(x=>SameFile(x.FilePath,requested.FilePath));
            list.Insert(next?list.IndexOf(keep)+1:list.Count,requested);
        }
        public void Enqueue(Track song,bool next){
            var keep=Current;
            if(SameFile(song.FilePath,keep.FilePath))return;
            var requested=Songs.FirstOrDefault(t=>SameFile(t.FilePath,song.FilePath))??song;
            Position(Songs,keep,requested,next);
            Position(original,keep,requested,next);
            Index=Songs.IndexOf(keep);
            if(next)requestedNext=requested;
            else if(requestedNext==requested)ClearRequest();
        }
        public void Move(int start,int end,bool shuffled){
            var keep=Current;
            var moving=Songs[start];Songs.RemoveAt(start);Songs.Insert(end,moving);
            Index=Songs.IndexOf(keep);
            if(!HasRequest)ClearRequest();
            if(!shuffled){original.Clear();original.AddRange(Songs);}
        }
        void Swap(int a,int b){var t=Songs[a];Songs[a]=Songs[b];Songs[b]=t;}
        public bool CanMove(int direction,RepeatMode repeat){
            return Songs.Count>1&&(repeat==RepeatMode.All||(direction<0?Index>0:Index+1<Songs.Count));
        }
        public bool Step(int direction,RepeatMode repeat){
            if(!CanMove(direction,repeat))return false;
            Index=(Index+direction+Songs.Count)%Songs.Count;
            return true;
        }
        // Drop failed files from both orders. Repeat can never cycle endlessly
        // through a set of missing or unsupported sources.
        public bool SkipBroken(int direction,RepeatMode repeat){
            original.Remove(Current);
            Songs.RemoveAt(Index);
            if(Songs.Count==0)return false;
            if(direction<0)Index--;
            if(Index>=0&&Index<Songs.Count)return true;
            if(repeat!=RepeatMode.All)return false;
            Index=direction<0?Songs.Count-1:0;return true;
        }
        public void Remove(HashSet<string> paths){
            var keep=Current;
            Songs.RemoveAll(x=>paths.Contains(x.FilePath));
            original.RemoveAll(x=>paths.Contains(x.FilePath));
            Index=Songs.IndexOf(keep);
            if(!HasRequest)ClearRequest();
        }
    }

    readonly Random shuffleRandom=new Random();
    PlayQueue playQueue;
    void PlayLibrary(){StartQueue(null,false);}
    void Play(string path){
        if(SameFile(path,playing)){
            if(paused)TogglePause();else FinishPreview("Playback stopped.",false);
            return;
        }
        StartQueue(path,page==2);
    }
    void StartQueue(string start,bool fromHistory){
        IEnumerable<Track> source;
        if(fromHistory){
            source=lib.History.Where(h=>h.Ok&&!String.IsNullOrWhiteSpace(h.Path)).Select(h=>
                lib.Items.FirstOrDefault(t=>SameFile(t.FilePath,h.Path))??new Track{FilePath=h.Path,Title=h.Title});
        }else source=VisibleItems().Where(t=>!collapsed.Contains(t.Group));
        BeginListening(source,start,fromHistory,null);
    }
    void BeginListening(IEnumerable<Track> source,string start,bool fromHistory,string playlistName){
        var order=new PlayQueue(source,fromHistory,shuffleRandom){PlaylistName=playlistName};
        if(!order.Arrange(start,lib.Shuffle)){
            Info(start==null?"No playable files are visible.":"This file has moved or was deleted.",true);
            return;
        }
        playQueue=order;
        StartCurrent(false,1);
    }
    void RemoveFromPlayback(List<Track> entries){
        if(playQueue==null||playQueue.FromHistory||playQueue.PlaylistName!=null)return;
        var paths=new HashSet<string>(entries.Select(t=>t.FilePath),StringComparer.OrdinalIgnoreCase);
        if(paths.Contains(playing)){StopPreview();return;}
        playQueue.Remove(paths);UpdatePlayer();
    }
    void MoveSong(int direction){
        if(playQueue!=null&&playQueue.Step(direction,lib.Repeat))StartCurrent(paused,direction);
    }
    void SongEnded(){
        if(playQueue==null||playing==null||closing)return;
        // Play next wins once over Repeat One, leaving the repeat preference intact.
        if(playQueue.HasRequest){
            playQueue.Step(1,lib.Repeat);StartCurrent(false,1);
        }else if(lib.Repeat==RepeatMode.One||(lib.Repeat==RepeatMode.All&&playQueue.Songs.Count==1)){
            StartCurrent(false,1);
        }else if(playQueue.Step(1,lib.Repeat))StartCurrent(false,1);
        else FinishPreview("Playback finished.",false);
    }
    void ToggleShuffle(){
        lib.Shuffle=!lib.Shuffle;
        if(playQueue!=null)playQueue.Arrange(playing,lib.Shuffle);
        UpdatePlayer();Save();
    }
    void CycleRepeat(){
        lib.Repeat=lib.Repeat==RepeatMode.Off?RepeatMode.All:lib.Repeat==RepeatMode.All?RepeatMode.One:RepeatMode.Off;
        UpdatePlayer();Save();
    }
    bool HandlePlaybackKey(KeyEventArgs e){
        if(playing==null)return false;
        switch(e.Key){
            case Key.MediaNextTrack:MoveSong(1);return true;
            case Key.MediaPreviousTrack:MoveSong(-1);return true;
            case Key.MediaPlayPause:if(!e.IsRepeat)TogglePause();return true;
            case Key.MediaStop:FinishPreview("Playback stopped.",false);return true;
        }
        if(Keyboard.Modifiers!=ModifierKeys.Control||Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)return false;
        if(e.Key==Key.Right){MoveSong(1);return true;}
        if(e.Key==Key.Left){MoveSong(-1);return true;}
        if(e.Key==Key.Space){if(!e.IsRepeat)TogglePause();return true;}
        return false;
    }
}
}
