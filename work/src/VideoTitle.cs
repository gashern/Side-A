using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SideA {
partial class MainView {
    CancellationTokenSource titleRequest;
    static readonly HttpClient Titles=CreateTitleClient();
    static HttpClient CreateTitleClient(){
        var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false});
        client.Timeout=TimeSpan.FromSeconds(6);client.MaxResponseContentBufferSize=65536;
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent","SideA/"+typeof(Library).Assembly.GetName().Version.ToString(3));
        return client;
    }
    void CancelTitle(){
        if(titleRequest==null)return;
        var old=titleRequest;titleRequest=null;old.Cancel();
    }
    void SetSearchFields(string title,string artist){
        string q=Regex.Replace(title??"", @"(?i)\s*[\[(](?:official\s+)?(?:music\s+)?(?:video|audio|lyrics?|lyric video|HD|4K|visualizer)(?:\s+HD)?[\])]","").Trim();
        var pair=new Regex(@"\s+[-–—]\s+").Split(q,2);
        if(pair.Length==2&&!Regex.IsMatch(pair[1],@"(?i)^(live|cover|remix|acoustic|instrumental|official|remaster(ed)?|album version|radio edit)\b")){
            artist=pair[0];q=pair[1];
        }
        if(q.Contains("://")||q.Contains("youtu.be/"))q="";
        song.Text=q;performer.Text=Regex.Replace(artist??"",@"(?i)\s*(?:-\s*Topic|VEVO)$","").Trim();
    }
    // This optional lookup uses the public title only. Ignore embed HTML and artwork.
    async void ReadVideoTitle(string link){
        var url=Browse.Video(link);
        if(url==null)return;
        var job=titleRequest=new CancellationTokenSource();
        CatalogStatus("Looking up the YouTube title… You can type instead.");
        try{
            using(var response=await Titles.GetAsync("https://www.youtube.com/oembed?format=json&url="+Uri.EscapeDataString(url),job.Token)){
                response.EnsureSuccessStatusCode();
                var json=await response.Content.ReadAsStringAsync();
                if(job!=titleRequest||page!=3||closing||tagVideo!=url)return;
                var obj=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=10}.Deserialize<Dictionary<string,object>>(json);
                string text=MusicBrainz.Text(obj,"title");
                string channel=MusicBrainz.Text(obj,"author_name");
                if(text.Length==0)throw new FormatException();
                catalog.RememberTitle(url,text,channel);
                titleRequest=null;
                SetSearchFields(text,Regex.IsMatch(channel,@"(?i)(?:-\s*Topic|VEVO)$")?channel:"");
                CatalogStatus("Review the video title and artist, then choose Find recordings.");
            }
        }catch(Exception){
            if(job==titleRequest&&!closing)CatalogStatus("No title available. Enter a recording title or artist.");
        }finally{
            if(job==titleRequest)titleRequest=null;
            job.Dispose();
        }
    }
}
}
