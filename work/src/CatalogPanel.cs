using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SideA {
partial class MainView {
    MusicBrainz catalog;
    readonly List<Recording> found=new List<Recording>();
    readonly HashSet<Kind> folded=new HashSet<Kind>();
    readonly StackPanel matches=Stack(),typesBar=Stack(true),inspector=Stack();
    readonly ScrollViewer resultsScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    TextBox song,performer;
    Button lookup,order,resetTarget;
    TextBlock queryState,targetName;
    Recording picked;
    Track matching;
    string tagVideo="",lastSong="",lastArtist="";
    bool queried;
    int nextOffset,total;
    CancellationTokenSource lookupToken;
    readonly string[] sorts={"Best match","Oldest first","Newest first","Shortest first","Longest first","Title A–Z","Artist A–Z"};
    UIElement MakeCatalog(){
        catalog=new MusicBrainz(root);
        if(lib.CatalogOrder<0||lib.CatalogOrder>=sorts.Length)lib.CatalogOrder=0;
        var layout=Col(41,58,43,-1);
        var heading=Put(layout,Row(0,0,-1,0));
        var title=Put(heading,Txt("Song search",24,Ink,true));title.FontWeight=FontWeights.Bold;
        Put(heading,sourceBar,1);sourceBar.Margin=M(15);sourceBar.VerticalAlignment=VerticalAlignment.Center;
        if(lib.CatalogSource<0||lib.CatalogSource>3)lib.CatalogSource=0;
        targetName=Put(heading,Txt("",13,Muted),2);targetName.Margin=M(14,6,5);
        resetTarget=Put(heading,Btn("Clear match",()=>OpenCatalog(null,null),"\uE711","border","Return to independent catalog search"),3);
        var search=Put(layout,Row(-3,-2,0),0,1);
        var t=Put(search,SearchBox(out song,"Song title or Artist – Title"));t.Margin=M(0,0,10);
        var a=Put(search,SearchBox(out performer,"Artist (optional)"),1);a.Margin=M(0,0,10);
        song.MaxLength=performer.MaxLength=225;
        foreach(var field in new[]{song,performer}){
            field.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;SearchCatalog(false);}};
            field.TextChanged+=delegate{compareTags=null;if(lookupToken!=null)StopLookup();if(titleRequest!=null){CancelTitle();CatalogStatus("Search by title, artist or both.");}if(page==3&&queryState!=null&&queried&&(song.Text.Trim()!=lastSong||performer.Text.Trim()!=lastArtist))CatalogStatus("Press Enter to refresh the results.");};
        }
        lookup=Put(search,Btn("Find recordings",()=>{if(lookupToken!=null)StopLookup();else SearchCatalog(false);},null,"hot"),2);
        lookup.Width=148;lookup.Height=42;
        var tools=Put(layout,Row(0,-1,0),0,2);
        Put(tools,typesBar);typesBar.VerticalAlignment=VerticalAlignment.Center;
        order=Put(tools,Btn("",CycleOrder,null,"border","Change sort order within each category"),2);
        order.Width=151;order.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var area=Put(layout,Row(-1,21,318),0,3);area.Margin=M(0,8);
        var left=Put(area,Col(29,-1));
        queryState=Put(left,Txt("",12,Muted));queryState.Margin=M(0,0,0,5);
        resultsScroll.Content=matches;Put(left,resultsScroll,0,1);
        inspector.Margin=new Thickness(18);
        var right=Box(inspector);right.VerticalAlignment=VerticalAlignment.Top;
        Put(area,new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},2);
        return layout;
    }
    void UpdateCatalogHead(){
        DrawSources();
        string label=matching!=null?"Matching  ·  "+matching.Title:tagVideo!=""?"Matching video  ·  "+tagVideo.Substring(tagVideo.Length-11):"";
        targetName.Text=label;targetName.ToolTip=label;
        resetTarget.Visibility=matching==null&&tagVideo==""?Visibility.Collapsed:Visibility.Visible;
        var r=Row(-1,0);Put(r,Txt(sorts[lib.CatalogOrder],12,Ink,true));Put(r,Glyph("\uE8CB",14),1);order.Content=r;
        typesBar.Children.Clear();
        var ic=Put(typesBar,Glyph("\uE71C",15));ic.Foreground=B(Muted);ic.Margin=M(0,0,10);
        foreach(Kind k in Track.Filters){
            bool enabled=(lib.Hidden&k)==0;
            var btn=Put(typesBar,Btn(Track.Label(k),()=>{
                lib.Hidden^=k;
                foreach(var item in lib.Items)if(!item.Visible(lib.Hidden,""))item.Selected=false;
                Save();UpdateCatalogHead();RenderCatalog();
            },enabled?"\uE73E":"\uE710",enabled?"light":"border",(enabled?"Hide ":"Show ")+Track.Label(k)));
            btn.Margin=M(0,0,6);btn.Padding=M(8,5,9,5);btn.FontSize=12;btn.MinHeight=30;
            if(!enabled)btn.Foreground=B(Muted);
        }
    }
    void CycleOrder(){
        lib.CatalogOrder=(lib.CatalogOrder+1)%sorts.Length;
        if(Mode==SearchMode.Videos&&(lib.CatalogOrder==1||lib.CatalogOrder==2)&&!found.Any(r=>r.First!=""))lib.CatalogOrder=3;
        Save();UpdateCatalogHead();RenderCatalog();
    }
    void CatalogStatus(string text,bool error=false){
        queryState.Text=text;queryState.ToolTip=text;queryState.Foreground=B(error?Rust:Muted);
    }
    void StopLookup(){
        CancelTitle();
        if(lookupToken!=null){
            var old=lookupToken;lookupToken=null;old.Cancel();
            lookup.Content="Find recordings";song.IsEnabled=performer.IsEnabled=true;
            if(page==3){RenderCatalog();ShowSourceHelp();}
            else if(!closing)Info("Search stopped.");
        }
    }
    void OpenCatalog(Track track,string link){
        if(busy||importing){Info("Finish the current operation first.");return;}
        StopLookup();
        string q=track!=null?track.Title:link!=null&&Browse.Video(webText.Text)==null?webText.Text.Trim():"";
        string artist=track!=null?track.Artist:"";
        if(!String.IsNullOrEmpty(link)){
            var bookmarkItem=lib.Items.FirstOrDefault(x=>x.VideoUrl==link);
            if(bookmarkItem!=null){q=bookmarkItem.Title;artist=bookmarkItem.Artist;}
        }
        compareTags=null;videoComparison=false;
        matching=track;tagVideo=Browse.Video(link)??"";
        SetSearchFields(q,artist);
        ResetResults();
        ShowPage(3);song.Focus();song.SelectAll();
        if(tagVideo!=""&&song.Text==""){
            var cached=catalog.KnownTitle(tagVideo);
            if(cached!=null){SetSearchFields(cached.Title,cached.Artist);CatalogStatus("Saved video title. Check it before searching.");}
            else if(Mode!=SearchMode.Offline)ReadVideoTitle(tagVideo);
        }
    }
    void EnterCatalog(){
        if(matching!=null&&!lib.Items.Contains(matching))matching=null;
        UpdateCatalogHead();RenderCatalog();
        ShowSourceHelp();
    }
    CancellationTokenSource BeginLookup(){
        StopLookup();
        lookupToken=new CancellationTokenSource();
        lookup.Content="Stop search";return lookupToken;
    }
    void EndLookup(CancellationTokenSource op){
        if(op==lookupToken){
            lookupToken=null;lookup.Content="Find recordings";song.IsEnabled=performer.IsEnabled=true;
        }
        op.Dispose();
    }
    Action<string> ProgressFor(CancellationTokenSource job){
        return s=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>{if(lookupToken==job&&page==3){lookup.Content="Stop retries";Info(s+"  Results remain usable.");}}));};
    }
    string Problem(Exception e){return e is InvalidDataException?e.Message:"MusicBrainz could not complete that lookup. Try again in a moment.";}
    async void CheckVersions(Recording row){
        if(row==null||!row.IsBrainz||Mode==SearchMode.Offline)return;
        var job=BeginLookup();var ct=job.Token;
        Info("Looking up MusicBrainz performance credits…");
        try{
            CatalogStatus("Checking the recording and its performance credits…");
            var detail=await Task.Run(()=>catalog.Detail(row,ct,ProgressFor(job)),ct);
            if(job!=lookupToken||closing)return;
            row.AddTypes(detail.Tags);row.Work=detail.Work;row.Checked=true;
            int n=1;
            if(row.Work!=""&&found.Count>1){
                CatalogStatus("Checking other performances of the same work…");
                var attrs=await Task.Run(()=>catalog.Versions(row.Work,ct,ProgressFor(job)),ct);
                if(job!=lookupToken||closing)return;
                foreach(var hit in found){
                    Kind kind;
                    if(hit!=row&&attrs.TryGetValue(hit.Id,out kind)){hit.AddTypes(kind);hit.Work=row.Work;n++;}
                }
            }
            RenderCatalog();ShowSourceHelp();
            CatalogStatus("Checked "+n+" recording"+(n==1?"":"s")+"   ·   "+queryState.Text);
        }catch(OperationCanceledException){}
        catch(Exception){if(job==lookupToken){RenderCatalog();Info("Additional credits unavailable. Your search results and filters are still usable.");}}
        finally{EndLookup(job);}
    }
    IEnumerable<Recording> Ordered(){
        var filtered=found.Where(x=>(lib.Hidden&x.Tags)==0);
        var grouped=filtered.OrderBy(x=>Mode==SearchMode.Videos&&x.Group==Kind.Other?1:Array.IndexOf(Track.Groups,x.Group)*2);
        if(lib.CatalogOrder==1)return grouped.ThenBy(x=>x.First==""?"9999":x.First).ThenByDescending(x=>x.Score);
        if(lib.CatalogOrder==2)return grouped.ThenByDescending(x=>x.First).ThenByDescending(x=>x.Score);
        if(lib.CatalogOrder==3)return grouped.ThenBy(x=>x.Seconds==0?Int64.MaxValue:x.Seconds).ThenByDescending(x=>x.Score);
        if(lib.CatalogOrder==4)return grouped.ThenByDescending(x=>x.Seconds).ThenByDescending(x=>x.Score);
        if(lib.CatalogOrder==5)return grouped.ThenBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Artist);
        if(lib.CatalogOrder==6)return grouped.ThenBy(x=>x.Artist!=""?x.Artist:x.Channel,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Title);
        long duration=matching!=null?matching.Seconds:0;
        string target=lastArtist.Trim();
        return grouped.ThenByDescending(x=>x.Score+(target!=""&&String.Equals(x.Artist,target,StringComparison.OrdinalIgnoreCase)?30:0)-(duration>0&&x.Seconds>0?Math.Min(24,Math.Abs(x.Seconds-duration)):0))
            .ThenByDescending(x=>x.Choice!=null&&x.Choice.Official&&!x.Choice.Secondary).ThenBy(x=>x.First==""?"9999":x.First);
    }
    void RenderCatalog(){
        matches.Children.Clear();
        var rows=Ordered().ToList();
        if(!rows.Contains(picked))picked=rows.FirstOrDefault();
        CatalogStatus(!queried?(Mode==SearchMode.Offline?"Enter a search or leave blank to browse saved results.":"Search by title, artist or both."):
            rows.Count+" shown   ·   "+(found.Count-rows.Count)+" hidden"+(total>nextOffset?"   ·   "+total.ToString("N0")+" on MusicBrainz":"")+(sources==""?"":"   ·   "+sources));
        if(!rows.Any()){
            var card=Stack();card.Margin=M(18,27,18,27);card.HorizontalAlignment=HorizontalAlignment.Center;
            Put(card,new Artwork(-1,160){HorizontalAlignment=HorizontalAlignment.Center});
            var title=Put(card,Txt(!queried?(Mode==SearchMode.Offline?"Browse saved results":Mode==SearchMode.Videos?"Compare video titles":"Find the right version"):found.Count>0?"All matches are hidden":"No matching recordings",19,Ink,true));
            title.HorizontalAlignment=HorizontalAlignment.Center;title.Margin=M(0,13,0,6);
            var note=Put(card,Hint(!queried?(Mode==SearchMode.Offline?"Search saved titles or leave both fields blank.\nThis search stays on your computer.":Mode==SearchMode.Videos?"Search for a song to sort public video results.\nYou can hide live versions, covers and remixes.":"Compare recordings and choose an album.\nStudio versions appear first."):found.Count>0?"Turn on more categories to see these results.":"Try fewer words or leave the artist blank."));
            note.TextAlignment=TextAlignment.Center;
            Put(matches,Box(card)).Margin=M(0,0,3,6);
        }
        foreach(var section in rows.Take(visibleCount).GroupBy(x=>x.Group)){
            Kind key=section.Key;
            bool shut=folded.Contains(key);
            var head=Put(matches,Btn((key==Kind.Studio?"Studio":Track.Label(key))+"   "+section.Count(),()=>{
                if(!folded.Add(key))folded.Remove(key);RenderCatalog();
            },shut?"\uE76C":"\uE70D","bare"));
            head.HorizontalAlignment=HorizontalAlignment.Left;head.Padding=M(2,3,6,3);head.FontSize=14;head.MinHeight=26;head.Margin=M(0,0,0,5);
            if(shut)continue;
            var list=Stack();
            foreach(var hit in section){
                if(list.Children.Count>0)Put(list,new Border{Height=1,Background=B(Line),Margin=M(14,0,14)});
                var btn=Put(list,Btn("",()=>{picked=hit;userPicked=true;RenderCatalog();},null,"bare",hit.Artist+" — "+hit.Title+"\n"+(hit.Choice==null?hit.Comment:hit.Choice.Display)));
                btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;btn.Padding=M(12,9,10,9);btn.Background=B(hit==picked?"#FFF1E9":White);
                var row=Row(48,-1,60,30);
                Put(row,new Artwork(Array.IndexOf(Track.Groups,key),37){VerticalAlignment=VerticalAlignment.Center});
                var lines=Put(row,Stack(),1);lines.VerticalAlignment=VerticalAlignment.Center;
                Put(lines,Txt(hit.Title+(hit.Comment==""?"":"  ·  "+hit.Comment),14,Ink,true));
                Put(lines,Txt(String.Join("   ·   ",new[]{hit.Source,hit.Artist!=""?hit.Artist:hit.Channel,hit.Choice==null?"":hit.Choice.Album,MusicBrainz.Year(hit.First)}.Where(x=>x!="")),12,Muted)).Margin=M(0,3);
                Put(row,Txt(Track.Duration(hit.Seconds),12,Muted),2).HorizontalAlignment=HorizontalAlignment.Center;
                var arrow=Put(row,Glyph(hit==picked?"\uE73E":"\uE76C",14),3);arrow.Foreground=B(hit==picked?Rust:Muted);
                btn.Content=row;
            }
            Put(matches,Box(list)).Margin=M(0,0,4,12);
        }
        if(rows.Count>visibleCount)Put(matches,Btn("Show more saved results",()=>{visibleCount+=120;RenderCatalog();},"\uE70D","border")).Margin=M(0,0,4,5);
        else if(queried&&nextOffset<total)Put(matches,Btn("Load more recordings",()=>SearchCatalog(true),"\uE70D","border")).Margin=M(0,0,4,5);
        Details();
    }
}
}
