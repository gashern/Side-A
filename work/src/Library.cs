using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Serialization;

namespace SideA {
[Flags] public enum Kind { Other=0, Studio=1, Live=2, Cover=4, Remix=8, Acoustic=16, Instrumental=32 }
public class Track {
    public string FilePath="", Title="", Artist="", Album="",VideoUrl="";
    public string RecordingId="",ArtistId="",ReleaseId="",Year="",TrackNumber="";
    public void SetCatalog(Track source){
        RecordingId=source.RecordingId;ArtistId=source.ArtistId;
        ReleaseId=source.ReleaseId;Year=source.Year;TrackNumber=source.TrackNumber;
    }
    public void SetMetadata(Track source){
        Title=source.Title;Artist=source.Artist;Album=source.Album;Tags=source.Tags;
        SetCatalog(source);
    }
    public void Edited(string title,string artist,string album){
        if(Title!=title||Artist!=artist)RecordingId="";
        if(Artist!=artist)ArtistId="";
        if(Album!=album||RecordingId==""){ReleaseId="";Year="";TrackNumber="";}
        Title=title;Artist=artist;Album=album;
    }
    [XmlIgnore] public bool IsLink {get{return String.IsNullOrWhiteSpace(FilePath);}}
    public Kind Tags;
    public long Seconds;
    [XmlIgnore] public bool Selected;
    public static string[] Extensions={".mp4",".m4v",".mov",".m4a",".wav",".flac",".mp3",".wma",".wmv",".aac",".mkv",".webm",".avi"};
    public static bool Accepts(string file) {return Extensions.Contains(Path.GetExtension(file).ToLowerInvariant());}
    public static readonly Kind[] Groups={Kind.Studio,Kind.Acoustic,Kind.Live,Kind.Cover,Kind.Remix,Kind.Instrumental,Kind.Other};
    public static readonly Kind[] Filters={Kind.Live,Kind.Cover,Kind.Remix,Kind.Acoustic,Kind.Instrumental};
    public static string Label(Kind k){
        switch(k){case Kind.Other:return "Unclassified";case Kind.Cover:return "Covers";case Kind.Remix:return "Remixes";default:return k.ToString();}
    }
    [XmlIgnore] public Kind Group {get {
        foreach(Kind k in Groups) if(k!=Kind.Studio && (Tags & k)!=0) return k;
        return Tags;
    }}
    public static Kind Guess(string text){
        string s=text.Normalize().ToLowerInvariant().Replace('_',' ');
        Kind k=0;
        if(Regex.IsMatch(s,@"\b(live|concert|unplugged|on stage)\b"))k|=Kind.Live;
        if(Regex.IsMatch(s,@"\b(cover|covered by|tribute)\b"))k|=Kind.Cover;
        if(Regex.IsMatch(s,@"\b(remix|rmx|mashup|rework|club mix|extended mix)\b"))k|=Kind.Remix;
        if(Regex.IsMatch(s,@"\b(acoustic|unplugged)\b"))k|=Kind.Acoustic;
        if(Regex.IsMatch(s,@"\b(instrumental|karaoke|backing track)\b"))k|=Kind.Instrumental;
        if(k==0 && Regex.IsMatch(s,@"\b(studio|official audio|album version|album mix|original mix|original recording)\b"))k=Kind.Studio;
        return k;
    }
    public static Track FromPath(string p) {
        var parts=Regex.Split(Path.GetFileNameWithoutExtension(p),@"\s+[-–—]\s+");
        string title=parts.Length>1?String.Join(" - ",parts.Skip(1)):parts[0];
        return new Track {FilePath=p,Title=title,Artist=parts.Length>1?parts[0]:"",Tags=Guess(title),Selected=true};
    }
    public bool Visible(Kind hide, string query){
        if((Tags&hide)!=0)return false;
        string hay=Artist+" "+Title+" "+Album+" "+Path.GetFileName(FilePath);
        return Regex.Split(query.Trim(),@"\s+").All(x=>hay.IndexOf(x,StringComparison.OrdinalIgnoreCase)>=0);
    }
    public string Name(int style){
        string raw=style==2 ? Path.GetFileNameWithoutExtension(FilePath): (style==0&&!String.IsNullOrWhiteSpace(Artist)?Artist.Trim()+" - ":"")+Title.Trim();
        string safe = new string(raw.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'-':c).ToArray()).Trim().TrimEnd('.');
        if(safe.Length>108) safe=safe.Substring(0,Char.IsHighSurrogate(safe[107])?107:108).TrimEnd(' ','.');
        if(safe.Length==0)safe="Recording";
        if(Regex.IsMatch(safe,@"^(con|prn|aux|nul|com[0-9¹²³]|lpt[0-9¹²³])(\s*\.|$)",RegexOptions.IgnoreCase))safe="_"+safe;
        return safe+".mp3";
    }
    public static string Duration(long seconds){
        if(seconds<=0)return "–:––";
        return TimeSpan.FromSeconds(seconds).ToString(seconds>=3600?@"h\:mm\:ss":@"m\:ss");
    }
}
public class Result {
    public string Title,Path,Message,When;
    public bool Ok;
}
// Kept in the same atomic write as the library and transfer history.
public class SavedQueue {
    public string Draft;
    public List<SavedLine> Lines=new List<SavedLine>();
}
public class SavedLine {
    public string Query,State,Detail,Url;
    public Track PendingTags;
}
// A playlist refers to local files. Keep display metadata for files saved
// from History or removed from the Library without moving the file.
public sealed class PlaylistSong {
    public string FilePath="",Title="",Artist="",Album="";
    public long Seconds;
    public Kind Tags;
    public static PlaylistSong From(Track song){
        return new PlaylistSong{FilePath=song.FilePath,Title=song.Title,Artist=song.Artist,
            Album=song.Album,Seconds=song.Seconds,Tags=song.Tags};
    }
    public Track Resolve(Dictionary<string,Track> library){
        Track found;
        return library.TryGetValue(FilePath,out found)?found:
            new Track{FilePath=FilePath,Title=Title,Artist=Artist,Album=Album,Seconds=Seconds,Tags=Tags};
    }
}
public sealed class Playlist {
    public string Name="";
    public List<PlaylistSong> Songs=new List<PlaylistSong>();
    public int Insert(IEnumerable<Track> tracks,int gap){
        var existing=new HashSet<string>(Songs.Select(x=>x.FilePath),StringComparer.OrdinalIgnoreCase);
        var additions=tracks.Where(t=>!t.IsLink&&existing.Add(t.FilePath)).Select(PlaylistSong.From).ToList();
        Songs.InsertRange(Math.Max(0,Math.Min(gap,Songs.Count)),additions);
        return additions.Count;
    }
}
public enum RepeatMode { Off, All, One }
public class Library {
    public List<Playlist> Playlists=new List<Playlist>();
    public string CurrentPlaylist="";
    public bool Shuffle,Muted;
    public RepeatMode Repeat;
    public int Volume=25;
    public SavedQueue AutoList;
    public Kind Hidden;
    public int CatalogOrder=0,CatalogSource=0;
    public int CombinedSource=0,CombinedOrder=0;
    public bool StudioFirst=true,SkipSaved=true;
    public int Bitrate=192, Naming;
    public string Output="";
    public List<Track> Items=new List<Track>();
    public List<Result> History=new List<Result>();
    static readonly XmlSerializer Xml=new XmlSerializer(typeof(Library));
    public static Library Read(string dir){
        string path=Path.Combine(dir,"Library.xml");
        if(!File.Exists(path)) return new Library();
        using(var f=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})){
            Library lib=(Library)Xml.Deserialize(f);
            if(lib.Volume<0||lib.Volume>100)lib.Volume=25;
            if(!new[]{128,192,256,320}.Contains(lib.Bitrate))lib.Bitrate=192;
            if(lib.Naming<0||lib.Naming>2)lib.Naming=0;
            return lib;
        }
    }
    public void Save(string dir){
        Directory.CreateDirectory(dir);
        var path=Path.Combine(dir,"Library.xml");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Xml.Serialize(fs,this);}
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
}
public static class Browse {
    public const string Studio="https://studio.youtube.com/";
    public static bool Allowed(Uri u){
        if(u==null || !u.IsAbsoluteUri || u.Scheme!="https" || !u.IsDefaultPort || u.UserInfo!="" )return false;
        string h=u.IdnHost.ToLowerInvariant();
        return h=="youtube.com"||h=="www.youtube.com"||h=="m.youtube.com"||h=="music.youtube.com"||h=="consent.youtube.com";
    }
    public static string Video(string s){
        if(String.IsNullOrWhiteSpace(s))return null;
        var m=Regex.Match(s.Trim(),@"^(?:https?://)?(?:(?:www\.|m\.|music\.)?youtube\.com/(?:watch\?(?:[^#\s]*?&)?v=|shorts/|live/|embed/)|(?:www\.)?youtu\.be/)([a-z0-9_-]{11})(?:[?&#/][^\s]*)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return m.Success?"https://www.youtube.com/watch?v="+m.Groups[1].Value:null;
    }
    public static string Target(string q,string extra){
        string s=q.Trim(), video=Video(s);
        if(video!=null)return video;
        if(s.Length==0||s.Length>260||s.Contains("://")||Regex.IsMatch(s,@"(?:youtu\.be|youtube\.com)/",RegexOptions.IgnoreCase))return null;
        return "https://www.youtube.com/results?search_query="+Uri.EscapeDataString((s+" "+extra).Trim());
    }
}
// A short, isolated calibration tone per example. No recorded media or songs.
public static class Samples {
    public static IEnumerable<string> Create(string dir){
        string folder=Path.Combine(dir,"Test tones"); Directory.CreateDirectory(folder);
        string[] labels={"Studio","Live","Cover","Remix","Acoustic","Instrumental","Live cover"};
        for(int i=0;i<labels.Length;i++){
            string p=Path.Combine(folder,"Test signal - "+labels[i]+".wav");
            if(!File.Exists(p)){
                int n=44100*(i%3+2);
                using(var b=new BinaryWriter(new FileStream(p,FileMode.CreateNew,FileAccess.Write))){
                    b.Write(Encoding.ASCII.GetBytes("RIFF")); b.Write(36+2*n); b.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                    b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(44100); b.Write(88200); b.Write((short)2); b.Write((short)16);
                    b.Write(Encoding.ASCII.GetBytes("data")); b.Write(2*n);
                    for(int a=0;a<n;a++) b.Write((short)(2300*Math.Min(1.0,Math.Min(a,n-a)/3000.0)*Math.Sin(a*2*Math.PI*(250+35*i)/44100)));
                }
            }
            yield return p;
        }
    }
}
}
