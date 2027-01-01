using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using J=System.Collections.Generic.Dictionary<string,object>;

namespace SideA {
internal enum SearchMode { Auto, Store, Videos, Offline }
internal sealed partial class MusicBrainz {
    const string StoreEndpoint="https://itunes.apple.com/search?media=music&entity=song&country=US&limit=50&term=";
    static readonly SemaphoreSlim StoreLimit=new SemaphoreSlim(1,1);
    static DateTime storeNext=DateTime.MinValue;
    string Secondary(string key){return Path.Combine(cache,"Titles",Path.GetFileName(CacheName(key)));}
    static string Fold(string s){
        string normal=(s??"").ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return Regex.Replace(Regex.Replace(normal,@"\p{Mn}+",""),@"[^\p{L}\p{N}]+"," ").Trim();
    }
    static Kind Detect(string title,string album,bool video,out bool inferred){
        inferred=false;
        string extra=Regex.Match(title,@"(?:[\(\[\|【]|\s[–—-]\s)(.+)$").Value;
        var k=Track.Guess(extra);
        if(Regex.IsMatch(title,@"(?i)\b(live (?:at|from|in|on|version|performance|session|concert)|concert footage|unplugged|recorded live)\b|(?i)\s+live\s*$"))k|=Kind.Live;
        if(Regex.IsMatch(title,@"(?i)\b(cover by|cover of|tribute to|cast version|cover version|originally (?:by|performed by)|as made famous by)\b|\s+cover\s*$"))k|=Kind.Cover;
        if(Regex.IsMatch(extra,@"(?i)\b\d{4} mix\b|\b(?:club|extended|dub|dance|radio|house|trance|DJ) mix\b"))k|=Kind.Remix;
        if(Regex.IsMatch(title,@"(?i)\b(remix|remixed|rmx|mashup|club mix|dance mix|extended mix|dub mix)\b"))k|=Kind.Remix;
        if(Regex.IsMatch(title,@"(?i)\b(acoustic|unplugged)\b"))k|=Kind.Acoustic;
        if(Regex.IsMatch(title,@"(?i)\b(instrumental|karaoke|backing track)\b"))k|=Kind.Instrumental;
        if(Regex.IsMatch(album,@"(?i)(?:^|[\[( -])live (at|from|in|on)\b|[\[(]live[\])]"))k|=Kind.Live;
        if(Regex.IsMatch(album,@"(?i)\bremixes\b"))k|=Kind.Remix;
        if(Regex.IsMatch(album,@"(?i)\b(karaoke|backing tracks)\b"))k|=Kind.Instrumental;
        if(Regex.IsMatch(album,@"(?i)\b(tribute to|cover versions|covers of)\b"))k|=Kind.Cover;
        if((k&~Kind.Studio)!=Kind.Other)return k&~Kind.Studio;
        if(k==Kind.Studio||Regex.IsMatch(title,@"(?i)\b(studio version|studio recording|album version|official audio)\b"))return Kind.Studio;
        if((!video&&album!=""||Regex.IsMatch(title,@"(?i)\bofficial (?:music )?video\b"))&&
            !Regex.IsMatch(title+" "+album,@"(?i)\b(demo|outtake|rehearsal|interview|alternate take|take \d+|session|live recording)\b")){
            inferred=true;return Kind.Studio;
        }
        return Kind.Other;
    }
    internal static Recording VideoRow(string id,string name,string channel,long seconds,string live,string date){
        if(!Regex.IsMatch(id,@"\A[a-zA-Z0-9_-]{11}\z")||name==""||live=="is_upcoming"||live=="is_live")return null;
        string artist="",title=name;
        var pair=new Regex(@"\s+[-–—]\s+").Split(title,2);
        if(pair.Length==2&&!Regex.IsMatch(pair[1],@"(?i)^(live|cover|acoustic|instrumental|remix|official|lyrics?|video|audio|studio|remaster(ed)?)\b")){
            artist=pair[0];title=pair[1];
        }else if(Regex.IsMatch(channel,@"(?i)(?:-\s*Topic|VEVO)$"))artist=Regex.Replace(channel,@"(?i)\s*(?:-\s*Topic|VEVO)$","").Trim();
        bool inferred;
        Kind k=Detect(title,"",true,out inferred);
        if(k==Kind.Other&&Regex.IsMatch(channel,@"(?i)\s*-\s*Topic$")&&!Regex.IsMatch(title,@"(?i)\b(demo|outtake|rehearsal|interview|take \d+|session)\b")){k=Kind.Studio;inferred=true;}
        if(live=="was_live"||live=="post_live"){k=(k|Kind.Live)&~Kind.Studio;inferred=false;}
        return new Recording{Id="yt-"+id,Source="YouTube",Title=title,Artist=artist,Channel=channel,
            Video=Browse.Video("https://youtu.be/"+id),Tags=k,Inferred=inferred,Seconds=seconds,First=Year(date)};
    }
    static Recording FromData(J j){
        string id=Text(j,"id"),name=Text(j,"title"),source=Text(j,"source");
        if(name.Length==0)return null;
        if(source=="YouTube")return VideoRow(id,name,Text(j,"channel"),Number(j,"duration"),Text(j,"live_status"),Text(j,"upload_date"));
        if(source!="iTunes"||!Regex.IsMatch(id,@"^\d{1,20}$"))return null;
        string album=Text(j,"album"),artist=Text(j,"artist"),date=Text(j,"date");
        bool inferred;
        var k=Detect(name,album,false,out inferred);
        var row=new Recording{Source=source,Id="it-"+id,Title=name,Artist=artist,First=date,Seconds=Number(j,"duration"),Tags=k,Inferred=inferred};
        if(album!=""){
            row.Choice=new Edition{Album=album,Date=date,Number=Text(j,"number"),Media="Digital",Country="US",Kind="Release"};
            row.Releases.Add(row.Choice);
        }
        return row;
    }
    static List<Recording> FromRows(IEnumerable<J> data){
        var result=new List<Recording>();
        foreach(var fields in data.Take(60)){
            var row=FromData(fields);
            if(row==null||result.Any(x=>x.Id==row.Id))continue;
            row.Score=100-result.Count;result.Add(row);
        }
        return result;
    }
    static List<Recording> ReadTitles(string file){
        if(!File.Exists(file)||new FileInfo(file).Length>512*1024)return new List<Recording>();
        var data=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=12}.Deserialize<List<J>>(File.ReadAllText(file));
        return FromRows(data);
    }
    void Remember(string path,List<J> rows){
        if(rows.Count>0)Store(path,new JavaScriptSerializer().Serialize(rows));
    }
    internal void RememberTitle(string url,string title,string channel){
        string canonical=Browse.Video(url);if(canonical==null)return;
        Remember(Secondary("single "+canonical),new List<J>{new J{{"source","YouTube"},{"title",title},{"channel",channel},{"id",canonical.Substring(canonical.Length-11)}}});
    }
    internal Recording KnownTitle(string url){
        try{return ReadTitles(Secondary("single "+url)).FirstOrDefault();}
        catch(Exception e){if(e is OutOfMemoryException)throw;return null;}
    }
    // Keep only text and identifiers. Do not follow preview, artwork or media links.
    static async Task<List<J>> StoreData(string term,CancellationToken ct){
        await StoreLimit.WaitAsync(ct).ConfigureAwait(false);
        try{
            var wait=storeNext-DateTime.UtcNow;
            if(wait>TimeSpan.Zero)await Task.Delay(wait,ct).ConfigureAwait(false);
            storeNext=DateTime.UtcNow.AddMilliseconds(3200);
            using(var reply=await Client.GetAsync(StoreEndpoint+Uri.EscapeDataString(term),ct).ConfigureAwait(false)){
                reply.EnsureSuccessStatusCode();
                var json=await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                var response=new JavaScriptSerializer{MaxJsonLength=2*1024*1024,RecursionLimit=24}.Deserialize<J>(json);
                var rows=new List<J>();
                foreach(var entry in Objects(response,"results").Take(50)){
                    if(Text(entry,"kind")!="song")continue;
                    string date=Regex.Match(Text(entry,"releaseDate"),@"^\d{4}-\d\d-\d\d").Value;
                    var row=new J{{"source","iTunes"},{"id",Text(entry,"trackId")},{"title",Text(entry,"trackName")},
                        {"artist",Text(entry,"artistName")},{"album",Text(entry,"collectionName")},{"date",date},
                        {"number",Text(entry,"trackNumber")},{"duration",(int)Math.Round(Number(entry,"trackTimeMillis")/1000.0)}};
                    rows.Add(row);
                }
                return rows;
            }
        }finally{StoreLimit.Release();}
    }
    static List<J> VideoData(string term,CancellationToken ct){
        var rows=new List<J>();
        var args=new[]{"--ignore-config","--no-plugin-dirs","--no-remote-components","--no-cache-dir","--no-update",
            "--flat-playlist","--skip-download","--simulate","--encoding","utf-8","--color","never","--socket-timeout","8",
            "--retries","0","--extractor-retries","0","--print","SA_TITLE %(.{id,title,channel,duration,live_status,upload_date})j","--","ytsearch30:"+term};
        ToolProcess.Run("yt-dlp",ToolProcess.Folder,args,ct,line=>{
            if(!line.StartsWith("SA_TITLE ",StringComparison.Ordinal)||line.Length>20000)return;
            try{
                var item=new JavaScriptSerializer{MaxJsonLength=20000,RecursionLimit=8}.Deserialize<J>(line.Substring(9));
                var safe=new J{{"source","YouTube"}};
                foreach(string key in new[]{"id","title","channel","duration","live_status","upload_date"})safe[key]=Text(item,key);
                lock(rows)if(rows.Count<30)rows.Add(safe);
            }catch(ArgumentException){}catch(InvalidOperationException){}
        });
        return rows;
    }
    internal async Task<CatalogPage> Other(SearchMode mode,string title,string artist,CancellationToken token){
        string term=Regex.Replace((artist+" "+title).Trim(),@"\s+"," ");
        if(term==""||mode!=SearchMode.Store&&mode!=SearchMode.Videos)throw new InvalidDataException("Enter a title or artist.");
        string file=Secondary(mode+" "+term.ToLowerInvariant());
        var page=new CatalogPage();
        try{
            page.Rows=ReadTitles(file);
            if(page.Rows.Count>0&&DateTime.UtcNow-File.GetLastWriteTimeUtc(file)<TimeSpan.FromMinutes(mode==SearchMode.Store?2880:30)){
                page.Cached=true;return page;
            }
        }catch(Exception e){if(e is OutOfMemoryException)throw;}
        using(var op=CancellationTokenSource.CreateLinkedTokenSource(token)){
            op.CancelAfter(TimeSpan.FromSeconds(mode==SearchMode.Store?10:20));
            try{
                var data=mode==SearchMode.Store?await StoreData(term,op.Token).ConfigureAwait(false):VideoData(term,op.Token);
                op.Token.ThrowIfCancellationRequested();
                var rows=FromRows(data);
                if(rows.Count>0){Remember(file,data);page.Rows=rows;}
                else if(page.Rows.Count>0)page.Cached=true;
            }catch(Exception err){
                token.ThrowIfCancellationRequested();if(err is OutOfMemoryException)throw;
                if(page.Rows.Count==0)throw new InvalidDataException((mode==SearchMode.Store?"iTunes":"YouTube title search")+" is unavailable.");
                page.Cached=true;
            }
        }
        return page;
    }
    static Recording LibraryRow(Track t,int index){
        var row=new Recording{Source="Library",OriginalId=t.RecordingId,Id=t.RecordingId!=""?t.RecordingId:"local-"+index,Title=t.Title,Artist=t.Artist,First=t.Year,
            ArtistId=t.ArtistId,Video=Browse.Video(t.VideoUrl)??"",Tags=t.Tags,Seconds=t.Seconds,Score=85};
        if(row.Tags==Kind.Other)row.Tags=Detect(row.Title,t.Album??"",true,out row.Inferred);
        if(!String.IsNullOrWhiteSpace(t.Album)){
            row.Choice=new Edition{Album=t.Album,Id=t.ReleaseId,Number=t.TrackNumber,Date=t.Year};
            row.Releases.Add(row.Choice);
        }
        return row;
    }
    static IEnumerable<FileInfo> SavedFiles(string folder){
        if(!Directory.Exists(folder))return new FileInfo[0];
        try{
            return new DirectoryInfo(folder).EnumerateFiles("*.json").Where(f=>Regex.IsMatch(f.Name,@"^[0-9A-F]{64}\.json$")&&f.Length<=12*1024*1024)
                .OrderByDescending(f=>f.LastWriteTimeUtc).Take(80).ToList();
        }catch(IOException){return new FileInfo[0];}catch(UnauthorizedAccessException){return new FileInfo[0];}
    }
    internal List<Recording> Local(string title,string artist,List<Track> library,CancellationToken ct){
        string[] words=Fold(title+" "+artist).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        var result=new Dictionary<string,Recording>();var flags=new Dictionary<string,Kind>();
        // An exact saved search can include relevant results that omit one of the query words.
        string term=Regex.Replace((artist+" "+title).Trim(),@"\s+"," ").ToLowerInvariant();
        string mb=term==""?"":CacheName(QueryPath(title,artist,0));
        string store=Secondary(SearchMode.Store+" "+term),video=Secondary(SearchMode.Videos+" "+term);
        bool exact=false;
        Action<Recording> add=row=>{
            if(String.IsNullOrWhiteSpace(row.Title)||result.ContainsKey(row.Id))return;
            string text=Fold(row.Title+" "+row.Artist+" "+row.Channel+" "+(row.Choice==null?"":row.Choice.Album));
            if(exact||words.All(w=>text.Contains(w)))result.Add(row.Id,row);
        };
        foreach(var f in SavedFiles(cache)){
            ct.ThrowIfCancellationRequested();
            try{
                exact=f.FullName==mb;
                var data=Parse(File.ReadAllText(f.FullName));
                if(data.ContainsKey("recordings"))foreach(var row in BuildPage(data,0).Rows)add(row);
                else{
                    var detail=new Recording();ApplyRecording(detail,data);
                    if(detail.Tags!=Kind.Other){Kind existing;flags.TryGetValue(MbId(data),out existing);flags[MbId(data)]=existing|detail.Tags;}
                    foreach(var p in WorkFlags(data)){
                        Kind v;flags.TryGetValue(p.Key,out v);flags[p.Key]=v|p.Value;
                    }
                }
            }catch(Exception e){if(e is OutOfMemoryException)throw;}
        }
        foreach(var row in result.Values){
            Kind tags;if(flags.TryGetValue(row.Id,out tags))row.AddTypes(tags);
        }
        foreach(var f in SavedFiles(Path.Combine(cache,"Titles"))){
            ct.ThrowIfCancellationRequested();
            exact=f.FullName==store||f.FullName==video;
            try{foreach(var row in ReadTitles(f.FullName))add(row);}
            catch(Exception e){if(e is OutOfMemoryException)throw;}
        }
        exact=false;int i=0;
        foreach(var t in library){ct.ThrowIfCancellationRequested();add(LibraryRow(t,i++));}
        return result.Values.OrderByDescending(r=>r.Score).ToList();
    }
}
}
