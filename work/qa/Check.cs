using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SideA;
class Check {
 static void Expect(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
 static void Main(string[] a){try{Run(a).GetAwaiter().GetResult();}catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}}
 static async Task Run(string[] args){
  var dir=Path.GetFullPath(args[0]);Directory.CreateDirectory(dir);
  var lib=new Library{Hidden=Kind.Live|Kind.Cover|Kind.Remix,Output=dir};
  foreach(string filename in Samples.Create(dir))lib.Items.Add(await Encoder.Inspect(filename));
  lib.Save(dir);lib=Library.Read(dir);
  Expect(lib.Items.Count==7 && lib.Items.Count(x=>x.Visible(lib.Hidden,""))==3 && lib.Hidden==(Kind.Live|Kind.Cover|Kind.Remix),"saved preferences and overlapping categories");
  Expect(lib.Items[0].Group==Kind.Studio && lib.Items[1].Group==Kind.Live && lib.Items[2].Group==Kind.Cover && lib.Items[3].Group==Kind.Remix,"studio live cover remix");
  Expect(Track.FromPath("Live - Track.wav").Tags==Kind.Other,"artist name never used for classification");
  Expect(Browse.Video("https://youtu.be/ABCDEFGHI-J?t=20")=="https://www.youtube.com/watch?v=ABCDEFGHI-J" && Browse.Video("https://www.youtube.com/watch?v=ABCDEFGHI-J&list=OTHER")!=null,"video URLs");
  Expect(Browse.Target("https://youtube.com.badhost.example/watch?v=ABCDEFGHI-J","")==null && Browse.Video("https://www.youtube.com@localhost/watch?v=ABCDEFGHI-J")==null && !Browse.Allowed(new Uri("https://youtube.com.example.org")),"host checks");
  Expect(Browse.Target("A & B","official audio").EndsWith("A%20%26%20B%20official%20audio"),"search encoding");
  var t=lib.Items[0];t.Title="Écho: 01 / test";t.Artist="Renée";t.Album="Tést album";
  foreach(var rate in new[]{128,192,256,320}){
   var path=await Encoder.Export(t,dir,rate,0,CancellationToken.None,null);
   var output=await Encoder.Inspect(path);
   var f=await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
   var m=await f.Properties.GetMusicPropertiesAsync();
   Console.WriteLine(path+" "+m.Bitrate+" "+output.Title+" "+output.Artist+" "+output.Album+" "+output.Seconds);
   Expect(m.Bitrate==rate*1000 && output.Title==t.Title && output.Artist==t.Artist && output.Album==t.Album && output.Seconds==2,"MP3 and ID3 "+rate);
  }
  Expect(Directory.GetFiles(dir,"*.mp3").Length==4,"duplicate safety");
  var c=new CancellationTokenSource(); c.Cancel();
  try{await Encoder.Export(t,dir,128,2,c.Token,null);throw new Exception("No cancel");}catch(OperationCanceledException){Expect(true,"cancelled export");}
  string bad=Path.Combine(dir,"bad.wav");File.WriteAllText(bad,"bad");
  bool failed=false;try{await Encoder.Export(Track.FromPath(bad),dir,192,0,CancellationToken.None,null);}catch(Exception e){Console.WriteLine(Encoder.Reason(e));failed=true;}
  Expect(failed&&Directory.GetFiles(dir,".sidea*").Length==0,"invalid input and cleanup");
  var big=Path.GetFullPath("work/qa/long.wav");
  if(File.Exists(big)){
    var c2=new CancellationTokenSource();bool interrupted=false;
    var progress=new Progress<double>(x=>{if(x>0)c2.Cancel();});
    try{await Encoder.Export(Track.FromPath(big),dir,192,0,c2.Token,progress);}
    catch(Exception){interrupted=c2.IsCancellationRequested;}
    Expect(interrupted&&Directory.GetFiles(dir,".sidea*").Length==0&&!File.Exists(Path.Combine(dir,"long.mp3")),"cancelled active encoding and removed partials");
  }
  foreach(var file in args.Skip(1)){
   var p=await Encoder.Export(Track.FromPath(Path.GetFullPath(file)),dir,192,1,CancellationToken.None,null);
   Expect((await Encoder.Inspect(p)).Seconds>0,"input "+file);
  }
 }
}

