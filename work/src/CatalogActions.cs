using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SideA {
partial class MainView {
    Track pendingTags;
    string pendingLink;
    Border tagsBar;
    TextBlock tagsLine;
    Button tagButton;
    Track lastDownloaded;
    void Details(){
        inspector.Children.Clear();
        var rec=picked;
        if(rec==null){
            Put(inspector,Txt("Recording details",18,Ink,true));
            Put(inspector,Hint("Select a result to review its source, duration and available release details.")).Margin=M(0,9);
            Separate(inspector,18);
            Put(inspector,Txt("How versions are sorted",14,Ink,true));
            Put(inspector,Hint("Studio comes first. Titles, release details and MusicBrainz credits help identify live versions, covers and remixes. Likely studio is an estimate.")).Margin=M(0,8);
            Put(inspector,Hint("Offline searches your library and saved results. Missing version information stays unclassified.",12)).Margin=M(0,13);
            return;
        }
        var top=Put(inspector,Row(0,-1,0));
        Put(top,new Artwork(Array.IndexOf(Track.Groups,rec.Group),46));
        var meta=Put(top,Stack(),1);meta.Margin=M(11,0,4);meta.VerticalAlignment=VerticalAlignment.Center;
        var name=Put(meta,Txt(rec.Title,16,Ink,true));name.ToolTip=rec.Title;
        var artist=Put(meta,Txt(rec.Artist!=""?rec.Artist:rec.Channel,13,Muted));artist.ToolTip=artist.Text;artist.Margin=M(0,3);
        if(rec.IsBrainz&&Mode!=SearchMode.Offline)Put(top,Btn("",()=>{
            Guid id;
            if(Guid.TryParseExact(rec.Id,"D",out id))try{Process.Start(new ProcessStartInfo("https://musicbrainz.org/recording/"+id.ToString()){UseShellExecute=true});}
            catch(Exception ex){Info(ex.Message,true);}
        },"\uE8A7","bare","View this recording on MusicBrainz"),2);
        var source=Put(inspector,Txt(rec.Source+(Mode==SearchMode.Offline?"   ·   Saved":"")+(rec.Channel!=""?"   ·   "+rec.Channel:""),12,Muted));
        source.Margin=M(0,8);source.ToolTip=source.Text;
        if(rec.Comment!=""){
            var c=Put(inspector,Hint(rec.Comment,12));c.Margin=M(0,9);c.MaxHeight=48;c.TextTrimming=TextTrimming.CharacterEllipsis;c.ToolTip=rec.Comment;
        }
        var cap=Put(inspector,Txt(rec.Label+"   ·   "+Track.Duration(rec.Seconds)+(rec.First==""?"":"   ·   "+MusicBrainz.Year(rec.First)),13,Rust,true));
        cap.ToolTip=cap.Text;cap.Margin=M(0,12);
        if(matching!=null&&matching.Seconds>0&&rec.Seconds>0){
            long delta=Math.Abs(matching.Seconds-rec.Seconds);
            var difference=Put(inspector,Txt("Your file  "+Track.Duration(matching.Seconds)+"   ·   "+delta+" sec difference",12,delta>10?Rust:Green));difference.Margin=M(0,5);
        }
        Separate(inspector,13);
        if(rec.Releases.Count==1&&!rec.IsBrainz){
            var album=Put(inspector,Txt(rec.Choice.Album,14,Ink,true));album.ToolTip=rec.Choice.Display;
            Put(inspector,Txt(rec.Choice.Date+(rec.Choice.Number==""?"":"   ·   Track "+rec.Choice.Number),12,Muted)).Margin=M(0,4);
        }else if(rec.Releases.Count!=0){
            Put(inspector,Txt("Release   ·   "+rec.Releases.Count+" available",13,Ink,true));
            var field=Put(inspector,new ComboBox{ItemsSource=rec.Releases,SelectedItem=rec.Choice,MinHeight=34,MaxDropDownHeight=310,FontSize=13,VerticalContentAlignment=VerticalAlignment.Center,Margin=M(0,7,0,4)});
            var option=new FrameworkElementFactory(typeof(TextBlock));
            option.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Display"));
            option.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);option.SetValue(FrameworkElement.MaxWidthProperty,425.0);
            option.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            field.ItemTemplate=new DataTemplate{VisualTree=option};
            field.ToolTip=rec.Choice.Display;
            var fine=Put(inspector,Txt("",12,Muted));
            Action show=()=>{
                var rel=rec.Choice;
                fine.Text=String.Join("   ·   ",new[]{rel.Kind,rel.Date,rel.Country,rel.Number==""?"":"Track "+rel.Number}.Where(x=>x!=""));
                fine.ToolTip=field.ToolTip=rel.Display;
            };
            field.SelectionChanged+=delegate{if(field.SelectedItem!=null){userPicked=true;rec.Choice=(Edition)field.SelectedItem;show();}};
            show();
        }else if(rec.IsBrainz)Put(inspector,Hint("No associated release is listed.",12));
        if(rec.IsBrainz&&Mode!=SearchMode.Offline){
        var check=Put(inspector,Btn(rec.Checked?"Recheck credits":"Check version credits",()=>CheckVersions(rec),"\uE73E","border","Look up the recording and other performances of the same work"));
        check.Margin=M(0,12,0,0);
        }else if(!rec.IsBrainz)Put(inspector,Hint(rec.Source=="Library"?"Saved library details.":"Check the version. Titles can be incomplete.",12)).Margin=M(0,6);
        Separate(inspector,14);
        if(matching!=null){
            var accept=Put(inspector,Btn("Apply to library",ApplyCatalog,"\uE73E","hot"));accept.Height=39;
            if(!matching.IsLink&&String.Equals(Path.GetExtension(matching.FilePath),".mp3",StringComparison.OrdinalIgnoreCase)){
                Put(inspector,Btn("Save tagged MP3 copy",TaggedCopy,"\uE896","border")).Margin=M(0,7);
                Put(inspector,Hint("Apply updates the library only. A copy preserves audio and replaces tags. Artwork and other tags may be omitted.",12)).Margin=M(0,9);
            }else Put(inspector,Hint("Changes apply to this entry and future exports. Original media stays untouched.",12)).Margin=M(0,9);
        }else{
            if(tagVideo!=""){
                var apply=Put(inspector,Btn("Use tags for this video",ApplyCatalog,"\uE73E","hot"));apply.Height=40;apply.Margin=M(0,0,8,8);
            }
            if(!String.IsNullOrEmpty(rec.Video)&&tagVideo!=rec.Video){
                if(compareTags!=null){
                    Put(inspector,Hint("Tags to use   ·   "+compareTags.Artist+" — "+compareTags.Title,12)).Margin=M(0,0,0,7);
                    Put(inspector,Btn("Clear selected tags",()=>{compareTags=null;Details();},"\uE711","bare")).Margin=M(0,0,0,4);
                }
                var open=Put(inspector,Btn("Use this video",()=>ChooseVideo(rec),"\uE714",tagVideo==""?"hot":"border"));
                open.Height=40;
                Put(inspector,Hint("Loads this link in the YouTube tab. Review the video before choosing Download MP3.",12)).Margin=M(0,9);
                return;
            }
            if(tagVideo==""&&rec.Source!="YouTube"){
                var compare=Put(inspector,Btn("Compare videos",CompareVideos,"\uE8CB","hot","Search YouTube titles with your saved filters"));
                compare.Height=40;compare.Margin=M(0,0,0,7);
            }
            var find=Put(inspector,Btn("Find on YouTube",SearchFromRecording,"\uE721","border"));find.Height=37;
            Put(inspector,Hint("Check the video you choose. The selected tags appear above the viewer and can be cleared before downloading.",12)).Margin=M(0,10);
        }
    }
    void ApplyCatalog(){
        if(picked==null||busy||importing)return;
        var tags=picked.Metadata();
        if(matching!=null){
            if(!lib.Items.Contains(matching)){Info("That item has left your library.",true);return;}
            matching.SetMetadata(tags);
            if(!matching.Visible(lib.Hidden,filter.Text))matching.Selected=false;
            collapsed.Remove(matching.Group);matching=null;tagVideo="";
            Save();ShowPage(0);
            Info("Recording tags applied to the library. Original media is unchanged.");
        }else if(tagVideo!=""){
            var url=tagVideo;
            LoadVideo(url);Stage(tags,url);
        }
    }
    async void TaggedCopy(){
        if(picked==null||matching==null||busy||importing)return;
        var source=matching;var item=picked.Metadata();item.FilePath=source.FilePath;item.Seconds=source.Seconds;
        if(!String.Equals(Path.GetExtension(item.FilePath),".mp3",StringComparison.OrdinalIgnoreCase))return;
        string output=lib.Output;int naming=lib.Naming;StopLookup();importing=true;inspector.IsEnabled=false;
        Info("Writing a tagged copy…");
        try{
            string path=await Task.Run(()=>CopyMp3(item,output,naming));
            item.FilePath=path;
            if(closing)return;
            lib.Items.Add(item);
            lib.History.Insert(0,new Result{Title=item.Title,Ok=true,When=DateTime.Now.ToString("MMM d, yyyy   h:mm tt"),Path=path,Message="Tagged copy   ·   Original audio"});
            if(lib.History.Count>150)lib.History.RemoveRange(150,lib.History.Count-150);
            matching=null;Save();ShowPage(2);Info("Tagged copy saved   •   "+path);
        }catch(Exception e){Info("Couldn't save the tagged copy. "+Encoder.Reason(e),true);}
        finally{importing=false;inspector.IsEnabled=true;RenderTracks();SyncVideo();}
    }
    internal static string CopyMp3(Track item,string output,int style){
        if(String.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||output.StartsWith(@"\\")||item.FilePath.StartsWith(@"\\"))
            throw new IOException("Choose a local file and output folder.");
        Directory.CreateDirectory(output);
        var temp=Path.Combine(output,".sidea-"+Guid.NewGuid().ToString("N")+".part");
        try{
            Encoder.WriteTags(item,item.FilePath,temp,CancellationToken.None);
            return Encoder.Commit(temp,output,item.Name(style));
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void SearchFromRecording(){
        if(picked==null||busy||importing)return;
        var data=picked.Metadata();
        var k=data.Group;
        var additive=k==Kind.Other?"":k==Kind.Studio?"official audio":k.ToString().ToLowerInvariant();
        var query=(data.Artist+" "+data.Title).Trim();
        if(query.Length>225)query=query.Substring(0,225);
        CloseWeb();ShowPage(1);lastUrl=null;webText.Text=query;mode=additive==""?(Kind?)null:k;RefreshPresets();
        Stage(data,"");Navigate(false);
    }
    void Stage(Track item,string video){
        pendingTags=item;pendingLink=video;ShowTags();
        Info("Selected recording tags   •   Confirm the recording before you download.");
    }
    void ClearStage(){
        pendingTags=null;pendingLink="";ShowTags();
    }
    Track PreparedTags(string url){
        return pendingTags!=null&&(String.IsNullOrEmpty(pendingLink)||pendingLink==url)?pendingTags:null;
    }
    void ShowTags(){
        if(tagsBar==null)return;
        var tag=PreparedTags(ActiveVideo());
        tagsBar.Visibility=tag==null?Visibility.Collapsed:Visibility.Visible;
        if(tag!=null){
            tagsLine.Text=(tag.RecordingId!=""?"MusicBrainz":"Selected tags")+"   ·   "+(tag.Artist==""?"":tag.Artist+" — ")+tag.Title+(tag.Album==""?"":"   /   "+tag.Album);
            tagsLine.ToolTip=tagsLine.Text;
        }
    }
    UIElement TagStrip(){
        var strip=Row(-1,0);strip.Margin=M(13,2,4,2);
        tagsLine=Put(strip,Txt("",13,Rust,true));
        Put(strip,Btn("Clear tags",()=>{ClearStage();Info("Selected tags cleared.");},"\uE711","bare"),1);
        tagsBar=Box(strip,Peach,"Transparent",8);tagsBar.Margin=M(0,0,0,7);tagsBar.Visibility=Visibility.Collapsed;
        return tagsBar;
    }
}
}
