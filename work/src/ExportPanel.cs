using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SideA {
partial class MainView {
    TextBlock namePreview,location,summary,detail;
    Button export,cancel;
    readonly StackPanel history=Stack();
    readonly Button[] rates=new Button[4];
    readonly int[] bits={128,192,256,320};
    readonly string[] patterns={"Artist - Title","Title only","Original file name"};
    Button naming;
    ProgressBar progress;
    StackPanel controls;
    UIElement MakeExport(){
        var p=Stack();p.Margin=new Thickness(20);
        var top=Put(p,Row(-1,0));
        Put(top,Txt("MP3 export",20,Ink,true));
        var chip=Box(Txt("MP3",11,Rust,true),Peach,"Transparent",5);chip.Padding=M(9,5,9,5);Put(top,chip,1);
        Separate(p,16);
        controls=Put(p,Stack());
        var rateRow=Put(controls,Row(-1,0));
        Put(rateRow,Txt("Bitrate",14,Ink,true));Put(rateRow,Txt("kbps",12,Muted),1);
        var opts=Put(controls,Row(-1,-1,-1,-1));opts.Margin=M(-2,9,-2,0);
        for(int i=0;i<4;i++){
            int index=i;
            rates[i]=Put(opts,Btn(bits[i].ToString(),()=>{lib.Bitrate=bits[index];Save();UpdateExport();},null,"border"),i);
            rates[i].Margin=M(2,0,2);rates[i].Height=35;
        }
        Put(controls,Txt("File name",14,Ink,true)).Margin=M(0,18,0,8);
        naming=Put(controls,Btn("",()=>{
            lib.Naming=(lib.Naming+1)%patterns.Length;Save();UpdateExport();
        },null,"border","Switch between artist and title, title only, and original name"));
        naming.Height=37;naming.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        namePreview=Put(controls,Txt("",12,Muted));namePreview.Margin=M(1,6);
        Put(controls,Txt("Save to",14,Ink,true)).Margin=M(0,17,0,8);
        var fold=Put(controls,Row(-1,0));location=Put(fold,Txt("",13,Ink));location.Margin=M(0,0,5);
        var change=Put(fold,Btn("Change",()=>{
            var dir=PickFolder("Save MP3 files to",lib.Output);
            if(dir!=null){lib.Output=dir;Save();UpdateExport();}
        },null,"link"),1);change.Padding=M(6,2,4,2);change.MinHeight=24;
        Separate(p,16);
        summary=Put(p,Txt("No files selected",15,Ink,true));
        detail=Put(p,Txt("",12,Muted));detail.Margin=M(0,5,0,13);
        progress=Put(p,new ProgressBar{Height=5,Minimum=0,Maximum=100,Foreground=B(Hot),Background=B(Line),BorderThickness=new Thickness(0),Visibility=Visibility.Collapsed,Margin=M(0,1,0,10)});
        export=Put(p,Btn("Export MP3",StartExport,"\uE896","hot","Convert visible, selected files   Ctrl+Enter"));export.Height=44;export.FontSize=15;
        cancel=Put(p,Btn("Cancel export",()=>{if(stop!=null){stop.Cancel();cancel.IsEnabled=false;}},"\uE711","dark"));cancel.Visibility=Visibility.Collapsed;cancel.Height=44;
        var open=Put(p,Btn("Open output folder",()=>{
            try{Directory.CreateDirectory(lib.Output);OpenDirectory(lib.Output);}catch(Exception e){Info(e.Message,true);}
        },"\uE838"));open.Margin=M(0,6,0,0);
        var b=Box(p);b.VerticalAlignment=VerticalAlignment.Top;
        return new ScrollViewer{Content=b,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
    void UpdateExport(){
        if(namePreview==null)return;
        if(page==1)SyncVideo();else if(page==4)SyncCombined();
        var all=VisibleItems().Where(t=>!t.IsLink).ToList();var sel=all.Where(t=>t.Selected).ToList();
        UpdatePlaylistSelection(sel.Count);
        select.Content=sel.Count==all.Count?"Deselect all":"Select all";
        remove.Visibility=sel.Count==0?Visibility.Collapsed:Visibility.Visible;
        for(int i=0;i<bits.Length;i++){
            rates[i].Background=B(bits[i]==lib.Bitrate?Ink:White);rates[i].Foreground=B(bits[i]==lib.Bitrate?White:Ink);
            rates[i].BorderBrush=B(bits[i]==lib.Bitrate?Ink:Line);
        }
        var pattern=Row(-1,0);
        Put(pattern,Txt(patterns[lib.Naming],13));Put(pattern,Glyph("\uE8AB",14),1);
        naming.Content=pattern;
        namePreview.Text=sel.Count>0?sel[0].Name(lib.Naming):new[]{"Artist - Title.mp3","Title.mp3","Original name.mp3"}[lib.Naming];namePreview.ToolTip=namePreview.Text;
        location.Text=lib.Output;location.ToolTip=lib.Output;
        controls.IsEnabled=!busy;
        export.IsEnabled=!busy&&!importing&&sel.Any();
        export.Visibility=busy?Visibility.Collapsed:Visibility.Visible;
        cancel.Visibility=progress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        if(busy)return;
        summary.Text=sel.Count==0?"No files selected":sel.Count+(sel.Count==1?" file selected":" files selected");
        long seconds=sel.Sum(t=>t.Seconds);
        detail.Text=sel.Count>0&&sel.All(t=>t.Seconds>0)?Track.Duration(seconds)+" total   ·   About "+(seconds*lib.Bitrate/8000.0).ToString("0.0")+" MB":"Original files stay untouched.";
    }
    async void StartExport(){
        if(busy||importing)return;
        var queue=Selected();if(!queue.Any())return;
        ShowLibraryTools(true);StopPreview();
        try{Directory.CreateDirectory(lib.Output);}catch(Exception e){Info("Select another output folder. "+e.Message,true);return;}
        int passed=0,failed=0;bool cancelled=false;
        busy=true;stop=new CancellationTokenSource();var token=stop.Token;cancel.IsEnabled=true;progress.Value=0;
        add.IsEnabled=folder.IsEnabled=false;
        RenderTracks();
        try{
            for(int i=0;i<queue.Count;i++){
                if(token.IsCancellationRequested){cancelled=true;break;}
                var t=queue[i];int idx=i;
                summary.Text="Exporting "+(i+1)+" of "+queue.Count;
                detail.Text=t.Title;Info(summary.Text+"   •   "+t.Title);
                progress.Value=100.0*i/queue.Count;
                var observer=new Progress<double>(value=>{if(busy&&!token.IsCancellationRequested&&i==idx && !Double.IsNaN(value))progress.Value=Math.Max(progress.Value,Math.Min(100,(100.0*idx+value)/queue.Count));});
                var result=new Result{Title=t.Title,When=DateTime.Now.ToString("MMM d, yyyy   h:mm tt")};
                try{
                    result.Path=await Task.Run(()=>Encoder.Export(t,lib.Output,lib.Bitrate,lib.Naming,token,observer));
                    result.Message=lib.Bitrate+" kbps";result.Ok=true;t.Selected=false;passed++;
                }catch(Exception e){
                    if(token.IsCancellationRequested||e is OperationCanceledException){cancelled=true;break;}
                    result.Message=Encoder.Reason(e);failed++;
                }
                lib.History.Insert(0,result);if(lib.History.Count>150)lib.History.RemoveAt(150);
                if(page==2)RenderHistory();
                Save();
            }
        }finally{
            busy=false;stop.Dispose();stop=null;add.IsEnabled=folder.IsEnabled=true;
            RenderTracks();
            string message=(cancelled?"Cancelled.   ":"")+passed+(passed==1?" MP3 saved":" MP3s saved")+(failed>0?"   •   "+failed+" failed. See History for details.":"   •   "+lib.Output);
            Info(message,failed>0);if(failed>0&&!closing)ShowPage(2);if(closing)Close();
        }
    }
    UIElement MakeHistory(){
        var p=Col(50,-1);
        var head=Put(p,Row(-1,0));
        Put(head,Txt("Export history",27,Ink,true));Put(head,Btn("Clear history",()=>{
            if(!busy && lib.History.Any()&&MessageBox.Show(this,"Clear the list? Exported files stay on disk.","Clear history",MessageBoxButton.OKCancel)==MessageBoxResult.OK){lib.History.Clear();Save();RenderHistory();}
        },"\uE74D","border"),1);
        Put(p,new ScrollViewer{Content=history,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=M(0,12)},0,1);
        return p;
    }
    void RenderHistory(){
        history.Children.Clear();historyIndicators.Clear();
        if(lib.History.Count==0){
            var p=Stack();p.HorizontalAlignment=HorizontalAlignment.Center;p.Margin=M(0,50,0,50);
            Put(p,Txt("Your exports will appear here",18,Ink,true));
            var h=Put(p,Btn("Go to library",()=>ShowPage(0),"\uE8F1","border"));h.Margin=M(0,18);h.HorizontalAlignment=HorizontalAlignment.Center;
            Put(history,Box(p));return;
        }
        foreach(var h in lib.History){
            var row=Row(37,-1,172,0,0);row.Margin=M(17,13,16,13);
            var ic=Put(row,Glyph(h.Ok?"\uE73E":"\uE7BA",17));ic.HorizontalAlignment=HorizontalAlignment.Left;ic.Foreground=B(h.Ok?Green:Rust);
            var t=Put(row,Stack(),1);t.VerticalAlignment=VerticalAlignment.Center;t.Margin=M(0,0,10);
            var name=Put(t,Txt(h.Ok?Path.GetFileName(h.Path):h.Title,14,Ink,true));
            var sub=Put(t,Txt(h.Ok?h.Message+"   •   "+h.Path:h.Message,12,h.Ok?Muted:Rust));sub.Margin=M(0,4);sub.ToolTip=sub.Text;
            if(!h.Ok){sub.TextWrapping=TextWrapping.Wrap;sub.TextTrimming=TextTrimming.None;}
            Put(row,Txt(h.When,12,Muted),2);
            var surface=Box(row);
            if(h.Ok){
                var play=Put(row,Btn("",()=>Play(h.Path),"\uE768","bare","Preview output"),3);
                BindPlaybackRow(historyIndicators,h.Path,play,surface,name,"Preview output");
                Put(row,Btn("Folder",()=>OpenDirectory(Path.GetDirectoryName(h.Path)),"\uE838","border"),4).Margin=M(9);
            }
            Put(history,surface).Margin=M(0,0,5,8);
        }
    }
}
}
