using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace SideA {
partial class MainView {
    sealed class AutoWindow : Window {
        readonly MainView app;
        readonly Grid entry,queue;
        readonly TextBox input;
        readonly TextBlock count,summary,activity;
        readonly Button start,cancelRun,resume,retry,edit,saveLeft,folder,closeList,fresh;
        readonly ListBox rows;
        readonly ProgressBar meter;
        bool running,exitAfterStop;
        int saved,skipped,failed;
        int Done {get{return saved+skipped+failed;}}
        public AutoWindow(MainView main){
            app=main;Owner=main;Icon=main.Icon;Title="Side A  ·  Auto list";
            Width=Math.Min(762,SystemParameters.WorkArea.Width-30);
            Height=Math.Min(602,SystemParameters.WorkArea.Height-30);
            MinWidth=660;MinHeight=488;ShowInTaskbar=false;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Background=B(Paper);UseLayoutRounding=true;
            var shell=new Grid{Background=B(Paper)};Content=shell;
            var layout=Put(shell,Col(0,0,-1));layout.Margin=M(23,16,23,17);
            var header=Put(layout,Row(0,-1,0));
            var symbol=Put(header,Box(Glyph("\uE8FD",19),Peach,"Transparent",9,9));symbol.Margin=M(0,0,11);
            Put(header,Txt("Auto list",23,Ink,true),1);
            Put(header,Txt("MP3   ·   "+app.lib.Bitrate+" kbps",14,Ink,true),2);
            string hidden=String.Join(", ",Track.Filters.Where(x=>(app.lib.Hidden&x)!=0).Select(Track.Label));
            var settings=Put(layout,Stack(),0,1);settings.Margin=M(1,11,1,12);
            var rule=Put(settings,Txt((app.lib.StudioFirst?"Studio first   ·   ":"")+app.sorts[app.lib.CombinedOrder]+
                (app.lib.CombinedSource==4?"   ·   Offline search":"")+"   ·   "+(hidden==""?"All versions shown":"Hiding "+hidden),13,Ink,true));
            rule.ToolTip=rule.Text;
            var output=Put(settings,Txt(app.lib.Output,13,Muted));output.Margin=M(0,4);output.ToolTip=output.Text;

            entry=Put(layout,Col(0,47,-1,42,0,47),0,2);
            Put(entry,Hint("Enter one search or YouTube link per line. Searches use the first visible result. Links use the exact video.",14));
            var tools=Put(entry,Row(0,0,0,-1),0,1);
            Put(tools,Btn("Paste",Paste,"\uE77F","border","Append clipboard text to the list"));
            Put(tools,Btn("Load .txt",LoadText,"\uE8E5","border","Replace the list with a text file"),1).Margin=M(8);
            Put(tools,Btn("Clear",()=>{input.Clear();input.Focus();},null,"link"),2);
            count=Put(tools,Txt("",13,Muted,true),3);count.HorizontalAlignment=HorizontalAlignment.Right;
            input=new TextBox{Style=new Style(typeof(TextBox)),BorderThickness=new Thickness(0),FontSize=15,
                TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalContentAlignment=VerticalAlignment.Top,
                Background=B(White),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            System.Windows.Automation.AutomationProperties.SetName(input,"One search or link per line");
            var pane=Put(entry,new Grid(),0,2);
            var frame=Put(pane,Box(input,White,Line,10,11));
            input.IsKeyboardFocusedChanged+=delegate{frame.BorderBrush=B(input.IsKeyboardFocused?Hot:Line);};
            var hint=Put(pane,Txt("Artist – Song title\nAnother artist – Another song\nhttps://youtu.be/…",15,Faint));
            hint.Margin=M(16,13,15);hint.VerticalAlignment=VerticalAlignment.Top;hint.IsHitTestVisible=false;hint.LineHeight=24;
            var opts=Put(entry,Row(-1,0),0,3);
            var skip=Put(opts,new CheckBox{Content="Skip MP3s already in my library",IsChecked=app.lib.SkipSaved,VerticalAlignment=VerticalAlignment.Center});
            skip.Click+=delegate{app.lib.SkipSaved=skip.IsChecked==true;app.Save();};
            Put(opts,Btn("Save list",()=>SaveText(false),"\uE74E","bare"),1);
            Put(entry,Hint("Only download videos you own or have permission to save."),0,4);
            var actions=Put(entry,Row(-1,0,0),0,5);actions.Margin=M(0,9);
            Put(actions,Btn("Close",Close,null,"border"),1).Height=38;
            start=Put(actions,Btn("Start downloads",()=>Run(false),"\uE896","hot"),2);start.Height=38;start.Margin=M(9);
            input.TextChanged+=delegate{
                app.autoDraft=input.Text;
                hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                int n=AutoLines(input.Text).Length;
                count.Text=n+(n==1?" entry":" entries");start.IsEnabled=n>0;
            };
            input.Text=app.autoDraft;
            if(input.Text.Length==0){start.IsEnabled=false;count.Text="0 entries";}

            queue=Put(layout,Col(0,29,5,10,-1,46,42),0,2);
            summary=Put(queue,Txt("",17,Ink,true));
            activity=Put(queue,Txt("",13,Muted),0,1);
            meter=Put(queue,new ProgressBar{Foreground=B(Hot),Background=B("#E2E2DB"),BorderThickness=new Thickness(0)},0,2);
            rows=new ListBox{BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                ItemTemplate=(DataTemplate)FindResource("AutoLine"),Background=B(White)};
            ScrollViewer.SetHorizontalScrollBarVisibility(rows,ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetIsVirtualizing(rows,true);
            System.Windows.Automation.AutomationProperties.SetName(rows,"Download queue");
            Put(queue,Box(rows,White,Line,10,4),0,4);
            var utility=Put(queue,Row(0,0,-1,0),0,5);
            folder=Put(utility,Btn("Open folder",()=>app.OpenDirectory(app.lib.Output),"\uE8B7","bare"));
            saveLeft=Put(utility,Btn("Save remaining",()=>SaveText(true),"\uE74E","bare","Save waiting and failed entries to a text file"),1);
            retry=Put(utility,Btn("Retry failed",()=>Run(true),"\uE72C","border"),3);
            var footer=Put(queue,Row(0,0,-1,0,0),0,6);
            edit=Put(footer,Btn("Edit list",Edit,"\uE70F","border"));edit.Height=38;
            fresh=Put(footer,Btn("New list",()=>{Edit();input.Clear();},null,"border"),1);fresh.Height=38;fresh.Margin=M(8);
            closeList=Put(footer,Btn("Close",Close,null,"border"),3);closeList.Height=38;
            cancelRun=Put(footer,Btn("Stop",Stop,"\uE71A","dark","Cancel the active item and keep the rest for later   Esc"),4);
            resume=Put(footer,Btn("Resume",()=>Run(false),"\uE768","hot"),4);
            foreach(var b in new[]{cancelRun,resume}){b.Margin=M(9);b.Height=38;b.MinWidth=115;}
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;if(running)Stop();else Close();}};
            Closing+=(s,e)=>{if(running){e.Cancel=true;exitAfterStop=true;Stop();}};
            if(app.autoItems==null)ShowEditor();
            else{BindQueue();EndRun();}
            Loaded+=delegate{
                if(app.autoItems==null)input.Focus();
                else if(!running)ShowNext();
            };
        }
        void ShowEditor(){
            entry.Visibility=Visibility.Visible;queue.Visibility=Visibility.Collapsed;
            input.CaretIndex=input.Text.Length;
            input.Focus();
        }
        void Edit(){
            rows.ItemsSource=null;app.autoItems=null;
            ShowEditor();
        }
        void Paste(){
            try{
                string text=Clipboard.GetText();
                if(String.IsNullOrWhiteSpace(text))return;
                if(input.Text.Length>0&&!input.Text.EndsWith("\n"))input.AppendText(Environment.NewLine);
                input.AppendText(text);input.CaretIndex=input.Text.Length;input.Focus();input.ScrollToEnd();
            }catch(Exception){MessageBox.Show(this,"Paste directly into the list with Ctrl+V.","Clipboard unavailable");}
        }
        void LoadText(){
            var choose=new OpenFileDialog{Title="Load searches",Filter="Text files (*.txt)|*.txt",CheckFileExists=true};
            if(choose.ShowDialog(this)!=true)return;
            try{
                var text=File.ReadAllText(choose.FileName,new UTF8Encoding(false,true));
                if(text.Contains('\0'))throw new InvalidDataException("Select a plain text file.");
                input.SelectAll();input.SelectedText=text;input.CaretIndex=0;input.Focus();input.ScrollToHome();
            }catch(Exception e){MessageBox.Show(this,"Choose a UTF-8 text file.\n"+e.Message,"Couldn’t load the list");}
        }
        void SaveText(bool remaining){
            string[] lines=remaining?app.autoItems.Where(x=>x.State==LineState.Waiting||x.State==LineState.Failed)
                .Select(x=>x.Query).ToArray():AutoLines(input.Text);
            if(lines.Length==0)return;
            var choose=new SaveFileDialog{Title="Save searches",Filter="Text files (*.txt)|*.txt",FileName=remaining?"Remaining.txt":"Side A list.txt"};
            if(choose.ShowDialog(this)!=true)return;
            try{File.WriteAllLines(choose.FileName,lines,new UTF8Encoding(false));}
            catch(Exception e){MessageBox.Show(this,e.Message,"Couldn’t save the list");}
        }
        async void Run(bool failedOnly){
            if(running||app.busy||app.importing)return;
            if(app.autoItems==null){
                var lines=AutoLines(input.Text);
                if(lines.Length==0)return;
                app.autoItems=lines.Select((x,i)=>new AutoItem(x,i+1)).ToList();
            }else if(failedOnly){
                foreach(var item in app.autoItems.Where(x=>x.State==LineState.Failed)){
                    item.Url="";item.PendingTags=null;item.Match=null;item.Set(LineState.Waiting,"Retrying");
                }
            }
            await app.RunAutoQueue(this);
        }
        void BindQueue(){
            entry.Visibility=Visibility.Collapsed;queue.Visibility=Visibility.Visible;
            rows.ItemsSource=app.autoItems;
            saved=app.autoItems.Count(x=>x.State==LineState.Saved);
            skipped=app.autoItems.Count(x=>x.State==LineState.Skipped);
            failed=app.autoItems.Count(x=>x.State==LineState.Failed);
            meter.Maximum=app.autoItems.Count;ShowTotals();
        }
        void ShowTotals(){
            meter.Value=Done;
            summary.Text=Done+" of "+app.autoItems.Count+" complete     ·     "+saved+" saved     ·     "+skipped+" skipped     ·     "+failed+" failed";
        }
        public void BeginRun(){
            running=true;BindQueue();
            closeList.Visibility=fresh.Visibility=saveLeft.Visibility=edit.Visibility=retry.Visibility=resume.Visibility=Visibility.Collapsed;
            cancelRun.Visibility=Visibility.Visible;cancelRun.IsEnabled=true;cancelRun.Focus();
            folder.IsEnabled=Directory.Exists(app.lib.Output);
        }
        public void BeginLine(AutoItem line){
            rows.ScrollIntoView(line);activity.ToolTip=null;
            activity.Text="Checking "+line.Number+" of "+app.autoItems.Count+"   ·   "+line.Query;
        }
        public void Transfer(AutoItem line,TransferProgress p){
            activity.Text="Item "+line.Number+"   ·   "+p.Caption;
            meter.Value=Done+Math.Max(0,Math.Min(1,p.Value/100));
        }
        public void EndLine(AutoItem line){
            if(line.State==LineState.Saved){saved++;folder.IsEnabled=true;}
            if(line.State==LineState.Failed)failed++;
            if(line.State==LineState.Skipped)skipped++;
            ShowTotals();
        }
        void Stop(){
            if(!running||!cancelRun.IsEnabled)return;
            cancelRun.IsEnabled=false;activity.Text="Stopping the current item…";
            app.stop.Cancel();
        }
        void ShowNext(){
            var next=app.autoItems.FirstOrDefault(x=>x.State==LineState.Waiting);
            if(next==null)return;
            rows.ScrollIntoView(next);
            activity.Text=app.lastSaveOk?"Saved on this PC   ·   Next up   "+next.Number+".  "+next.Query:
                "Couldn’t save progress. Choose Save remaining before you close Side A.";
            activity.ToolTip=activity.Text;
        }
        public void EndRun(){
            running=false;int left=app.autoItems.Count-Done;
            cancelRun.Visibility=Visibility.Collapsed;
            resume.Visibility=left>0?Visibility.Visible:Visibility.Collapsed;
            fresh.Visibility=left==0?Visibility.Visible:Visibility.Collapsed;
            closeList.Visibility=edit.Visibility=Visibility.Visible;
            retry.Visibility=left==0&&failed>0?Visibility.Visible:Visibility.Collapsed;
            saveLeft.Visibility=left>0||failed>0?Visibility.Visible:Visibility.Collapsed;
            folder.IsEnabled=Directory.Exists(app.lib.Output);
            activity.ToolTip=null;
            if(left>0)ShowNext();
            else activity.Text=failed>0?"Finished. Review the failed entries below or retry them.":saved==0?"Finished. All entries were skipped.":"Finished. Open the folder to see your MP3s.";
            app.Info("Auto list   ·   "+saved+" saved   ·   "+skipped+" skipped   ·   "+failed+" failed   ·   "+left+" waiting",failed>0);
            if(exitAfterStop)Close();
        }
    }
}
}
