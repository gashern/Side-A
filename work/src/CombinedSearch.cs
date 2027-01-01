using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SideA {
partial class MainView {
    readonly List<Recording> comboList=new List<Recording>();
    readonly Dictionary<string,Track> combinedEdits=new Dictionary<string,Track>();
    Recording comboPick;
    string comboQuery="",combinedProblem="";
    bool settingQuery;
    CancellationTokenSource comboJob;
    void EnterCombined(){
        UpdateCombinedFilters();ShowCombinedRows(false);
        if(!busy)Info("Search or paste a link. Preview and download only videos you’re authorized to save.");
        combinedText.Focus();
    }
    void LeaveCombined(){
        CancelCombined();CloseCombinedPlayer();StopPosters();
    }
    void CancelCombined(){
        var old=comboJob;comboJob=null;if(old!=null)old.Cancel();
        if(combinedSearch!=null)combinedSearch.Content="Search";
    }
    void CancelCombinedSearch(){
        CancelCombined();ShowCombinedRows(false);Info("Search stopped.");
    }
    void ResetCombined(){
        LeaveCombined();comboQuery="";comboList.Clear();comboPick=null;combinedProblem="";
        if(page==4)ShowCombinedRows(true);
    }
    void PasteCombined(){
        if(combinedTransfer)return;
        try{
            var pasted=Clipboard.GetText();
            if(AutoLines(pasted).Length>1){OpenAutoList(pasted);return;}
            var url=Browse.Video(pasted);
            if(url==null){Info("Copy a single YouTube video link first.",true);return;}
            settingQuery=true;combinedText.Text=url;settingQuery=false;SearchCombined();
        }catch(Exception e){Info("Paste into the search field instead. "+e.Message,true);}
        finally{settingQuery=false;}
    }
    Track CombinedTags(Recording r){
        Track t;
        if(combinedEdits.TryGetValue(r.Video,out t))return t;
        var saved=lib.Items.FirstOrDefault(x=>x.VideoUrl==r.Video);
        if(saved!=null)return saved;
        t=r.Metadata();t.VideoUrl=r.Video;
        if(r.Source=="YouTube"){
            t.Title=Regex.Replace(t.Title,@"(?i)\s*[\[(](?:official\s+)?(?:music\s+)?(?:video|audio|lyrics?|lyric video|HD|4K|visualizer)[\])]","").Trim();
            if(t.Title=="")t.Title=r.Title;
        }
        return t;
    }
    void StartCombined(){
        if(busy||importing)return;
        if(comboPick==null||combinedText.Text.Trim()!=comboQuery){
            Info("Search for a video and select a result before downloading.");return;
        }
        string url=Browse.Video(comboPick.Video);
        if(url==null)return;
        var data=CombinedTags(comboPick);
        // If only the link is known, retain the actual title supplied by the downloader.
        if(comboPick.Id.StartsWith("direct-")&&!combinedEdits.ContainsKey(url))data=null;
        CancelCombined();RunTransfer(url,data,true);
    }
    async Task<Recording> ResolveVideo(string url,bool offline,CancellationToken ct){
        var known=catalog.KnownTitle(url);
        if(known!=null||offline)return known;
        using(var reply=await Titles.GetAsync("https://www.youtube.com/oembed?format=json&url="+Uri.EscapeDataString(url),ct)){
            reply.EnsureSuccessStatusCode();
            string json=await reply.Content.ReadAsStringAsync();
            var data=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=10}.Deserialize<Dictionary<string,object>>(json);
            string name=MusicBrainz.Text(data,"title"),channel=MusicBrainz.Text(data,"author_name");
            ct.ThrowIfCancellationRequested();
            if(name=="")return null;
            catalog.RememberTitle(url,name,channel);
            return MusicBrainz.VideoRow(url.Substring(url.Length-11),name,channel,0,"","");
        }
    }
    sealed class VideoMatches {
        public readonly List<Recording> Rows=new List<Recording>();
        public bool Cached;
        public string Message="";
    }
    async Task<VideoMatches> FindCombinedRows(string term,bool offline,CancellationToken ct){
        var results=new VideoMatches();
        string terms=Regex.Replace(term,@"\s+[-–—]\s+"," ");
        var hits=new List<Recording>();
        if(!offline){
            try{
                var pageData=await Task.Run(()=>catalog.Other(SearchMode.Videos,terms,"",ct),ct);
                hits=pageData.Rows;results.Cached=pageData.Cached;
            }catch(InvalidDataException ex){results.Message=ex.Message;}
        }
        ct.ThrowIfCancellationRequested();
        if(offline||hits.Count==0){
            var snapshot=lib.Items.ToList();
            hits=await Task.Run(()=>catalog.Local(terms,"",snapshot,ct),ct);
            results.Cached=true;
        }
        ct.ThrowIfCancellationRequested();
        var seen=new HashSet<string>();
        foreach(var row in hits){
            var clean=Browse.Video(row.Video);
            if(clean==null||!seen.Add(clean))continue;
            row.Video=clean;results.Rows.Add(row);
        }
        return results;
    }
    void DownloadFirst(){
        if(busy||importing||page!=4)return;
        string term=combinedText.Text.Trim();
        if(term==""){Info("Enter a search or a single YouTube link first.",true);combinedText.Focus();return;}
        if(comboJob!=null||term!=comboQuery||comboList.Count==0){SearchCombined(true);return;}
        UseFirstVisible();
    }
    void UseFirstVisible(){
        if(page!=4||busy||importing||closing)return;
        var first=CombinedOrder().FirstOrDefault();
        if(first==null){Info("No visible matches. No download was started.",true);return;}
        CloseCombinedPlayer();comboPick=first;ShowCombinedRows(true);
        StartCombined();
    }
    async void SearchCombined(bool grabFirst=false){
        if(combinedTransfer||page!=4)return;
        string term=combinedText.Text.Trim(),url=Browse.Video(term);
        bool offline=lib.CombinedSource==4;
        if(url==null&&(term==""&&!offline||term!=""&&Browse.Target(term,"")==null)){
            Info("Enter a short search or a single YouTube video link. Playlists aren’t supported.",true);return;
        }
        ResetCombined();comboQuery=term;
        var job=comboJob=new CancellationTokenSource();var ct=job.Token;
        combinedSearch.Content="Cancel";
        bool cached=false,completed=false;
        try{
            if(url!=null){
                string id=url.Substring(url.Length-11);
                var direct=new Recording{Id="direct-"+id,Source="YouTube",Title="Video "+id,Video=url};
                comboList.Add(direct);ShowCombinedRows(true);
                Info(offline?"Looking for saved title…":"Reading video title…");
                Recording actual=null;
                try{actual=await ResolveVideo(url,offline,ct);}catch(Exception){ct.ThrowIfCancellationRequested();}
                if(job!=comboJob||closing)return;
                if(actual!=null){
                    direct.Title=actual.Title;direct.Artist=actual.Artist;direct.Tags=actual.Tags;direct.Channel=actual.Channel;direct.Id=actual.Id;
                }
                Info("Single link ready. Check the preview and tags before downloading.");
            }else{
                ShowCombinedRows(true);
                Info(offline?"Checking previously saved videos…":"Searching public YouTube titles…");
                var results=await FindCombinedRows(term,offline,ct);
                if(job!=comboJob||closing)return;
                combinedProblem=results.Message;cached=results.Cached;
                comboList.AddRange(results.Rows);
                if(comboList.Count!=0)Info((cached?"Saved results":"YouTube")+"   •   "+providerTips[lib.CombinedSource]);
                else Info(combinedProblem!=""?combinedProblem+" No saved matches.":"No matching videos. Try a shorter title.",true);
            }
            completed=true;
        }catch(OperationCanceledException){}
        catch(Exception e){if(job==comboJob){combinedProblem=e is InvalidDataException?e.Message:"Could not load these results.";Info(combinedProblem,true);}}
        finally{
            if(job==comboJob){
                comboJob=null;combinedSearch.Content="Search";
                if(page==4&&!closing){ShowCombinedRows(true);if(completed&&grabFirst&&comboList.Count!=0)UseFirstVisible();}
            }
            job.Dispose();
        }
    }
    List<Recording> CombinedOrder(){
        return RankVideos(comboList,Browse.Video(comboQuery)!=null?Kind.Other:lib.Hidden,lib.StudioFirst,lib.CombinedOrder);
    }
    static List<Recording> RankVideos(IEnumerable<Recording> matches,Kind hidden,bool studioFirst,int sort){
        var rows=matches.Where(r=>(r.Tags&hidden)==0)
            .OrderBy(r=>studioFirst&&r.Group==Kind.Studio?0:1);
        switch(sort){
            case 1:return rows.ThenBy(r=>r.First==""?"9999":r.First).ToList();
            case 2:return rows.ThenByDescending(r=>r.First).ToList();
            case 3:return rows.ThenBy(r=>r.Seconds<=0?Int64.MaxValue:r.Seconds).ToList();
            case 4:return rows.ThenByDescending(r=>r.Seconds).ToList();
            case 5:return rows.ThenBy(r=>r.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
            case 6:return rows.ThenBy(r=>r.Artist!=""?r.Artist:r.Channel,StringComparer.CurrentCultureIgnoreCase).ToList();
            default:return rows.ThenByDescending(r=>r.Score).ToList();
        }
    }
    int comboLimit=80;
    void ShowCombinedRows(bool top){
        if(page!=4)return;
        double offset=top?0:combinedScroll.VerticalOffset;if(top)comboLimit=80;
        var rows=CombinedOrder();
        int missing=comboList.Count-rows.Count;
        combinedCount.Text=rows.Count.ToString();combinedHidden.Text=missing==0?"":missing+" hidden";
        if(!rows.Contains(comboPick)){CloseCombinedPlayer();comboPick=rows.FirstOrDefault();}
        combinedRows.Children.Clear();
        if(rows.Count==0){
            var empty=Put(combinedRows,Stack());empty.Margin=M(18,25,18,10);
            Put(empty,new Artwork(-1,133){HorizontalAlignment=HorizontalAlignment.Center});
            string heading=comboJob!=null?"Searching…":missing>0?"All versions hidden":comboQuery==""?"Find a recording":"No matching videos";
            var h=Put(empty,Txt(heading,18,Ink,true));h.HorizontalAlignment=HorizontalAlignment.Center;h.Margin=M(0,12);
            var text=Put(empty,Hint(missing>0?"Use Show all or enable another version.":comboJob!=null?"You can change your search while results load.":combinedProblem!=""?combinedProblem:lib.CombinedSource==4?"Search saved titles or leave the field blank to see all saved links.":"Search by artist or title, or paste one YouTube link.\nSelect a result to preview it here."));
            text.Margin=M(0,8);text.TextAlignment=TextAlignment.Center;
        }else{
            foreach(var row in rows.Take(comboLimit))AddCombinedRow(row);
            if(rows.Count>comboLimit)Put(combinedRows,Btn("Show more saved videos",()=>{comboLimit+=80;ShowCombinedRows(false); },"\uE70D","border"));
        }
        combinedScroll.ScrollToVerticalOffset(offset);
        if(combinedPlayer==null)CombinedPoster();
        SyncCombined();
    }
    void AddCombinedRow(Recording r){
        bool selected=r==comboPick;
        var button=Put(combinedRows,Btn("",()=>{
            if(combinedTransfer||comboPick==r)return;
            CloseCombinedPlayer();comboPick=r;ShowCombinedRows(false);
        },null,"bare",r.Title+"\n"+r.Channel+"   ·   "+r.Label));
        button.Padding=new Thickness(0);button.Background=B(selected?"#FFF1E9":White);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var row=Row(4,12,88,12,-1,0,32);row.Height=73;
        Put(row,new Border{Background=B(selected?Hot:White)});
        var art=Put(row,new Grid{Height=50,ClipToBounds=true,Background=B("#293638")},2);
        art.Clip=new RectangleGeometry(new Rect(0,0,88,50),6,6);
        Put(art,new Artwork(Array.IndexOf(Track.Groups,r.Group),49){HorizontalAlignment=HorizontalAlignment.Center});
        var picture=Put(art,new Image{Stretch=Stretch.UniformToFill,IsHitTestVisible=false});
        GetPoster(r.Video,picture);
        if(r.Seconds>0){
            var stamp=Box(Txt(Track.Duration(r.Seconds),11,White,true),"#D8111413","Transparent",4);
            stamp.Padding=M(4,1,4,2);stamp.VerticalAlignment=VerticalAlignment.Bottom;stamp.HorizontalAlignment=HorizontalAlignment.Right;stamp.Margin=M(0,0,3,3);Put(art,stamp);
        }
        var lines=Put(row,Stack(),4);lines.Margin=M(0,0,8);lines.VerticalAlignment=VerticalAlignment.Center;
        Put(lines,Txt(r.Title,14,Ink,true));
        string by=r.Channel!=""?r.Channel:r.Artist!=""?r.Artist:"YouTube";
        Put(lines,Txt(by+(r.First!=""?"   ·   "+MusicBrainz.Year(r.First):""),12,Muted)).Margin=M(0,4);
        int n=Array.IndexOf(Track.Groups,r.Group);if(n<0)n=6;
        string[] bg={"#EAF2E8","#FFF0D4","#FFE8DD","#E6F0FC","#F2EAFA","#E0F4F1","#F0F0EC"};
        string[] fg={"#456044","#80511B","#A0422A","#345E91","#704499","#256D6A",Muted};
        string label=r.Group==Kind.Other?"Unknown":r.Group==Kind.Studio&&r.Inferred?"Likely studio":r.Group.ToString();
        if((r.Tags&(Kind.Live|Kind.Cover))==(Kind.Live|Kind.Cover))label="Live cover";
        var pill=Put(row,Box(Txt(label,11,fg[n],true),bg[n],"Transparent",6),5);
        pill.VerticalAlignment=VerticalAlignment.Center;pill.Padding=M(7,3,7,4);pill.ToolTip=r.Label;
        var glyph=Put(row,Glyph(selected?"\uE9D9":"\uE76C",selected?15:12),6);glyph.Foreground=B(selected?Rust:Faint);
        var border=Box(row,"Transparent","#ECEDE8",0);border.BorderThickness=M(0,0,0,1);button.Content=border;
    }
}
}
