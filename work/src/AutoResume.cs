using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace SideA {
partial class MainView {
    Button autoShortcut;

    // Pasted text may contain control characters that XML cannot represent.
    static readonly Regex invalidQueueText=new Regex(@"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]");
    static string QueueText(string value){return invalidQueueText.Replace(value??"","\uFFFD");}

    void RememberAutoList(){
        if(autoItems==null){
            lib.AutoList=String.IsNullOrWhiteSpace(autoDraft)?null:new SavedQueue{Draft=QueueText(autoDraft)};
            return;
        }
        var snapshot=new SavedQueue();
        foreach(var line in autoItems){
            bool pending=line.State==LineState.Saving||line.State==LineState.Searching;
            snapshot.Lines.Add(new SavedLine{
                Query=QueueText(line.Query),Url=line.Url,PendingTags=line.PendingTags,
                State=pending?"Waiting":line.Status,
                Detail=pending?"Interrupted. Resume to try again.":QueueText(line.Detail)
            });
        }
        lib.AutoList=snapshot;
    }
    void RestoreAutoList(){
        var snapshot=lib.AutoList;
        if(snapshot==null)return;
        if(snapshot.Lines==null||snapshot.Lines.Count==0){
            autoDraft=snapshot.Draft??"";return;
        }
        var items=new List<AutoItem>();
        foreach(var saved in snapshot.Lines){
            if(saved==null||String.IsNullOrWhiteSpace(saved.Query))continue;
            var line=new AutoItem(saved.Query,items.Count+1);
            line.Url=Browse.Video(saved.Url)??"";
            switch(saved.State){
                case "Saved":line.Set(LineState.Saved,saved.Detail);break;
                case "Skipped":line.Set(LineState.Skipped,saved.Detail);break;
                case "Failed":line.Set(LineState.Failed,saved.Detail);break;
                default:
                    if(line.Url!="")line.PendingTags=saved.PendingTags;
                    line.Set(LineState.Waiting,saved.Detail??"In queue");break;
            }
            items.Add(line);
        }
        if(items.Count==0)return;
        autoItems=items;
        autoDraft=String.Join(Environment.NewLine,items.Select(x=>x.Query));
    }
    void ReopenAutoList(){
        if(busy||importing||closing){Info("Wait for the current operation to finish.");return;}
        if(page!=4)ShowPage(4);
        OpenAutoList(null);
    }
    void UpdateAutoShortcut(){
        if(autoShortcut==null)return;
        int waiting=autoItems==null?0:autoItems.Count(x=>x.State==LineState.Waiting);
        int failed=autoItems==null?0:autoItems.Count(x=>x.State==LineState.Failed);
        bool draft=autoItems==null&&!String.IsNullOrWhiteSpace(autoDraft);
        autoShortcut.Visibility=waiting+failed>0||draft?Visibility.Visible:Visibility.Collapsed;
        string label="Auto list   ·   "+(waiting>0?waiting+" waiting":failed>0?failed+" failed":"Draft");
        autoShortcut.Content=label;AutomationProperties.SetName(autoShortcut,label);
    }
}
}
