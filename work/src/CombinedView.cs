using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path=System.IO.Path;

namespace SideA {
partial class MainView {
    TextBox combinedText;
    Button autoListButton,downloadFirst;
    Button combinedSearch,combinedSource,combinedOrder,combinedPaste,combinedDownload,combinedEdit,combinedOutside,combinedFolder;
    StackPanel combinedFilters,combinedRows;
    TextBlock combinedCount,combinedHidden,combinedName,combinedArtist,combinedPath;
    ScrollViewer combinedScroll;
    Grid combinedTop,combinedBody,combinedViewer,combinedSettings;
    Border combinedLeft;
    ProgressBar combinedMeter;
    Button[] combinedBits=new Button[4];
    bool combinedTransfer;
    static readonly string[] providers={"Auto","MusicBrainz","iTunes","YouTube titles","Offline"};
    static readonly string[] providerTips={
        "YouTube results with optional MusicBrainz and iTunes tag suggestions.",
        "YouTube results with MusicBrainz tag suggestions.",
        "YouTube results with iTunes tag suggestions.",
        "Get public video titles only. No catalog requests.",
        "Search cached video titles and library links. Preview and download require a connection."
    };
    static void SetComboLabel(Button button,string text,string icon){
        var g=Row(0,-1,0);
        Put(g,Glyph(icon,15)).Margin=M(0,0,9);
        Put(g,Txt(text,13,Ink,true),1);
        Put(g,Glyph("\uE70D",11),2).Margin=M(9);
        button.Content=g;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        System.Windows.Automation.AutomationProperties.SetName(button,text);
    }
    void CombinedMenu(bool source){
        var b=source?combinedSource:combinedOrder;
        var choices=source?providers:sorts;
        var menu=new ContextMenu{PlacementTarget=b,Placement=PlacementMode.Bottom,MinWidth=160};
        for(int i=0;i<choices.Length;i++){
            int n=i;
            var option=new MenuItem{Header=choices[i],IsCheckable=true,IsChecked=(source?lib.CombinedSource:lib.CombinedOrder)==i};
            if(source)option.ToolTip=providerTips[n];
            if(!source&&(n==1||n==2)&&comboList.Count>0&&!comboList.Any(r=>r.First!="")){
                option.IsEnabled=false;option.ToolTip="These results have no dates.";
                ToolTipService.SetShowOnDisabled(option,true);
            }
            option.Click+=delegate{
                if(source){
                    bool repeat=comboQuery==combinedText.Text.Trim()&&(comboQuery!=""||n==4);
                    lib.CombinedSource=n;Save();UpdateCombinedFilters();
                    if(repeat)SearchCombined();else{CancelCombined();Info(providerTips[n]);}
                }else{
                    lib.CombinedOrder=n;Save();UpdateCombinedFilters();ShowCombinedRows(true);
                }
            };
            menu.Items.Add(option);
        }
        menu.IsOpen=true;
    }
    UIElement MakeCombined(){
        if(lib.CombinedSource<0||lib.CombinedSource>=providers.Length)lib.CombinedSource=0;
        if(lib.CombinedOrder<0||lib.CombinedOrder>=sorts.Length)lib.CombinedOrder=0;
        var all=Col(45,50,-1);
        combinedTop=Put(all,Row(-1,0,0,0,0,0));
        Put(combinedTop,SearchBox(out combinedText,"Search by artist or song, or paste links"));
        combinedText.KeyDown+=(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;SearchCombined();}};
        DataObject.AddPastingHandler(combinedText,(s,e)=>{
            var pasted=e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if(pasted==null||AutoLines(pasted).Length<2)return;
            e.CancelCommand();
            Dispatcher.BeginInvoke(new Action(()=>OpenAutoList(pasted)));
        });
        combinedText.TextChanged+=delegate{
            if(settingQuery)return;
            if(page==4&&combinedText.Text.Trim()!=comboQuery){
                ResetCombined();
                Info("Press Enter to search or paste a single video link.");
            }
        };
        combinedPaste=Put(combinedTop,Btn("Paste link",PasteCombined,"\uE77F","border"),1);
        combinedSource=Put(combinedTop,Btn("",()=>CombinedMenu(true),null,"border"),2);
        combinedSource.Width=163;
        combinedSearch=Put(combinedTop,Btn("Search",()=>{if(comboJob!=null)CancelCombinedSearch();else SearchCombined();},null,"dark"),3);
        combinedSearch.Width=89;combinedSearch.FontSize=14;
        downloadFirst=Put(combinedTop,Btn("Download top",DownloadFirst,"\uE896","light","Save the first visible result as MP3, using your current filters and sort order"),4);
        autoListButton=Put(combinedTop,Btn("Auto list",()=>OpenAutoList(null),"\uE8FD","border","Paste or load a list of searches and save each first match   Ctrl+L"),5);
        foreach(var button in new[]{combinedPaste,combinedSource,combinedSearch,downloadFirst,autoListButton}){button.Height=42;button.Margin=M(10);}
        combinedFilters=Put(all,Stack(true),0,1);combinedFilters.VerticalAlignment=VerticalAlignment.Center;
        var studio=Put(all,Btn("",()=>{lib.StudioFirst=!lib.StudioFirst;Save();UpdateCombinedFilters();ShowCombinedRows(true);},null,"bare","Keep studio recordings above other versions"),0,1);
        studioToggle=studio;studio.HorizontalAlignment=HorizontalAlignment.Right;studio.Padding=M(4,4,0,4);
        combinedBody=Put(all,Row(-54,18,-46),0,2);
        var left=Col(47,1,-1);
        var head=Put(left,Row(0,0,-1,0));head.Margin=M(16,0,7);
        Put(head,Txt("Results",18,Ink,true));
        combinedCount=Txt("0",12,Muted,true);
        var count=Put(head,Box(combinedCount,"#EFEFEB","Transparent",8),1);count.Padding=M(8,3,8,3);count.Margin=M(9);count.VerticalAlignment=VerticalAlignment.Center;
        combinedHidden=Put(head,Txt("",12,Muted),2);combinedHidden.Margin=M(10);
        combinedOrder=Put(head,Btn("",()=>CombinedMenu(false),null,"bare","Sort the visible videos"),3);combinedOrder.Width=146;
        Put(left,new Border{Background=B(Line)},0,1);
        combinedRows=Stack();
        combinedScroll=Put(left,new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=combinedRows},0,2);
        combinedLeft=Put(combinedBody,Box(left));
        var right=Col(-1,206);
        combinedViewer=Put(right,new Grid{Background=B("#192B2D"),ClipToBounds=true});
        combinedViewer.SizeChanged+=delegate{
            double w=combinedViewer.ActualWidth,h=combinedViewer.ActualHeight;
            if(w>0&&h>0)combinedViewer.Clip=new RectangleGeometry(new Rect(0,0,w,h+12),11,11);
        };
        combinedSettings=Put(right,Col(-1,1,43,31,4,40),0,1);combinedSettings.Margin=M(16,3,16,13);
        var identity=Put(combinedSettings,Row(-1,0,0));
        var info=Put(identity,Stack());info.VerticalAlignment=VerticalAlignment.Center;info.Margin=M(0,0,6);
        combinedName=Put(info,Txt("",20,Ink,true));
        combinedArtist=Put(info,Txt("",13,Muted));combinedArtist.Margin=M(0,3);
        combinedOutside=Put(identity,Btn("",()=>{if(comboPick!=null)OpenSite(comboPick.Video);},"\uE8A7","bare","Open this video on YouTube"),1);
        combinedEdit=Put(identity,Btn("Edit tags",EditCombined,"\uE70F","border"),2);combinedEdit.Padding=M(9,6,9,6);
        Put(combinedSettings,new Border{Background=B(Line)},0,1);
        var quality=Put(combinedSettings,Stack(true),0,2);
        Put(quality,Txt("MP3 quality",13,Ink,true)).Width=92;
        for(int i=0;i<bits.Length;i++){
            int bit=bits[i];
            var b=combinedBits[i]=Put(quality,Btn(bit.ToString(),()=>{if(busy)return;lib.Bitrate=bit;Save();UpdateExport();SyncVideo();},null,"border",bit+" kbps MP3"));
            b.Padding=M(7,3,7,3);b.MinHeight=30;b.MinWidth=43;b.Margin=M(0,0,5);
        }
        Put(quality,Txt("kbps",12,Muted)).Margin=M(3);
        var dest=Put(combinedSettings,Row(92,0,-1,0),0,3);
        Put(dest,Txt("Save to",13,Ink,true));
        Put(dest,Btn("",()=>{try{Directory.CreateDirectory(lib.Output);OpenDirectory(lib.Output);}catch(Exception e){Info(e.Message,true);}},"\uE838","bare","Open output folder"),1).Padding=M(0,3,7,3);
        combinedPath=Put(dest,Txt("",13,Muted),2);
        combinedFolder=Put(dest,Btn("Change",()=>{if(busy)return;var path=PickFolder("Save downloaded MP3s to",lib.Output);if(path!=null){lib.Output=path;Save();UpdateExport();SyncVideo();}},null,"link"),3);
        combinedFolder.Padding=M(9,2,0,2);
        combinedMeter=Put(combinedSettings,new ProgressBar{Minimum=0,Maximum=100,Height=3,BorderThickness=new Thickness(0),Foreground=B(Hot),Background=B(Line)},0,4);
        combinedDownload=Put(combinedSettings,Btn("Download MP3",()=>{if(combinedTransfer)CancelDownload();else StartCombined();},"\uE896","hot","Download one video you have permission to save   Ctrl+Enter"),0,5);
        combinedDownload.Height=40;combinedDownload.FontSize=14;combinedDownload.Padding=M(8,2,8,2);
        combinedLabel=combinedDownload.Content;
        Put(combinedBody,Box(right),2);
        combinedBody.SizeChanged+=delegate{
            double h=combinedBody.ActualHeight;
            right.RowDefinitions[1].Height=new GridLength(h<400?164:h<450?188:212);
            combinedSettings.Margin=h<400?M(12,0,12,8):M(16,3,16,12);
            combinedSettings.RowDefinitions[2].Height=new GridLength(h<400?36:43);
            combinedSettings.RowDefinitions[3].Height=new GridLength(h<400?28:31);
            combinedName.FontSize=h<400?17:20;
            combinedArtist.FontSize=h<400?12:13;
            combinedArtist.Margin=M(0,h<400?1:3);
        };
        return all;
    }
    object combinedLabel;
    Button studioToggle;
    void UpdateCombinedFilters(){
        combinedFilters.Children.Clear();
        var funnel=Put(combinedFilters,Glyph("\uE71C",15));funnel.Foreground=B(Muted);funnel.Margin=M(1,0,7);
        Put(combinedFilters,Txt("Show",13,Muted,true)).Margin=M(0,0,12);
        foreach(var k in Track.Filters){
            var kind=k;bool yes=(lib.Hidden&kind)==0;
            var btn=Put(combinedFilters,Btn(Track.Label(k),()=>{
                lib.Hidden^=kind;
                foreach(var t in lib.Items)if(!t.Visible(lib.Hidden,""))t.Selected=false;
                Save();UpdateCombinedFilters();ShowCombinedRows(true);
            },yes?"\uE73E":"\uE710",yes?"light":"border",(yes?"Hide ":"Show ")+Track.Label(k)));
            btn.Margin=M(0,0,6);btn.Padding=M(9,4,9,4);btn.MinHeight=30;
        }
        if(lib.Hidden!=Kind.Other)Put(combinedFilters,Btn("Show all",()=>{lib.Hidden=Kind.Other;Save();UpdateCombinedFilters();ShowCombinedRows(true);},null,"link"));
        var sw=Stack(true);
        var knob=new Ellipse{Fill=B(White),Width=14,Height=14,HorizontalAlignment=lib.StudioFirst?HorizontalAlignment.Right:HorizontalAlignment.Left};
        var track=Put(sw,Box(knob,lib.StudioFirst?Hot:"#A0A59F","Transparent",11,3));track.Width=35;track.Height=20;
        Put(sw,Txt("Studio first",13,Ink,true)).Margin=M(9);
        studioToggle.Content=sw;
        System.Windows.Automation.AutomationProperties.SetName(studioToggle,"Studio first "+(lib.StudioFirst?"on":"off"));
        SetComboLabel(combinedSource,lib.CombinedSource==0?"Source   Auto":providers[lib.CombinedSource],"\uE774");
        combinedSource.ToolTip=providerTips[lib.CombinedSource];
        SetComboLabel(combinedOrder,sorts[lib.CombinedOrder],"\uE8CB");
    }
    void SyncCombined(){
        if(combinedDownload==null)return;
        bool ready=comboPick!=null;
        combinedPath.Text=lib.Output;combinedPath.ToolTip=lib.Output;
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\\";
        if(lib.Output.StartsWith(home,StringComparison.OrdinalIgnoreCase))combinedPath.Text=lib.Output.Substring(home.Length);
        for(int i=0;i<bits.Length;i++){
            bool on=lib.Bitrate==bits[i];var b=combinedBits[i];
            b.Background=B(on?Ink:White);b.Foreground=B(on?White:Ink);b.BorderBrush=B(on?Ink:Line);b.IsEnabled=!busy;
        }
        autoListButton.IsEnabled=downloadFirst.IsEnabled=!busy&&!importing;
        combinedEdit.IsEnabled=ready&&!busy&&!importing;
        combinedOutside.IsEnabled=ready&&!busy;
        combinedFolder.IsEnabled=!busy;
        if(combinedPlay!=null)combinedPlay.IsEnabled=!busy;
        combinedTop.IsEnabled=combinedLeft.IsEnabled=combinedFilters.IsEnabled=studioToggle.IsEnabled=!combinedTransfer;
        combinedMeter.Visibility=combinedTransfer?Visibility.Visible:Visibility.Collapsed;
        combinedDownload.IsEnabled=combinedTransfer||(!busy&&!importing&&ready);
        System.Windows.Automation.AutomationProperties.SetName(combinedDownload,combinedTransfer?"Cancel download":"Download MP3");
        if(!combinedTransfer){
            combinedDownload.Content=combinedLabel;
            combinedName.Text=ready?CombinedTags(comboPick).Title:"Select a video";
            combinedName.ToolTip=combinedName.Text;
            string sub="Preview a result before saving.";
            if(ready){
                var t=CombinedTags(comboPick);
                sub=String.Join("   ·   ",new[]{t.Artist!=""?t.Artist:comboPick.Channel,t.Album,t.Year,Track.Duration(comboPick.Seconds)}.Where(x=>!String.IsNullOrWhiteSpace(x)));
            }
            combinedArtist.Text=sub;combinedArtist.ToolTip=sub;
        }
    }
}
}
