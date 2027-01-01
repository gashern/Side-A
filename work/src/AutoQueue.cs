using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace SideA {
partial class MainView {
    enum LineState { Waiting, Searching, Saving, Saved, Skipped, Failed }

    sealed class AutoItem : INotifyPropertyChanged {
        public string Query {get; private set;}
        public int Number {get; private set;}
        public string Detail {get; private set;}
        public string Url="";
        public Recording Match;
        public Track PendingTags;
        public LineState State {get; private set;}
        public string Status {get{return State.ToString();}}
        public string Tint {get{return State==LineState.Saved?Green:State==LineState.Failed?Rust:
            State==LineState.Saving||State==LineState.Searching?Ink:Muted;}}
        public event PropertyChangedEventHandler PropertyChanged;
        public AutoItem(string query,int index){
            Query=query;Number=index;Set(LineState.Waiting,"In queue");
        }
        public void Set(LineState state,string text){
            State=state;Detail=text;
            if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));
        }
    }

    string autoDraft="";
    List<AutoItem> autoItems;
    AutoWindow autoWindow;
    static string[] AutoLines(string text){
        return (text??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
            .Select(x=>x.Trim().TrimStart('\uFEFF').Trim()).Where(x=>x.Length!=0).ToArray();
    }
    static string AutoKey(string term){
        var link=Browse.Video(term);
        return link!=null?link:"query "+Regex.Replace(term,@"\s+"," ").ToUpperInvariant();
    }
    void OpenAutoList(string pasted){
        if(page!=4||busy||importing||closing||autoWindow!=null)return;
        CancelCombined();CloseCombinedPlayer();StopPreview();StopWatching();ShowCombinedRows(false);
        if(!String.IsNullOrWhiteSpace(pasted)){
            string previous=autoItems==null?autoDraft:String.Join(Environment.NewLine,
                autoItems.Where(x=>x.State==LineState.Waiting||x.State==LineState.Failed).Select(x=>x.Query));
            autoDraft=previous.TrimEnd()+(previous.Trim()==""?"":Environment.NewLine)+pasted;
            autoItems=null;
        }
        autoWindow=new AutoWindow(this);
        try{autoWindow.ShowDialog();}
        finally{autoWindow=null;RememberAutoList();Save();UpdateAutoShortcut();if(!closing){SyncCombined();combinedText.Focus();}}
    }
    bool HasSavedMp3(string url){
        return lib.Items.Any(t=>!t.IsLink&&Browse.Video(t.VideoUrl)==url&&
            t.FilePath.EndsWith(".mp3",StringComparison.OrdinalIgnoreCase)&&File.Exists(t.FilePath));
    }
    async Task<bool> MatchLine(AutoItem line,CancellationToken ct){
        // An interrupted transfer has already picked a video. Keep that choice
        // even if search results change by the time the app is reopened.
        if(line.Url!=""&&Browse.Video(line.Url)!=null)return true;
        string query=line.Query;
        line.Match=null;line.Url=Browse.Video(query);
        if(line.Url!=null)return true;
        if(!query.Any(Char.IsLetterOrDigit)||Regex.IsMatch(query,@"^(?:[a-z]:[\\/]|[\\/]|file:|www\.)",RegexOptions.IgnoreCase)||
           query.Any(c=>Char.IsControl(c)&&c!='\t')||Browse.Target(query,"")==null){
            line.Set(LineState.Failed,"Enter a search of up to 260 characters or one YouTube video link.");return false;
        }
        line.Set(LineState.Searching,"Looking for the first visible match…");
        List<Recording> visible;
        int total;
        string message="";
        if(query==comboQuery&&comboList.Count>0){
            visible=CombinedOrder();total=comboList.Count;
        }else{
            var result=await FindCombinedRows(query,lib.CombinedSource==4,ct);
            total=result.Rows.Count;message=result.Message;
            visible=RankVideos(result.Rows,lib.Hidden,lib.StudioFirst,lib.CombinedOrder);
        }
        ct.ThrowIfCancellationRequested();
        if(visible.Count==0){
            line.Set(LineState.Failed,total>0?"All matches are hidden by your filters.":message!=""?message:"No matching videos found.");
            return false;
        }
        line.Match=visible[0];line.Url=line.Match.Video;
        return true;
    }
    async Task TransferLine(AutoItem line,Track metadata,IProgress<TransferProgress> progress,CancellationToken ct){
        var entry=new Result{Title=metadata==null?line.Query:metadata.Title,When=DateTime.Now.ToString("MMM d, yyyy   h:mm tt")};
        int rate=lib.Bitrate,pattern=lib.Naming;string output=lib.Output;
        line.Set(LineState.Saving,metadata==null?"Reading video information…":metadata.Title);
        if(metadata!=null){
            line.PendingTags=new Track();
            line.PendingTags.SetMetadata(metadata);
        }
        RememberAutoList();Save();
        try{
            var item=await Task.Run(()=>Download.Start(line.Url,output,rate,pattern,metadata,ct,progress),ct);
            // Once the file is committed it belongs in History, even if Stop was just pressed.
            AcceptDownload(item,entry,rate);
            line.Set(LineState.Saved,Path.GetFileName(item.FilePath));
        }catch(Exception e){
            ct.ThrowIfCancellationRequested();
            entry.Message=e is OperationCanceledException?"The transfer timed out.":Encoder.Reason(e);
            line.Set(LineState.Failed,entry.Message);
        }
        RecordResult(entry);
    }
    async Task RunAutoQueue(AutoWindow view){
        if(busy||importing||closing||autoItems==null)return;
        busy=true;
        var job=stop=new CancellationTokenSource();var ct=job.Token;
        var saved=autoItems.Where(x=>x.State==LineState.Saved).ToList();
        var videos=new HashSet<string>(saved.Select(x=>x.Url),StringComparer.Ordinal);
        var requests=new HashSet<string>(saved.Select(x=>AutoKey(x.Query)),StringComparer.Ordinal);
        AutoItem active=null;
        try{
            view.BeginRun();
            RememberAutoList();Save();
            var checkpoint=System.Diagnostics.Stopwatch.StartNew();
            foreach(var line in autoItems){
                if(line.State!=LineState.Waiting)continue;
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                ct.ThrowIfCancellationRequested();
                active=line;
                view.BeginLine(line);
                string key=AutoKey(line.Query);
                try{
                    if(!requests.Add(key)){line.Set(LineState.Skipped,"Repeated entry in this list.");continue;}
                    if(!await MatchLine(line,ct))continue;
                    if(!videos.Add(line.Url)){line.Set(LineState.Skipped,"The same video was already picked in this list.");continue;}
                    if(lib.SkipSaved&&HasSavedMp3(line.Url)){line.Set(LineState.Skipped,"An MP3 for this video is already in your library.");continue;}
                    Track tags=line.PendingTags??(line.Match==null?null:CombinedTags(line.Match));
                    if(tags==null&&!combinedEdits.TryGetValue(line.Url,out tags))tags=lib.Items.FirstOrDefault(x=>x.VideoUrl==line.Url);
                    var observer=new Progress<TransferProgress>(p=>{
                        if(stop==job&&!ct.IsCancellationRequested&&line==active)view.Transfer(line,p);
                    });
                    await TransferLine(line,tags,observer,ct);
                }catch(Exception e){
                    if(ct.IsCancellationRequested){
                        line.Set(LineState.Waiting,"Stopped here. Resume to try again.");break;
                    }
                    line.Set(LineState.Failed,e is InvalidDataException?e.Message:"Search failed. Retry this entry.");
                }finally{
                    active=null;view.EndLine(line);
                    bool transferred=line.State==LineState.Saved||line.State==LineState.Failed&&!String.IsNullOrEmpty(line.Url);
                    if(line.State!=LineState.Waiting){line.Match=null;line.PendingTags=null;}
                    if(transferred||checkpoint.ElapsedMilliseconds>=1000){
                        RememberAutoList();Save();checkpoint.Restart();
                    }
                }
            }
        }catch(OperationCanceledException){}
        finally{
            busy=false;stop=null;job.Dispose();
            RenderTracks();SyncVideo();RememberAutoList();Save();
            view.EndRun();
            if(closing)Close();
        }
    }
}
}
