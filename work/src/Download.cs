using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;

namespace SideA {
internal sealed class TransferProgress {
    public readonly double Value;
    public readonly string Caption;
    public TransferProgress(double value,string caption){Value=value;Caption=caption;}
}
internal static class Download {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    internal static Track Start(string link, string dir,int rate,int naming,Track saved,CancellationToken token,IProgress<TransferProgress> progress){
        string video=Browse.Video(link);
        if(video==null)throw new InvalidDataException("Paste a single YouTube video link.");
        return Fetch(video,video,dir,rate,naming,saved,token,progress);
    }
    static string Clean(string text){
        if(String.IsNullOrWhiteSpace(text)||text=="NA"||text=="null")return "";
        var b=new StringBuilder();
        foreach(char c in text){
            if(b.Length>=240)break;
            if(c=='\n'||c=='\r'||c=='\t')b.Append(' ');
            else if(XmlConvert.IsXmlChar(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format)b.Append(c);
        }
        return Regex.Replace(b.ToString().Trim(),@"\s+"," ");
    }
    static string Field(IDictionary<string,object> fields,string key){
        object value;
        return fields.TryGetValue(key,out value)&&value!=null?Clean(Convert.ToString(value,Inv)):"";
    }
    static Track Description(IDictionary<string,object> meta,string url,Track saved){
        string title=Field(meta,"title"), artist=Field(meta,"artist");
        if(title=="")title="YouTube "+url.Substring(url.Length-11);
        if(artist=="")artist=Field(meta,"uploader");
        var result=new Track{Title=title,Artist=artist,Album=Field(meta,"album"),Tags=Track.Guess(title),VideoUrl=url};
        if(saved!=null){
            if(saved.Title!="")result.Title=saved.Title;
            if(saved.Artist!="")result.Artist=saved.Artist;
            if(saved.Album!="")result.Album=saved.Album;
            result.Tags=saved.Tags;
            result.SetCatalog(saved);
        }
        return result;
    }
    static Track Fetch(string source,string video,string dir,int kbps,int naming,Track saved,CancellationToken token,IProgress<TransferProgress> observer){
        token.ThrowIfCancellationRequested();
        if(!new[]{128,192,256,320}.Contains(kbps))throw new InvalidDataException("Choose a supported MP3 bitrate.");
        if(String.IsNullOrWhiteSpace(dir)||!Regex.IsMatch(dir,@"^[A-Za-z]:\\")||dir.StartsWith(@"\\"))throw new IOException("Choose a local output folder.");
        ToolProcess.Check();
        dir=Path.GetFullPath(dir);
        Directory.CreateDirectory(dir);
        string stub=".sidea-"+Guid.NewGuid().ToString("N");
        string work=Path.Combine(dir,stub);
        Directory.CreateDirectory(work);
        Action<double,string> send=(value,text)=>{if(observer!=null)observer.Report(new TransferProgress(value,text));};
        try{
            send(1,"Reading video information…");
            var meta=new Dictionary<string,object>();
            object gate=new object();
            Action<string> update=line=>{
                lock(gate){
                    const string head="SA_META ";
                    if(line.StartsWith(head,StringComparison.Ordinal)){
                        try{
                            var parsed=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(line.Substring(head.Length));
                            if(parsed!=null)meta=parsed;
                        }catch(ArgumentException){}catch(InvalidOperationException){}
                    }else if(line.StartsWith("SA_PROGRESS ",StringComparison.Ordinal)){
                        double pct;
                        if(Double.TryParse(line.Substring(12).Trim().TrimEnd('%'),NumberStyles.Float,Inv,out pct)&&pct>=0&&pct<=100)
                            send(3+pct*.68,"Downloading audio   ·   "+pct.ToString("0",Inv)+"%");
                        else send(3,"Downloading audio…");
                    }
                }
            };
            // Only a normalized, single video enters this path. Ignore machine-wide
            // options, authentication, plug-ins, and external configuration.
            string[] args={
                "--ignore-config","--no-plugin-dirs","--no-remote-components","--no-cache-dir","--no-update",
                "--no-playlist","--no-overwrites","--no-mtime","--encoding","utf-8","--color","never",
                "--socket-timeout","25","--retries","2","--fragment-retries","2","--abort-on-unavailable-fragments",
                "--match-filters","!is_live & live_status!=?is_upcoming & !has_drm",
                "--ffmpeg-location",ToolProcess.Folder,"--format","bestaudio/best","--output","source.%(ext)s",
                "--no-simulate","--print","before_dl:SA_META %(.{title,uploader,artist,album,duration})j",
                "--progress","--progress-delta","0.3","--newline","--progress-template","download:SA_PROGRESS %(progress._percent_str)s",
                "--",source
            };
            ToolProcess.Run("yt-dlp",work,args,token,update);
            var inputs=Directory.GetFiles(work,"source.*").Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^source\.[a-zA-Z0-9]{1,10}$") && !p.EndsWith(".part",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(inputs.Length!=1||new FileInfo(inputs[0]).Length==0)
                throw new InvalidDataException("No finished, unprotected video was available. Live and upcoming streams are skipped.");
            var t=Description(meta,video,saved);
            double seconds;
            Double.TryParse(Field(meta,"duration"),NumberStyles.Float,Inv,out seconds);
            send(72,"Encoding MP3   ·   "+kbps+" kbps");
            ToolProcess.Run("ffmpeg",work,new[]{
                "-nostdin","-hide_banner","-loglevel","error","-n","-protocol_whitelist","file","-i",Path.GetFileName(inputs[0]),
                "-map","0:a:0","-vn","-sn","-dn","-map_metadata","-1","-map_chapters","-1",
                "-c:a","libmp3lame","-b:a",kbps.ToString(Inv)+"k","-ar","44100","-ac","2","-id3v2_version","0",
                "-progress","pipe:1","-nostats","encoded.mp3"
            },token,line=>{
                double us;
                if(seconds>0&&line.StartsWith("out_time_us=",StringComparison.Ordinal)&&Double.TryParse(line.Substring(12),NumberStyles.Float,Inv,out us)){
                    double ratio=Math.Min(1,Math.Max(0,us/1e6/seconds));
                    send(72+23*ratio,"Encoding MP3   ·   "+(100*ratio).ToString("0",Inv)+"%");
                }
            });
            token.ThrowIfCancellationRequested();send(96,"Writing tags and checking the MP3…");
            string tagged=Path.Combine(work,"verified.mp3");
            Encoder.WriteTags(t,Path.Combine(work,"encoded.mp3"),tagged,token);
            var fields=new Dictionary<string,string>();
            ToolProcess.Run("ffprobe",work,new[]{"-v","error","-protocol_whitelist","file","-select_streams","a:0","-show_entries","stream=codec_name,duration,bit_rate","-of","default=noprint_wrappers=1","verified.mp3"},token,
                line=>{int i=line.IndexOf('=');if(i>0)fields[line.Substring(0,i)]=line.Substring(i+1).Trim();});
            string codec,duration,rate;
            double actual;int bitRate;
            if(!fields.TryGetValue("codec_name",out codec)||codec!="mp3"||!fields.TryGetValue("duration",out duration)
                ||!Double.TryParse(duration,NumberStyles.Float,Inv,out actual)||!(actual>0)||Double.IsInfinity(actual)
                ||!fields.TryGetValue("bit_rate",out rate)||!Int32.TryParse(rate,out bitRate)||Math.Abs(bitRate-kbps*1000)>1500)
                throw new InvalidDataException("The MP3 did not pass verification. Check that the video has a usable audio track.");
            t.Seconds=(long)Math.Round(actual);
            token.ThrowIfCancellationRequested();
            string name=t.Name(naming==2?1:naming);
            t.FilePath=Encoder.Commit(tagged,dir,name);
            return t;
        }finally{
            // This directory is new per transfer. Never follow links or recurse.
            if(Path.GetFileName(work)==stub && Path.GetDirectoryName(work).TrimEnd('\\').Equals(dir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)){
                for(int retry=0;retry<5;retry++){
                    try{
                        if(!Directory.Exists(work)||(File.GetAttributes(work)&FileAttributes.ReparsePoint)!=0)break;
                        foreach(string file in Directory.EnumerateFiles(work))File.Delete(file);
                        Directory.Delete(work);break;
                    }catch(IOException){Thread.Sleep(100);}catch(UnauthorizedAccessException){break;}
                }
            }
        }
    }
}
}
