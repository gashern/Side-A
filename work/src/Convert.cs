using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Windows.Storage;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;

namespace SideA {
public static class Encoder {
    public static async Task<Track> Inspect(string path) {
        Track t=Track.FromPath(path);
        try {
            var f=await StorageFile.GetFileFromPathAsync(path);
            var m=await f.Properties.GetMusicPropertiesAsync();
            t.Seconds=(long)Math.Round(m.Duration.TotalSeconds);
            if(t.Seconds==0){var v=await f.Properties.GetVideoPropertiesAsync();t.Seconds=(long)Math.Round(v.Duration.TotalSeconds);}
            if(!String.IsNullOrWhiteSpace(m.Artist))t.Artist=Clean(m.Artist);
            if(!String.IsNullOrWhiteSpace(m.Album))t.Album=Clean(m.Album);
            if(!String.IsNullOrWhiteSpace(m.Title)){
                t.Title=Clean(m.Title);
                Kind guess=Track.Guess(t.Title);
                if(guess!=Kind.Other)t.Tags=guess;
            }
        } catch(Exception) { /* unsupported metadata is optional */ }
        return t;
    }
    static string Clean(string s){
        var b=new StringBuilder();
        foreach(char c in s) if(!Char.IsControl(c) && c!='\uffff' && c!='\ufffe') b.Append(c);
        return b.ToString().Trim();
    }
    public static async Task<string> Export(Track t,string dir,int kbps,int naming,CancellationToken token,IProgress<double> progress){
        token.ThrowIfCancellationRequested();
        if(!File.Exists(t.FilePath))throw new FileNotFoundException("Source missing. Re-add the recording from its current location.");
        if(!Path.IsPathRooted(dir)||dir.StartsWith(@"\\")||!Directory.Exists(dir))throw new IOException("Choose an existing local destination folder.");
        if(!Track.Accepts(t.FilePath)||t.FilePath.StartsWith(@"\\"))throw new InvalidDataException("Select a supported local media file.");
        var source=await StorageFile.GetFileFromPathAsync(t.FilePath);
        var folder=await StorageFolder.GetFolderFromPathAsync(dir);
        string stem=".sidea-"+Guid.NewGuid().ToString("N");
        string raw=Path.Combine(dir,stem+".mp3"), temp=Path.Combine(dir,stem+".part");
        try{
            var outFile=await folder.CreateFileAsync(stem+".mp3",CreationCollisionOption.FailIfExists);
            var profile=MediaEncodingProfile.CreateMp3(AudioEncodingQuality.High);
            profile.Audio.Bitrate=(uint)kbps*1000;profile.Audio.ChannelCount=2;profile.Audio.SampleRate=44100;
            var conv=new MediaTranscoder { AlwaysReencode=true };
            var prep=await conv.PrepareFileTranscodeAsync(source,outFile,profile).AsTask(token);
            token.ThrowIfCancellationRequested();
            if(!prep.CanTranscode)throw new InvalidDataException("Windows could not read an audio track. Check the codec, protection and file integrity.");
            await prep.TranscodeAsync().AsTask(token,progress);
            token.ThrowIfCancellationRequested();
            WriteTags(t,raw,temp,token);
            token.ThrowIfCancellationRequested();
            return Commit(temp,dir,t.Name(naming));
        }finally{
            DeleteTemporary(temp);DeleteTemporary(raw);
        }
    }
    internal static string Commit(string temp,string dir,string name){
        string baseName=Path.GetFileNameWithoutExtension(name);
        for(int i=1;i<=9999;i++){
            string target=Path.Combine(dir,baseName+(i==1?"":" ("+i+")")+".mp3");
            if(File.Exists(target)||Directory.Exists(target))continue;
            try{File.Move(temp,target);return target;}
            catch(IOException){if(!File.Exists(target))throw;}
        }
        throw new IOException("Choose a new file name or output folder.");
    }
    static void DeleteTemporary(string path) {
        for(int i=0;i<5;i++)try{File.Delete(path);break;}catch(IOException){Thread.Sleep(75);}catch(UnauthorizedAccessException){break;}
    }
    static void Frame(Stream s,string id,string value){
        if(String.IsNullOrWhiteSpace(value))return;
        byte[] name=Encoding.ASCII.GetBytes(id),data=Encoding.Unicode.GetBytes(value);
        s.Write(name,0,4);
        int size=data.Length+3;
        for(int n=24;n>=0;n-=8)s.WriteByte((byte)(size>>n));
        s.WriteByte(0);s.WriteByte(0);s.WriteByte(1);s.WriteByte(255);s.WriteByte(254);s.Write(data,0,data.Length);
    }
    static void CatalogFrames(Stream body,Track track){
        Frame(body,"TYER",track.Year);Frame(body,"TRCK",track.TrackNumber);
        Guid id;
        if(Guid.TryParse(track.ArtistId,out id))Frame(body,"TXXX","MusicBrainz Artist Id\0\uFEFF"+id.ToString());
        if(Guid.TryParse(track.ReleaseId,out id))Frame(body,"TXXX","MusicBrainz Album Id\0\uFEFF"+id.ToString());
        if(!Guid.TryParse(track.RecordingId,out id))return;
        var data=Encoding.ASCII.GetBytes("http://musicbrainz.org\0"+id.ToString());
        var kind=Encoding.ASCII.GetBytes("UFID");
        body.Write(kind,0,4);
        for(int i=24;i>=0;i-=8)body.WriteByte((byte)(data.Length>>i));
        body.WriteByte(0);body.WriteByte(0);body.Write(data,0,data.Length);
    }
    // Replace any initial ID3 header with editable UTF-16 ID3v2.3 tags.
    internal static void WriteTags(Track t,string src,string dest,CancellationToken token){
        using(var input=File.OpenRead(src))
        using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var body=new MemoryStream()){
            byte[] header=new byte[10];
            if(input.Read(header,0,10)!=10)throw new InvalidDataException("This file has no usable audio.");
            long offset=0;
            if(header[0]==73 && header[1]==68 && header[2]==51){
                for(int i=6;i<10;i++)offset=(offset<<7)|(uint)(header[i]&127);
                offset+=10+(header[3]==4 && (header[5]&16)!=0?10:0);
            }
            input.Position=offset;
            if(input.Length-offset<64||input.ReadByte()!=255||(input.ReadByte() & 224)!=224)throw new InvalidDataException("No MP3 frames were produced. Check that the source contains audio.");
            input.Position=offset;
            Frame(body,"TIT2",t.Title); Frame(body,"TPE1",t.Artist); Frame(body,"TALB",t.Album);CatalogFrames(body,t);
            output.Write(new byte[]{73,68,51,3,0,0},0,6);
            for(int i=21;i>=0;i-=7)output.WriteByte((byte)((body.Length>>i)&127));
            body.Position=0;body.CopyTo(output);
            byte[] buffer=new byte[131072];int count;
            while((count=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();output.Write(buffer,0,count);}
        }
    }
    public static string Reason(Exception e){
        if(e is UnauthorizedAccessException)return "Access denied. Check the source and destination folder.";
        if(e is PathTooLongException)return "Try a shorter file name or destination path.";
        if(e is IOException || e is InvalidDataException)return e.Message;
        if(e is OperationCanceledException)return "Cancelled";
        return "Windows couldn't convert this file. Check for unsupported, protected or missing audio. ("+e.HResult.ToString("X8")+")";
    }
}
}
