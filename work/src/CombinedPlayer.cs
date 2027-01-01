using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SideA {
partial class MainView {
    internal const string DesktopId="com.taciousgames.sidea";
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    internal static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    static readonly HttpClient posterClient=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){
        Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=900000
    };
    readonly SemaphoreSlim posterLimit=new SemaphoreSlim(4,4);
    readonly Dictionary<string,Task<BitmapSource>> posters=new Dictionary<string,Task<BitmapSource>>();
    CancellationTokenSource posterJob;
    WebView2 combinedPlayer;
    Button combinedPlay;
    void StopPosters(){
        if(posterJob!=null){posterJob.Cancel();posterJob.Dispose();posterJob=null;}
        posters.Clear();
    }
    async Task<BitmapSource> ReadPoster(string id,CancellationToken ct){
        await posterLimit.WaitAsync(ct).ConfigureAwait(false);
        try{
            using(var response=await posterClient.GetAsync("https://i.ytimg.com/vi/"+id+"/mqdefault.jpg",ct).ConfigureAwait(false)){
                if(!response.IsSuccessStatusCode)return null;
                var data=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if(data.Length<50||data[0]!=255||data[1]!=216)return null;
                using(var buffer=new MemoryStream(data,false)){
                    var image=new BitmapImage();image.BeginInit();
                    image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=320;
                    image.StreamSource=buffer;image.EndInit();image.Freeze();return image;
                }
            }
        }finally{posterLimit.Release();}
    }
    async void GetPoster(string url,Image target){
        string canonical=Browse.Video(url);
        if(canonical==null||page!=4||lib.CombinedSource==4)return;
        if(posterJob==null)posterJob=new CancellationTokenSource();
        var active=posterJob;
        Task<BitmapSource> t;
        if(!posters.TryGetValue(canonical,out t)){
            var id=canonical.Substring(canonical.Length-11);
            var ct=active.Token;
            t=Task.Run(()=>ReadPoster(id,ct),ct);
            posters[canonical]=t;
        }
        try{
            var data=await t;
            if(active==posterJob&&page==4&&data!=null)target.Source=data;
        }catch(Exception){/* Native artwork stays visible if a thumbnail is unavailable. */}
    }
    BitmapSource landscape;
    void CombinedPoster(){
        combinedViewer.Children.Clear();combinedPlay=null;
        var backdrop=new System.Windows.Shapes.Rectangle{Fill=new LinearGradientBrush(Color.FromRgb(27,52,56),Color.FromRgb(15,31,39),58)};
        Put(combinedViewer,backdrop);
        if(comboPick==null){
            if(landscape==null){
                using(var file=typeof(MainView).Assembly.GetManifestResourceStream("Landscape")){
                    landscape=new PngBitmapDecoder(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                    landscape.Freeze();
                }
            }
            Put(combinedViewer,new Image{Source=landscape,Stretch=Stretch.UniformToFill});
            Put(combinedViewer,new Border{Background=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(120,3,9,14),90)});
            var msg=Put(combinedViewer,Txt("Video preview",13,White,true));msg.VerticalAlignment=VerticalAlignment.Bottom;msg.Margin=M(16,0,0,12);
            return;
        }
        Put(combinedViewer,new Artwork(-1,254){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Opacity=.65});
        var poster=Put(combinedViewer,new Image{Stretch=Stretch.UniformToFill});
        GetPoster(comboPick.Video,poster);
        var cover=Put(combinedViewer,new Border{Background=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(148,3,9,14),90)});
        cover.IsHitTestVisible=false;
        combinedPlay=Put(combinedViewer,Btn("",OpenCombinedPlayer,null,"bare","Preview selected video on YouTube"));
        combinedPlay.IsEnabled=!busy;
        combinedPlay.HorizontalAlignment=HorizontalAlignment.Center;combinedPlay.Padding=new Thickness(0);
        var icon=Glyph("\uE768",26);icon.Margin=M(3);
        combinedPlay.Content=Box(icon,"#F8FFFFFF","Transparent",32);
        ((Border)combinedPlay.Content).Height=60;((Border)combinedPlay.Content).Width=60;
        var lower=Put(combinedViewer,Row(-1,0));lower.VerticalAlignment=VerticalAlignment.Bottom;lower.Margin=M(16,0,16,12);
        Put(lower,Txt("YouTube   ·   Preview",12,White,true));
        if(comboPick.Seconds>0)Put(lower,Txt(Track.Duration(comboPick.Seconds),12,White,true),1);
    }
    void CloseCombinedPlayer(){
        if(combinedPlayer!=null){
            var old=combinedPlayer;combinedPlayer=null;
            combinedViewer.Children.Remove(old);old.Dispose();
        }
        if(page==4&&!closing&&comboPick!=null&&combinedTransfer)CombinedPoster();
    }
    async void OpenCombinedPlayer(){
        if(page!=4||combinedPlayer!=null||comboPick==null||busy)return;
        string url=Browse.Video(comboPick.Video);
        if(url==null)return;
        StopPreview();
        var requestId=url.Substring(url.Length-11);
        var embed="https://www.youtube.com/embed/"+requestId+"?autoplay=1&playsinline=1&rel=0";
        var origin="https://"+DesktopId;
        string hostPage=origin+"/preview/"+requestId;
        var current=new WebView2{CreationProperties=new CoreWebView2CreationProperties{
            UserDataFolder=Path.Combine(root,"WebView2"),IsInPrivateModeEnabled=true}};
        combinedPlayer=current;Put(combinedViewer,current);
        Info("Opening YouTube preview…");
        try{
            await current.EnsureCoreWebView2Async();
            if(combinedPlayer!=current||closing)return;
            var core=current.CoreWebView2;
            core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsStatusBarEnabled=false;current.AllowExternalDrop=false;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(s,e)=>e.Cancel=true;
            core.NewWindowRequested+=(s,e)=>{
                e.Handled=true;
                if(e.IsUserInitiated&&combinedPlayer==current)OpenSite(url);
            };
            core.NavigationStarting+=(s,e)=>{
                if(e.Uri!=hostPage){
                    e.Cancel=true;
                    if(e.IsUserInitiated&&combinedPlayer==current)OpenSite(url);
                }
            };
            core.NavigationCompleted+=(s,e)=>{
                if(combinedPlayer!=current||closing)return;
                if(e.IsSuccess)Info("YouTube preview   •   If playback is restricted, use the arrow next to Edit tags to open the video.");
                else if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)
                    Info("Preview unavailable. Open the selected video with the arrow next to Edit tags.",true);
            };
            // Serve an isolated, in-memory page with our app ID as its origin. The
            // embedded player receives the real referring page from WebView2.
            string html="<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"referrer\" content=\"strict-origin-when-cross-origin\">"+
                "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><style>body,iframe{border:0;margin:0;width:100%;height:100%;position:absolute;overflow:hidden;background:#111}</style></head>"+
                "<body><iframe title=\"YouTube preview\" allow=\"autoplay; encrypted-media; picture-in-picture; fullscreen\" allowfullscreen "+
                "referrerpolicy=\"strict-origin-when-cross-origin\" src=\""+embed.Replace("&","&amp;")+"&amp;origin="+Uri.EscapeDataString(origin)+"\"></iframe></body></html>";
            core.AddWebResourceRequestedFilter(origin+"/*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(s,e)=>{
                if(e.Request.Uri==hostPage){
                    var data=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(html));
                    e.Response=core.Environment.CreateWebResourceResponse(data,200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: strict-origin-when-cross-origin\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-src https://www.youtube.com");
                }else e.Response=core.Environment.CreateWebResourceResponse(null,404,"Not Found","");
            };
            core.Navigate(hostPage);
        }catch(Exception){
            if(current==combinedPlayer){
                CloseCombinedPlayer();CombinedPoster();
                Info("Preview unavailable. Open the selected video with the arrow next to Edit tags.",true);
            }
        }
    }
}
}
