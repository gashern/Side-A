using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SideA {
partial class MainView {
    async Task<List<Recording>> ComboSuggestions(string title,string artist,int source,CancellationToken ct){
        MusicBrainz.QueryPath(title,artist,0);
        if(source==4){
            var local=lib.Items.ToList();
            return await Task.Run(()=>catalog.Local(title,artist,local,ct),ct);
        }
        if(source==0||source==1){
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(ct)){
                var token=linked.Token;
                var retry=new TaskCompletionSource<bool>();
                var task=Task.Run(()=>catalog.Search(title,artist,0,token,s=>retry.TrySetResult(true)),token);
                Observe(task);
                if(source==0)await Task.WhenAny(task,retry.Task,Task.Delay(2200,ct));
                try{
                    if(source==1||task.IsCompleted){
                        var mb=await task;
                        if(source==1||mb.Rows.Count!=0)return mb.Rows;
                    }
                }catch(OperationCanceledException){throw;}
                catch(Exception){if(source==1)throw;}
                finally{linked.Cancel();}
            }
        }
        ct.ThrowIfCancellationRequested();
        var other=await Task.Run(()=>catalog.Other(SearchMode.Store,title,artist,ct),ct);
        return other.Rows;
    }
    void EditCombined(){
        if(comboPick==null||busy||importing)return;
        var selected=comboPick;
        var current=CombinedTags(selected);
        var win=new Window{Owner=this,Title="Edit MP3 tags",Width=490,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,Background=B(Paper),Icon=Icon,FontFamily=FontFamily,MaxHeight=Math.Max(420,SystemParameters.WorkArea.Height-24)};
        var p=Stack();p.Margin=new Thickness(22);
        win.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Put(p,Txt("Edit MP3 tags",21,Ink,true));
        var subtitle=Put(p,Txt(selected.Title,12,Muted));subtitle.Margin=M(0,4,0,9);subtitle.ToolTip=selected.Title;
        var inputs=new List<TextBox>();
        foreach(string name in new[]{"Title","Artist","Album"}){
            Put(p,Txt(name,13,Ink,true)).Margin=M(0,7,0,4);
            inputs.Add(Put(p,new TextBox{Height=34,MaxLength=400,Padding=M(10,3,10,3)}));
        }
        var label=Put(p,Row(-1,12,-1));label.Margin=M(0,8,0,4);
        Put(label,Txt("Year",13,Ink,true));Put(label,Txt("Track",13,Ink,true),2);
        var extra=Put(p,Row(-1,12,-1));
        inputs.Add(Put(extra,new TextBox{Height=34,MaxLength=4,Padding=M(10,3,10,3)}));
        inputs.Add(Put(extra,new TextBox{Height=34,MaxLength=14,Padding=M(10,3,10,3)},2));
        Track basis=current;
        Action<Track> fill=t=>{
            basis=t;var fields=new[]{t.Title,t.Artist,t.Album,t.Year,t.TrackNumber};
            for(int i=0;i<fields.Length;i++)inputs[i].Text=fields[i];
        };
        fill(current);
        var note=Put(p,Hint("Applies only to this video. Existing files are unchanged.",12));note.Margin=M(0,11);
        CancellationTokenSource pending=null;
        if(lib.CombinedSource!=3){
            var bar=Put(p,Row(0,9,-1));bar.Margin=M(0,10,0,5);
            var find=Put(bar,Btn("Find tags",null,"\uE721","border"));
            var list=Put(bar,new ComboBox{Height=35,MaxDropDownHeight=235,FontSize=12,VerticalContentAlignment=VerticalAlignment.Center,IsEnabled=false},2);
            var choices=new List<Track>();
            list.SelectionChanged+=delegate{if(list.SelectedIndex>=0&&list.SelectedIndex<choices.Count){fill(choices[list.SelectedIndex]);note.Text="Check the recording and edition before applying.";note.Foreground=B(Muted);}};
            find.Click+=async delegate{
                if(pending!=null){pending.Cancel();return;}
                string title=inputs[0].Text.Trim(),artist=inputs[1].Text.Trim();
                if(title==""){note.Text="Enter a recording title first.";return;}
                var job=pending=new CancellationTokenSource();var ct=job.Token;
                var old=find.Content;find.Content="Cancel";list.Items.Clear();choices.Clear();list.IsEnabled=false;
                note.Text="Checking "+providers[lib.CombinedSource]+" for matching releases…";note.Foreground=B(Muted);
                try{
                    var options=await ComboSuggestions(title,artist,lib.CombinedSource,ct);
                    if(ct.IsCancellationRequested||!win.IsVisible)return;
                    foreach(var item in options.OrderBy(o=>(o.Tags&lib.Hidden)!=0).ThenBy(o=>o.Group==selected.Group?0:1)){
                        foreach(var rel in item.Releases.Take(12).DefaultIfEmpty()){
                            item.Choice=rel;
                            var tags=item.Metadata();
                            choices.Add(tags);
                            string caption=String.Join("  ·  ",new[]{tags.Artist,tags.Title,tags.Album,tags.Year,rel==null?"":rel.Country,tags.TrackNumber==""?"":"#"+tags.TrackNumber,item.Source}.Where(x=>x!=""));
                            var text=Txt(caption,12);text.MaxWidth=390;text.ToolTip=caption;
                            list.Items.Add(text);
                        }
                    }
                    list.IsEnabled=choices.Count>0;
                    note.Text=choices.Count==0?"No matches. Edit the fields manually.":"Select a match to fill the fields.";
                    if(choices.Count>0)list.IsDropDownOpen=true;
                }catch(OperationCanceledException){note.Text="Lookup stopped. You can still edit the fields.";}
                catch(Exception e){note.Text=Problem(e);note.Foreground=B(Rust);}
                finally{pending=null;job.Dispose();find.Content=old;}
            };
        }
        win.Closed+=delegate{if(pending!=null)pending.Cancel();};
        var actions=Put(p,Stack(true));actions.HorizontalAlignment=HorizontalAlignment.Right;actions.Margin=M(0,14);
        Put(actions,Btn("Cancel",()=>win.Close(),null,"border")).IsCancel=true;
        var use=Put(actions,Btn("Apply tags",()=>{
            string name=inputs[0].Text.Trim(),year=inputs[3].Text.Trim();
            if(name==""||year!=""&&!System.Text.RegularExpressions.Regex.IsMatch(year,@"^[0-9]{4}$")){
                note.Text="Enter a title and a four-digit year or leave the year blank.";note.Foreground=B(Rust);return;
            }
            var tag=new Track{VideoUrl=selected.Video,Seconds=selected.Seconds};
            tag.SetMetadata(basis);tag.Edited(name,inputs[1].Text.Trim(),inputs[2].Text.Trim());
            tag.Year=year;tag.TrackNumber=inputs[4].Text.Trim();tag.Tags=selected.Tags==Kind.Other?basis.Tags:selected.Tags;
            if(basis.Year!=tag.Year||basis.TrackNumber!=tag.TrackNumber)tag.ReleaseId="";
            combinedEdits[selected.Video]=tag;win.DialogResult=true;
        },"\uE73E","hot"));
        use.Margin=M(9);use.IsDefault=true;
        if(win.ShowDialog()==true){SyncCombined();Info("Tags ready for this video   •   "+combinedEdits[selected.Video].Title);}
    }
}
}
