using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SideA {
partial class MainView {
    readonly StackPanel sourceBar=Stack(true);
    Track compareTags;
    bool videoComparison;
    string sources="";
    bool userPicked;
    int visibleCount=120;
    SearchMode Mode {get{return videoComparison?SearchMode.Videos:(SearchMode)lib.CatalogSource;}}
    static readonly string[] labels={"Auto","iTunes","YouTube titles","Offline"};
    static readonly string[] tips={
        "Search MusicBrainz. Use iTunes and saved results if the search is slow or unavailable.",
        "Search Apple's US song catalog for titles, artists, albums, years and durations.",
        "Get public YouTube titles and durations. Sorting and version filters run on this computer.",
        "Search your library and previously saved results without contacting a service."
    };
    void ShowSourceHelp(){Info(tips[(int)Mode]);}
    void DrawSources(){
        sourceBar.Children.Clear();
        for(int i=0;i<labels.Length;i++){
            var mode=(SearchMode)i;
            var b=Put(sourceBar,Btn(labels[i],()=>SelectSource(mode),null,mode==Mode?"dark":"border",tips[i]));
            b.Padding=M(10,5,10,5);b.Margin=M(0,0,5);b.MinHeight=30;b.FontSize=12;
        }
    }
    void ResetResults(){
        found.Clear();folded.Clear();picked=null;queried=false;nextOffset=total=0;
        userPicked=false;visibleCount=120;sources="";resultsScroll.ScrollToTop();
    }
    void SelectSource(SearchMode mode){
        if(mode==Mode)return;
        bool repeat=queried&&song.Text.Trim()==lastSong&&performer.Text.Trim()==lastArtist&&(lastSong!=""||lastArtist!="");
        compareTags=null;videoComparison=false;StopLookup();lib.CatalogSource=(int)mode;Save();ResetResults();EnterCatalog();
        if(repeat)SearchCatalog(false);
    }
    void SortedTitles(){
        if(busy||importing)return;
        string q=webText.Text.Trim();
        if(Browse.Video(q)!=null){Info("Enter a title or artist to compare videos.");webText.Focus();webText.SelectAll();return;}
        var tags=PreparedTags(ActiveVideo());
        OpenCatalog(null,"");videoComparison=true;EnterCatalog();
        compareTags=tags;
        if(q!="")SearchCatalog(false);
    }
    void CompareVideos(){
        if(picked==null||busy||importing)return;
        var data=picked.Metadata();
        OpenCatalog(null,null);videoComparison=true;EnterCatalog();
        song.Text=data.Title;performer.Text=data.Artist;
        compareTags=data;
        SearchCatalog(false);
    }
    void ChooseVideo(Recording rec){
        string link=Browse.Video(rec.Video);
        if(busy||importing||link==null)return;
        if(rec.Source=="YouTube"){
            string name=(rec.Artist==""?"":rec.Artist+" - ")+rec.Title;
            catalog.RememberTitle(link,name,rec.Channel);
        }
        var tags=compareTags;
        LoadVideo(link);
        if(tags!=null)Stage(tags,link);
        else Info("Video selected   •   "+rec.Title);
    }
    void MergeRows(IEnumerable<Recording> rows,string label,bool prefer){
        bool added=false;
        var seen=new HashSet<string>(found.Select(x=>x.Id));
        foreach(var row in rows){
            if(!seen.Add(row.Id))continue;
            found.Add(row);added=true;
        }
        if(added){
            if(!userPicked&&prefer)picked=null;
            if(!String.IsNullOrEmpty(label)&&!sources.Split('+').Any(x=>x.Trim()==label))
                sources+=(sources==""?"":" + ")+label;
        }
        RenderCatalog();
    }
    async Task LocalMatches(CancellationTokenSource job,string title,string artist){
        var ct=job.Token;
        var library=lib.Items.ToList();
        var rows=await Task.Run(()=>catalog.Local(title,artist,library,ct),ct);
        if(job!=lookupToken||closing)return;
        MergeRows(rows,"Saved",false);
    }
    async Task OtherMatches(CancellationTokenSource job,SearchMode mode,string title,string artist){
        var ct=job.Token;
        var result=await Task.Run(()=>catalog.Other(mode,title,artist,ct),ct);
        if(job!=lookupToken||closing)return;
        MergeRows(result.Rows,labels[(int)mode]+(result.Cached?" (saved)":""),true);
    }
    async Task Backup(CancellationTokenSource job,string title,string artist){
        // Complete each source independently. A slow network should never hide saved results.
        var ct=job.Token;
        var local=LocalMatches(job,title,artist);
        bool failed=false;
        try{
            await OtherMatches(job,SearchMode.Store,title,artist);
        }catch(OperationCanceledException){throw;}
        catch(Exception){failed=true;}
        finally{Observe(local);}
        await local;
        ct.ThrowIfCancellationRequested();
        if(job!=lookupToken||closing)return;
        Info(failed?"iTunes unavailable. Showing saved matches while MusicBrainz retries.":
            "Backup results ready. MusicBrainz is still searching in the background.");
    }
    async void SearchCatalog(bool more){
        string title=more?lastSong:song.Text.Trim(),by=more?lastArtist:performer.Text.Trim();
        SearchMode mode=Mode;
        if(title==""&&by==""&&mode!=SearchMode.Offline){CatalogStatus("Enter a title, an artist or both.",true);song.Focus();return;}
        if(more){song.Text=title;performer.Text=by;}
        var job=BeginLookup();var ct=job.Token;
        Recording first=null;
        try{
            if(!more){ResetResults();RenderCatalog();}
            if(title!=""||by!="")MusicBrainz.QueryPath(title,by,0);
            queried=true;lastSong=title;lastArtist=by;
            ShowSourceHelp();
            if(mode==SearchMode.Offline){
                CatalogStatus("Searching saved results and your library…");
                await LocalMatches(job,title,by);return;
            }
            if(mode!=SearchMode.Auto){
                CatalogStatus(mode==SearchMode.Store?"Searching iTunes…":"Finding YouTube titles…");
                string failure=null;
                try{await OtherMatches(job,mode,title,by);}
                catch(InvalidDataException err){failure=err.Message;}
                if(failure!=null){
                    ct.ThrowIfCancellationRequested();
                    await LocalMatches(job,title,by);
                    if(job==lookupToken)Info(failure+" Showing saved matches.");
                }
                return;
            }
            CatalogStatus(more?"Looking for more recordings…":"Searching MusicBrainz…");
            int off=more?nextOffset:0;
            var busySignal=new TaskCompletionSource<bool>();
            var progress=ProgressFor(job);
            var primary=Task.Run(()=>catalog.Search(title,by,off,ct,msg=>{busySignal.TrySetResult(true);progress(msg);}),ct);
            Task backup=null;
            try{
                if(!more){
                    await Task.WhenAny(primary,busySignal.Task,Task.Delay(2200,ct));
                    ct.ThrowIfCancellationRequested();
                    if(!primary.IsCompleted||primary.IsFaulted){
                        CatalogStatus("Checking iTunes and saved matches…");
                        backup=Backup(job,title,by);
                    }
                }
                CatalogPage response=null;
                try{response=await primary;}
                catch(OperationCanceledException){throw;}
                catch(Exception){
                    if(more)throw;
                    if(backup==null)backup=Backup(job,title,by);
                }
                ct.ThrowIfCancellationRequested();
                if(job!=lookupToken||closing)return;
                if(response!=null){
                    total=response.Total;nextOffset=response.Next>off?response.Next:total;
                    MergeRows(response.Rows,response.Cached?"MusicBrainz (saved)":"MusicBrainz",!more);
                    if(!more&&response.Rows.Count==0&&backup==null)backup=Backup(job,title,by);
                }
                if(backup!=null)await backup;
                if(job!=lookupToken||closing)return;
                if(response==null||response.Rows.Count==0){
                    Info(found.Count==0?"No matches available. Try YouTube titles or change your search.":
                        "No MusicBrainz results this time. You can filter, sort and use these matches.");
                    return;
                }
                ShowSourceHelp();
                if(title!=""){
                    var top=Ordered().FirstOrDefault(x=>x.IsBrainz);
                    if(top!=null&&(!more||top.Work!=""))first=top;
                }
            }finally{
                // Cancelled tasks have no UI side effects. Observe any late fault after navigation.
                Observe(primary);if(backup!=null)Observe(backup);
            }
        }catch(OperationCanceledException){}
        catch(Exception err){if(job==lookupToken)CatalogStatus(Problem(err),true);}
        finally{EndLookup(job);}
        if(first!=null&&page==3&&!closing)CheckVersions(first);
    }
    static void Observe(Task job){
        job.ContinueWith(t=>{var observed=t.Exception;},TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously);
    }
}
}
