using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SideA;

class ProgressReport:IProgress<object>{
    public string Latest;
    public void Report(object value){
        var str=value.GetType().GetField("Caption").GetValue(value).ToString();
        if(str!=Latest)Console.WriteLine(str);Latest=str;
    }
}
class DownloadCheck {
    static readonly Type engine=typeof(Library).Assembly.GetType("SideA.Download");
    static string destination;
    static int transfers;
    static void Assert(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("PASS "+s);}
    static Track Execute(string remote,int rate,CancellationToken token,Track saved=null){
        const string canonical="https://www.youtube.com/watch?v=QA_ONLY_000";
        var method=engine.GetMethod("Fetch",BindingFlags.NonPublic|BindingFlags.Static);
        try{return (Track)method.Invoke(null,new object[]{remote,canonical,destination,rate,0,saved,token,new ProgressReport()});}
        catch(TargetInvocationException e){throw e.InnerException;}
    }
    static void Serve(TcpClient client){
        try{using(client)using(var network=client.GetStream()){
            string command="";
            using(var reader=new StreamReader(network,Encoding.ASCII,false,8192,true)){
                command=reader.ReadLine()??"";
                while(!String.IsNullOrEmpty(reader.ReadLine())){}
            }
            if(command.Contains("/wait.mp4")){Interlocked.Increment(ref transfers);Thread.Sleep(6000);return;}
            string contentType="video/mp4";
            byte[] data;
            if(command.Contains("/sample.html")){
                contentType="text/html; charset=utf-8";
                data=Encoding.UTF8.GetBytes("<html><head><title>Field notes &amp; test 01</title></head><body><video controls src='/short.mp4'></video></body></html>");
            }else data=File.ReadAllBytes(Path.GetFullPath(command.Contains("/silent.mp4")?"work/qa/silent.mp4":"work/qa/short.mp4"));
            byte[] header=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: "+contentType+"\r\nContent-Length: "+data.Length+"\r\nConnection: close\r\n\r\n");
            network.Write(header,0,header.Length);network.Write(data,0,data.Length);
        }}catch(IOException){}catch(SocketException){}
    }
    static void Main(string[] args){
        var server=new TcpListener(IPAddress.Loopback,0);
        try{
            destination=Path.GetFullPath(args[0]);
            Directory.CreateDirectory(destination);
            var start=engine.GetMethod("Start",BindingFlags.Static|BindingFlags.NonPublic);
            foreach(string url in new[]{"https://evil.test/v","https://youtube.com/playlist?list=X","--config file","file:///C:/example","https://www.youtube.com@evil.test/watch?v=ABCDEFGHIJK"}){
                bool blocked=false;
                try{start.Invoke(null,new object[]{url,destination,192,0,null,CancellationToken.None,null});}
                catch(TargetInvocationException e){blocked=e.InnerException is InvalidDataException;}
                Assert(blocked,"rejected non-video input");
            }
            server.Start();
            Task.Run(()=>{try{while(true){var client=server.AcceptTcpClient();Task.Run(()=>Serve(client));}}catch(SocketException){}catch(ObjectDisposedException){}});
            var root="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
            var t=Execute(root+"/sample.html",192,CancellationToken.None);
            Console.WriteLine(t.Title+" | "+t.FilePath);
            Assert(t.Seconds==3&&t.Title.Contains("Field notes")&&File.Exists(t.FilePath),"local HTTP media via yt-dlp to verified MP3 with title");
            var t2=Execute(root+"/sample.html",192,CancellationToken.None);
            Assert(t2.FilePath.EndsWith("(2).mp3"),"repeat does not overwrite");
            var saved=new Track{Title="A / B : test",Artist="Renée",Album="Test",Tags=Kind.Studio};
            var t3=Execute(root+"/short.mp4",320,CancellationToken.None,saved);
            Assert(t3.Title==saved.Title&&t3.Tags==Kind.Studio&&t3.FilePath.Contains("Renée - A - B - test"),"bookmark tags and safe names");
            var read=typeof(Library).Assembly.GetType("SideA.Encoder").GetMethod("Inspect");
            var tag=((Task<Track>)read.Invoke(null,new object[]{t3.FilePath})).GetAwaiter().GetResult();
            Assert(tag.Title==saved.Title&&tag.Artist==saved.Artist&&tag.Album==saved.Album,"ID3 round trip");
            bool silent=false;
            try{Execute(root+"/silent.mp4",128,CancellationToken.None);}
            catch(IOException e){Console.WriteLine(e.Message);silent=e.Message.Contains("FFmpeg");}
            Assert(silent,"video without audio rejected");
            bool cancelled=false;
            using(var ct=new CancellationTokenSource()){
                Task.Run(()=>{for(int i=0;i<200&&transfers==0;i++)Thread.Sleep(50);ct.Cancel();});
                try{Execute(root+"/wait.mp4",256,ct.Token);}catch(OperationCanceledException){cancelled=true;}
            }
            Assert(cancelled&&transfers>0,"cancel running download");
            Assert(!Directory.GetDirectories(destination,".sidea-*").Any()&&Directory.GetFiles(destination).Length==3,"staging cleanup");
        }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
        finally{server.Stop();}
    }
}
