using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SideA {
partial class MainView {
    Button startDownload,stopDownload,pasteButton,webGo,outputChange;
    Grid webEntry;
    StackPanel alternateSources;
    Button[] webRates=new Button[4];
    TextBlock downloadHint,outputPath,headline,explain;
    ProgressBar downloadMeter;
    bool downloading;
    string ActiveVideo(){return String.IsNullOrEmpty(lastUrl)?Browse.Video(webText.Text):Browse.Video(lastUrl);}
    internal void OpenVideo(string value){string url=Browse.Video(value);if(url!=null)LoadVideo(url);}
    UIElement MakeDownloadPanel(){
        var shell=Col(8,0,0,0);
        var bar=Put(shell,Row(-1,0,0,0,0),0,1);bar.Margin=M(0,9,0,2);
        var dir=Put(bar,Stack());dir.VerticalAlignment=VerticalAlignment.Center;dir.Margin=M(0,0,6);
        Put(dir,Txt("Save MP3 to",12,Muted,true));
        outputPath=Put(dir,Txt("",13,Ink,true));outputPath.Margin=M(0,3);
        outputChange=Put(bar,Btn("Change",()=>{
            if(busy)return;
            var p=PickFolder("Save downloaded MP3s to",lib.Output);
            if(p==null)return;
            lib.Output=p;Save();UpdateExport();SyncVideo();
        },null,"link"),1);
        var open=Put(bar,Btn("",()=>{
            try{Directory.CreateDirectory(lib.Output);OpenDirectory(lib.Output);}catch(Exception e){Info(e.Message,true);}
        },"\uE838","border","Open MP3 folder"),2);open.Margin=M(0,0,23);
        var options=Put(bar,Stack(true),3);
        for(int i=0;i<bits.Length;i++){
            int idx=i;
            var b=webRates[i]=Put(options,Btn(bits[i].ToString(),()=>{
                if(busy)return;
                lib.Bitrate=bits[idx];Save();UpdateExport();SyncVideo();
            },null,"border",bits[i]+" kbps MP3"));
            b.Padding=M(9,5,9,5);b.Height=35;b.Margin=M(2,0,2);
        }
        Put(options,Txt("kbps",12,Muted)).Margin=M(6,0,19);
        startDownload=Put(bar,Btn("Download MP3",()=>DownloadVideo(ActiveVideo()),"\uE896","hot","Save audio from one authorized video   Ctrl+Enter"),4);
        stopDownload=Put(bar,Btn("Cancel download",CancelDownload,"\uE711","dark"),4);
        foreach(var b in new[]{startDownload,stopDownload}){b.Height=44;b.Width=173;b.FontSize=14;}
        downloadHint=Put(shell,Txt("",12,Muted),0,2);downloadHint.Margin=M(0,6,0,1);
        downloadMeter=Put(shell,new ProgressBar{Height=4,Value=0,Maximum=100,Foreground=B(Hot),Background=B(Line),BorderThickness=new Thickness(0),Margin=M(0,5,0,0)},0,3);
        return shell;
    }
    void SyncVideo(){
        if(startDownload==null)return;
        if(page==4)SyncCombined();
        tagButton.IsEnabled=!busy&&!importing;
        ShowTags();
        string url=ActiveVideo();
        bool ready=url!=null;
        startDownload.Visibility=downloading?Visibility.Collapsed:Visibility.Visible;
        stopDownload.Visibility=downloading?Visibility.Visible:Visibility.Collapsed;
        downloadMeter.Visibility=downloading?Visibility.Visible:Visibility.Collapsed;
        startDownload.IsEnabled=!busy&&!importing&&ready;
        outputChange.IsEnabled=!busy;
        outputPath.Text=lib.Output;outputPath.ToolTip=lib.Output;
        webGo.Content=Browse.Video(webText.Text)!=null?"Preview":"Search";
        pasteButton.IsEnabled=webGo.IsEnabled=webEntry.IsEnabled=bookmark.IsEnabled=choose.IsEnabled=presets.IsEnabled=alternateSources.IsEnabled=!downloading;
        for(int i=0;i<webRates.Length;i++){
            bool chosen=bits[i]==lib.Bitrate;
            webRates[i].IsEnabled=!busy;webRates[i].Background=B(chosen?Ink:White);
            webRates[i].Foreground=B(chosen?White:Ink);webRates[i].BorderBrush=B(chosen?Ink:Line);
        }
        if(downloading)return;
        if(ready){
            headline.Text="Ready to download";
            explain.Text="Video  "+url.Substring(url.Length-11)+"   ·   "+lib.Bitrate+" kbps MP3\nChoose Download MP3 to save the audio, or Preview to check the video.";
        }else{
            headline.Text="YouTube to MP3";
            explain.Text="Paste a video link above or search for a title and open a result.\nChoose your bitrate and folder below, then select Download MP3.";
        }
        downloadHint.Text=(ready?"Video  "+url.Substring(url.Length-11)+"   •   ":"")+"Only download videos and audio you’re authorized to save and convert using this method.";
        downloadHint.ToolTip=downloadHint.Text;downloadHint.Foreground=B(Muted);
    }
    void PasteVideo(){
        if(downloading)return;
        try{
            string url=Browse.Video(Clipboard.GetText());
            if(url==null){Info("Copy a single YouTube video link first. Playlists and channel links are not supported.",true);webText.Focus();return;}
            LoadVideo(url);
        }catch(Exception e){Info("Can't read the clipboard. Paste into the search box instead. "+e.Message,true);}
    }
    void LoadVideo(string url){
        if(downloading)return;
        ClearStage();lastDownloaded=null;CloseWeb();ShowPage(1);lastUrl=null;webText.Text=url;
        webText.Focus();webText.SelectAll();SyncVideo();
        Info("Ready   •   Choose Download MP3 or press Ctrl+Enter.");
    }
    void CancelDownload(){
        if(downloading&&stop!=null){stopDownload.IsEnabled=false;cancel.IsEnabled=false;stop.Cancel();Info("Cancelling…");}
    }
    void StatusTransfer(double value,string text){
        if(combinedTransfer){
            combinedMeter.Value=value;
            combinedDownload.Content=text+"   ·   Cancel";Info(text+"   •   "+lib.Output);
        }
        progress.Value=downloadMeter.Value=value;
        summary.Text=text;detail.Text="YouTube   ·   "+lib.Bitrate+" kbps";
        downloadHint.Text="Saving to   "+lib.Output;downloadHint.ToolTip=lib.Output;Info(text);
        if(!combinedTransfer&&intro.Visibility==Visibility.Visible){headline.Text=text;explain.Text="The MP3 will appear in Library and History after verification.";}
    }
    void DownloadVideo(string link){RunTransfer(link,null,false);}
    void AcceptDownload(Track item,Result entry,int rate){
        entry.Title=item.Title;entry.Path=item.FilePath;entry.Message="YouTube   ·   "+rate+" kbps";entry.Ok=true;
        var prior=lib.Items.FirstOrDefault(x=>x.IsLink&&x.VideoUrl==item.VideoUrl);
        if(prior!=null)lib.Items.Remove(prior);
        lib.Items.Add(item);
        collapsed.Remove(item.Group);
    }
    void RecordResult(Result entry){
        lib.History.Insert(0,entry);
        if(lib.History.Count>150)lib.History.RemoveRange(150,lib.History.Count-150);
    }
    async void RunTransfer(string link,Track selectedTags,bool combined){
        if(busy||importing){Info("Wait for the current operation to finish.");return;}
        string url=Browse.Video(link);
        if(url==null){Info("Paste a YouTube video link or open a single result first.",true);return;}
        StopPreview();StopWatching();
        string id=url.Substring(url.Length-11);
        var prior=lib.Items.FirstOrDefault(x=>x.VideoUrl==url);
        var chosen=combined?selectedTags:PreparedTags(url);
        var saved=chosen??prior;
        var entry=new Result{Title=saved==null?"YouTube "+id:saved.Title,When=DateTime.Now.ToString("MMM d, yyyy   h:mm tt")};
        string dir=lib.Output;int rate=lib.Bitrate;int pattern=lib.Naming;
        combinedTransfer=combined;busy=downloading=true;
        stop=new CancellationTokenSource();var token=stop.Token;
        add.IsEnabled=folder.IsEnabled=false;stopDownload.IsEnabled=cancel.IsEnabled=true;
        if(combined)CloseCombinedPlayer();
        else{CloseWeb();lastUrl=null;webText.Text=url;ClearStage();}
        SyncVideo();RenderTracks();StatusTransfer(0,"Reading video information…");
        var operation=stop;
        var observer=new Progress<TransferProgress>(p=>{
            if(stop==operation&&downloading&&!token.IsCancellationRequested)StatusTransfer(p.Value,p.Caption);
        });
        bool cancelled=false;
        try{
            Track item=await Task.Run(()=>Download.Start(url,dir,rate,pattern,saved,token,observer));
            AcceptDownload(item,entry,rate);
            if(!combined)lastDownloaded=item;
        }catch(Exception e){
            cancelled=token.IsCancellationRequested||e is OperationCanceledException;
            entry.Message=cancelled?"Cancelled":((e is IOException||e is InvalidDataException)?e.Message:Encoder.Reason(e));
        }finally{
            combinedTransfer=false;busy=downloading=false;stop.Dispose();stop=null;add.IsEnabled=folder.IsEnabled=true;
            if(!cancelled)RecordResult(entry);
            if(page==2)RenderHistory();
            RenderTracks();SyncVideo();
            if(entry.Ok){
                if(!combined)headline.Text="MP3 saved";
                if(!combined)explain.Text=Path.GetFileName(entry.Path)+"\nOpen History to play it or Match tags to find a recording.";
                Info("Saved   •   "+entry.Path);
                downloadHint.Text="Saved   •   "+entry.Path;downloadHint.ToolTip=entry.Path;downloadHint.Foreground=B(Green);
            }else{
                if(chosen!=null&&!closing&&!combined)Stage(chosen,url);
                if(!combined)headline.Text=cancelled?"Download cancelled":"Couldn’t save this video";
                if(!combined)explain.Text=cancelled?"No MP3 was saved. You can try another link.":entry.Message;
                Info(entry.Message,!cancelled);downloadHint.Text=entry.Message;downloadHint.ToolTip=entry.Message;
                downloadHint.Foreground=B(cancelled?Muted:Rust);
            }
            Save();
            if(closing)Close();
        }
    }
}
}
