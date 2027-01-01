using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using J=System.Collections.Generic.Dictionary<string,object>;

namespace SideA {
internal class Edition {
    public string Id="",Album="",Date="",Country="",Number="",Kind="",Media="";
    public bool Official,Secondary,Live,Remix;
    public string Display {get{
        return String.Join("  ·  ",new[]{Album,Date,Country,Media,Number==""?"":"#"+Number}.Where(s=>s!=""));
    }}
    public override string ToString(){return Display;}
}
internal class Recording {
    public string Source="MusicBrainz",Video="",Channel="";
    public bool IsBrainz{get{return Source=="MusicBrainz";}}
    public string Id="",Title="",Artist="",ArtistId="",Comment="",First="",Work="";
    public string OriginalId="";
    public int Score;
    public long Seconds;
    public Kind Tags;
    public bool Inferred,Checked;
    public List<Edition> Releases=new List<Edition>();
    public Edition Choice;
    public Kind Group{get{return new Track{Tags=Tags}.Group;}}
    public string Label{get{return Inferred?"Likely studio":Tags==Kind.Other?"Unclassified":Tags.ToString();}}
    public Track Metadata(){
        return new Track{Title=Title,Artist=Artist,Album=Choice==null?"":Choice.Album,Seconds=Seconds,Tags=Tags,
            RecordingId=IsBrainz?Id:OriginalId,ArtistId=ArtistId,ReleaseId=Choice==null?"":Choice.Id,
            Year=MusicBrainz.Year(Choice==null||Choice.Date==""?First:Choice.Date),TrackNumber=Choice==null?"":Choice.Number};
    }
    public void AddTypes(Kind value){
        if(value==Kind.Other)return;
        Tags=(Tags|value)&~Kind.Studio;Inferred=false;
    }
}
internal class CatalogPage {
    public List<Recording> Rows=new List<Recording>();
    public int Total,Next;
    public bool Cached;
}
internal sealed partial class MusicBrainz {
    public const int PageSize=30;
    readonly string cache;
    const string Endpoint="https://musicbrainz.org/ws/2/";
    static readonly int[] Backoff={10,30,90};
    static readonly HttpClient Client=MakeClient();
    static readonly SemaphoreSlim Limit=new SemaphoreSlim(1,1);
    static DateTime next=DateTime.MinValue;
    public MusicBrainz(string root){cache=Path.Combine(root,"Catalog cache");}
    static HttpClient MakeClient(){
        if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.SystemDefault)
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate});
        client.Timeout=TimeSpan.FromSeconds(18);client.MaxResponseContentBufferSize=12*1024*1024;
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent","SideA/"+typeof(Library).Assembly.GetName().Version.ToString(3)+" ( https://taciousgames.com/ )");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }
    internal static string Text(J obj,string key){
        object v;
        if(obj==null||!obj.TryGetValue(key,out v)||v==null)return "";
        string s=Convert.ToString(v,CultureInfo.InvariantCulture);
        s=Regex.Replace(s,@"[\x00-\x1f\u202a-\u202e\u2066-\u2069\ufffe\uffff]"," ").Trim();
        if(s.Length>500)s=s.Substring(0,Char.IsHighSurrogate(s[499])?499:500);
        return s;
    }
    static J Child(J obj,string key){object o;return obj!=null&&obj.TryGetValue(key,out o)?o as J:null;}
    static IEnumerable<object> ArrayOf(J obj,string key){
        object o;
        if(obj==null||!obj.TryGetValue(key,out o)||!(o is IList))return Enumerable.Empty<object>();
        return ((IList)o).Cast<object>();
    }
    static IEnumerable<J> Objects(J obj,string key){return ArrayOf(obj,key).OfType<J>();}
    static int Number(J j,string key){int v;return Int32.TryParse(Text(j,key),out v)?v:0;}
    public static string Year(string value){return Regex.Match(value??"",@"^\d{4}").Value;}
    static string MbId(J j){Guid id;return Guid.TryParseExact(Text(j,"id"),"D",out id)?id.ToString():"";}
    static string Credit(J item){
        var s=new StringBuilder();
        foreach(var c in Objects(item,"artist-credit")){
            string name=Text(c,"name");if(name=="")name=Text(Child(c,"artist"),"name");
            s.Append(name);object join;if(c.TryGetValue("joinphrase",out join)&&join!=null)s.Append(join);
        }
        return Regex.Replace(s.ToString(),@"[\x00-\x1f]"," ").Trim();
    }
    static string Literal(string value){return "\""+value.Trim().Replace("\\","\\\\").Replace("\"","\\\"")+"\"";}
    internal static string Query(string title,string artist){
        title=title.Trim();artist=artist.Trim();
        if(artist==""&&Regex.IsMatch(title,@"\s[-–—]\s")){
            var fields=new Regex(@"\s+[-–—]\s+").Split(title,2);artist=fields[0];title=fields[1];
        }
        var parts=new List<string>();
        if(title!="")parts.Add("recording:"+Literal(title));
        if(artist!="")parts.Add("artist:"+Literal(artist));
        // Repeat an existing criterion in the OR so unofficial recordings remain searchable.
        return parts.Count==0?"":String.Join(" AND ",parts)+" AND (status:official^2 OR "+parts[0]+")";
    }
    internal static string QueryPath(string title,string artist,int offset){
        string query=Query(title,artist);
        if(query==""||query.Length>1700||query.IndexOf("://",StringComparison.Ordinal)>=0||Regex.IsMatch(query,@"(youtu\.be|youtube\.com)/",RegexOptions.IgnoreCase))
            throw new InvalidDataException("Use an artist or recording title here. Paste video links on the YouTube tab.");
        return "recording/?fmt=json&limit="+PageSize+"&offset="+offset+"&query="+Uri.EscapeDataString(query);
    }
    internal string CacheName(string path){
        using(var sha=SHA256.Create()){
            return Path.Combine(cache,BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-","")+".json");
        }
    }
    static J Parse(string s){
        if(String.IsNullOrEmpty(s)||s.Length>12*1024*1024)throw new InvalidDataException("Invalid MusicBrainz response.");
        var obj=new JavaScriptSerializer{MaxJsonLength=12*1024*1024,RecursionLimit=90}.Deserialize<J>(s);
        if(obj==null||obj.ContainsKey("error")||!(obj.ContainsKey("recordings")||obj.ContainsKey("id")))
            throw new InvalidDataException("No usable MusicBrainz response. Try again later.");
        return obj;
    }
    internal static CatalogPage ParsePage(string json,int offset){return BuildPage(Parse(json),offset);}
    void Store(string path,string data){
        try{
            string folder=Path.GetDirectoryName(path);Directory.CreateDirectory(folder);
            File.WriteAllText(path,data,new UTF8Encoding(false));
            var files=new DirectoryInfo(folder).EnumerateFiles("*.json").Where(f=>Regex.IsMatch(f.Name,@"^[0-9A-F]{64}\.json$")).OrderByDescending(f=>f.LastWriteTimeUtc);
            foreach(var old in files.Skip(80))old.Delete();
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    async Task<J> Get(string path,CancellationToken ct,Action<string> notice,Action<bool> cached){
        string file=CacheName(path);
        J saved=null;
        try{
            if(File.Exists(file)&&new FileInfo(file).Length<12*1024*1024){
                saved=Parse(File.ReadAllText(file));
                if(DateTime.UtcNow-File.GetLastWriteTimeUtc(file)<TimeSpan.FromDays(2)){cached(true);return saved;}
            }
        }catch(Exception ex){if(ex is OutOfMemoryException)throw;saved=null;}
        for(int attempt=0;attempt<=Backoff.Length;attempt++){
            ct.ThrowIfCancellationRequested();
            if(attempt>0){
                int delay=Math.Max(Backoff[attempt-1],(int)Math.Ceiling((next-DateTime.UtcNow).TotalSeconds));
                notice("MusicBrainz will retry in "+delay+"s ("+attempt+" of "+Backoff.Length+").");
                await Task.Delay(TimeSpan.FromSeconds(delay),ct).ConfigureAwait(false);
            }
            await Limit.WaitAsync(ct).ConfigureAwait(false);
            try{
                var wait=next-DateTime.UtcNow;
                if(wait.TotalSeconds>2)notice("MusicBrainz requested a pause. Waiting "+Math.Ceiling(wait.TotalSeconds)+"s.");
                if(wait>TimeSpan.Zero)await Task.Delay(wait,ct).ConfigureAwait(false);
                next=DateTime.UtcNow.AddMilliseconds(1150);
                using(var reply=await Client.GetAsync(Endpoint+path,ct).ConfigureAwait(false)){
                    if(reply.StatusCode==HttpStatusCode.OK){
                        string json=await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                        ct.ThrowIfCancellationRequested();
                        var obj=Parse(json);
                        Store(file,json);return obj;
                    }
                    int status=(int)reply.StatusCode;
                    if(status==400)throw new InvalidDataException("MusicBrainz couldn't read this search. Try a simpler title.");
                    if(status==404)throw new InvalidDataException("This MusicBrainz record is no longer available.");
                    if(status!=429&&status!=503&&status!=502&&status!=504)
                        throw new InvalidDataException("MusicBrainz returned HTTP "+status+". Try again later.");
                    var retry=reply.Headers.RetryAfter;
                    double pause=1.15;
                    if(retry!=null&&retry.Delta.HasValue)pause=Math.Max(pause,retry.Delta.Value.TotalSeconds);
                    if(retry!=null&&retry.Date.HasValue)pause=Math.Max(pause,(retry.Date.Value-DateTimeOffset.UtcNow).TotalSeconds);
                    next=DateTime.UtcNow.AddSeconds(Math.Min(86400,pause));
                }
            }catch(HttpRequestException){}
            catch(TaskCanceledException){ct.ThrowIfCancellationRequested();}
            finally{Limit.Release();}
            if(saved!=null&&path.IndexOf("/?fmt=")<0){cached(true);return saved;}
        }
        if(saved!=null){cached(true);return saved;}
        throw new InvalidDataException("MusicBrainz is unavailable.");
    }
    internal async Task<CatalogPage> Search(string title,string artist,int offset,CancellationToken ct,Action<string> notice){
        bool used=false;
        var obj=await Get(QueryPath(title,artist,offset),ct,notice,b=>used=b).ConfigureAwait(false);
        var page=BuildPage(obj,offset);page.Cached=used;return page;
    }
    static CatalogPage BuildPage(J root,int offset){
        var page=new CatalogPage{Total=Number(root,"count"),Next=offset};
        foreach(var r in Objects(root,"recordings")){
            page.Next++;
            var row=new Recording{Id=MbId(r),Title=Text(r,"title"),Artist=Credit(r),Comment=Text(r,"disambiguation"),Score=Number(r,"score"),First=Text(r,"first-release-date"),Seconds=(long)Math.Round(Number(r,"length")/1000.0)};
            if(row.Id==""||row.Title==""||page.Rows.Any(x=>x.Id==row.Id))continue;
            var credit=Objects(r,"artist-credit").FirstOrDefault();
            row.ArtistId=MbId(Child(credit,"artist"));
            foreach(J rel in Objects(r,"releases")){
                string album=Text(rel,"title");if(album=="")continue;
                var group=Child(rel,"release-group");
                var types=ArrayOf(group,"secondary-types").OfType<string>().ToList();
                var media=Objects(rel,"media").FirstOrDefault();
                var track=Objects(media,"track").FirstOrDefault()??Objects(media,"tracks").FirstOrDefault();
                var edition=new Edition{Album=album,Id=MbId(rel),Country=Text(rel,"country"),Date=Text(rel,"date"),Kind=Text(group,"primary-type"),
                    Media=Text(media,"format"),Number=Text(track,"number"),Official=Text(rel,"status")=="Official",
                    Secondary=types.Any(a=>a=="Compilation"||a=="DJ-mix"||a=="Mixtape/Street"||a=="Demo"||a=="Interview"||a=="Spokenword"||a=="Audiobook"||a=="Audio drama"||a=="Field recording"),
                    Live=types.Contains("Live"),Remix=types.Contains("Remix")||types.Contains("DJ-mix")};
                row.Releases.Add(edition);
            }
            row.Releases=row.Releases.OrderByDescending(x=>x.Official).ThenBy(x=>x.Secondary).ThenBy(x=>x.Kind=="Album"?0:x.Kind=="Single"?1:2)
                .ThenBy(x=>x.Date==""?"9999":x.Date).ThenBy(x=>x.Album).ToList();
            row.Choice=row.Releases.FirstOrDefault();
            // Use the version suffix, not isolated words in song or performer names.
            var suffix=Regex.Match(row.Title,@"(?:[\(\[]|\s[–—-]\s)(.+)$").Value;
            string cue=row.Comment+" "+suffix;
            row.Tags=Track.Guess(cue);
            if(Regex.IsMatch(cue,@"\b(dj[- ]mix|dub mix|club edit|dance mix)\b",RegexOptions.IgnoreCase))row.AddTypes(Kind.Remix);
            if(row.Releases.Any()&&row.Releases.All(x=>x.Live))row.AddTypes(Kind.Live);
            if(row.Releases.Any()&&row.Releases.All(x=>x.Remix))row.AddTypes(Kind.Remix);
            foreach(var tag in Objects(r,"tags")){
                if(Number(tag,"count")>0)row.AddTypes(AttributeKind(Text(tag,"name")));
            }
            ApplyRecording(row,r);
            if(row.Tags==Kind.Other&&row.Releases.Any(x=>x.Official&&!x.Secondary&&!x.Live&&!x.Remix&&(x.Kind=="Album"||x.Kind=="Single"||x.Kind=="EP"))
                &&!Regex.IsMatch(cue,@"\b(demo|outtake|rehearsal|alternate take|session|interview)\b",RegexOptions.IgnoreCase)){
                row.Tags=Kind.Studio;row.Inferred=true;
            }
            page.Rows.Add(row);
        }
        return page;
    }
    static Kind AttributeKind(string text){
        switch(text.ToLowerInvariant()){
            case "live":case "live recording":return Kind.Live;
            case "cover":case "cover version":return Kind.Cover;
            case "remix":return Kind.Remix;
            case "acoustic":case "unplugged":return Kind.Acoustic;
            case "instrumental":case "karaoke":return Kind.Instrumental;
            default:return Kind.Other;
        }
    }
    static void Attributes(Recording row,J rel){
        foreach(string name in ArrayOf(rel,"attributes").OfType<string>())row.AddTypes(AttributeKind(name));
    }
    static void ApplyRecording(Recording row,J data){
        foreach(var rel in Objects(data,"relations")){
            if(Text(rel,"type")=="performance"){
                Attributes(row,rel);
                if(row.Work=="")row.Work=MbId(Child(rel,"work"));
            }
            if(Text(rel,"type")=="remix"&&Text(rel,"direction")=="forward")row.AddTypes(Kind.Remix);
        }
    }
    internal static Dictionary<string,Kind> ReadWork(string json){return WorkFlags(Parse(json));}
    static Dictionary<string,Kind> WorkFlags(J data){
        var flags=new Dictionary<string,Kind>();
        foreach(var rel in Objects(data,"relations")){
            var id=MbId(Child(rel,"recording"));
            if(id==""||Text(rel,"type")!="performance")continue;
            var row=new Recording();Attributes(row,rel);
            Kind old;flags.TryGetValue(id,out old);flags[id]=old|row.Tags;
        }
        return flags;
    }
    internal async Task<Recording> Detail(Recording row,CancellationToken ct,Action<string> notice){
        var obj=await Get("recording/"+row.Id+"?inc=work-rels+recording-rels&fmt=json",ct,notice,b=>{}).ConfigureAwait(false);
        if(MbId(obj)!=row.Id)throw new InvalidDataException("MusicBrainz returned a different recording.");
        var result=new Recording{Id=row.Id};ApplyRecording(result,obj);return result;
    }
    internal async Task<Dictionary<string,Kind>> Versions(string work,CancellationToken ct,Action<string> notice){
        var obj=await Get("work/"+work+"?inc=recording-rels&fmt=json",ct,notice,b=>{}).ConfigureAwait(false);
        if(MbId(obj)!=work)throw new InvalidDataException("MusicBrainz returned a different work.");
        return WorkFlags(obj);
    }
}
}
