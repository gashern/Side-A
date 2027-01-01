using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SideA {
// Child programs run from the application directory. Never pass a link to a shell.
internal static class ToolProcess {
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateJobObject(IntPtr attributes,string name);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool TerminateJobObject(IntPtr job,uint code);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetInformationJobObject(IntPtr job,int kind,IntPtr buffer,uint size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION for this x64 build. Closing the last
    // handle releases the whole tree, including the standalone launcher's child.
    static IntPtr CreateJob(){
        IntPtr h=CreateJobObject(IntPtr.Zero,null);
        if(h==IntPtr.Zero)throw new Win32Exception();
        byte[] data=new byte[144];
        Array.Copy(BitConverter.GetBytes(0x2000),0,data,16,4);
        IntPtr raw=Marshal.AllocHGlobal(data.Length);
        try{
            Marshal.Copy(data,0,raw,data.Length);
            if(!SetInformationJobObject(h,9,raw,(uint)data.Length)){
                var err=new Win32Exception();CloseHandle(h);throw err;
            }
            return h;
        }finally{Marshal.FreeHGlobal(raw);}
    }
    internal static readonly string Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Tools");
    internal static string Quote(string value){
        var s=new StringBuilder("\""); int n=0;
        foreach(char c in value){
            if(c=='\\'){n++;continue;}
            if(c=='"')s.Append('\\',n*2+1);else s.Append('\\',n);
            s.Append(c);n=0;
        }
        return s.Append('\\',n*2).Append('"').ToString();
    }
    internal static void Check(){
        foreach(var tool in new[]{"yt-dlp.exe","ffmpeg.exe","ffprobe.exe"})
            if(!File.Exists(Path.Combine(Folder,tool)))throw new IOException("Missing "+tool+". Extract the complete Windows ZIP and keep Tools beside Side A.exe.");
    }
    static async Task Read(TextReader reader,Action<string> output,StringBuilder errors){
        string line;
        while((line=await reader.ReadLineAsync().ConfigureAwait(false))!=null){
            if(output!=null)output(line);
            if(errors!=null){
                if(errors.Length>6000)errors.Remove(0,errors.Length-3500);
                errors.AppendLine(line.Length<1024?line:line.Substring(0,1024));
            }
        }
    }
    // Called on a worker thread. Both streams must always drain concurrently.
    internal static void Run(string tool,string workingDirectory,string[] args,CancellationToken token,Action<string> output){
        token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo {
            WorkingDirectory=workingDirectory, FileName=Path.Combine(Folder,tool+".exe"),
            Arguments=String.Join(" ",args.Select(Quote)),
            UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        info.EnvironmentVariables.Remove("FFREPORT");
        info.EnvironmentVariables.Remove("PYTHONPATH");
        info.EnvironmentVariables.Remove("PYTHONHOME");
        info.EnvironmentVariables.Remove("NODE_OPTIONS");
        info.EnvironmentVariables["PYTHONUTF8"]="1";
        var errors=new StringBuilder();
        var job=CreateJob();
        try{
            using(var child=new Process{StartInfo=info}){
                if(!child.Start())throw new IOException("Could not launch "+tool+".");
                if(!AssignProcessToJobObject(job,child.Handle)){
                    if(!child.HasExited){
                        var failure=new Win32Exception();
                        try{child.Kill();}catch(InvalidOperationException){}
                        throw failure;
                    }
                }
                child.StandardInput.Close();
                var stdout=Read(child.StandardOutput,output,null);
                var stderr=Read(child.StandardError,tool=="yt-dlp"?output:null,errors);
                using(token.Register(()=>TerminateJobObject(job,1))){
                    child.WaitForExit();
                    Task.WhenAll(stdout,stderr).GetAwaiter().GetResult();
                }
                token.ThrowIfCancellationRequested();
                if(child.ExitCode!=0)throw new IOException(Failure(tool,errors.ToString()));
            }
        }finally{CloseHandle(job);}
    }
    internal static string Failure(string tool,string raw){
        string msg=raw.ToLowerInvariant();
        if(msg.Contains("no space")||msg.Contains("disk full"))return "The destination drive is full. Choose a different folder.";
        if(msg.Contains("permission denied")||msg.Contains("access is denied"))return "Cannot write to the output folder. Choose a different folder.";
        if(tool=="ffprobe")return "FFprobe could not verify the finished MP3. No file was saved.";
        if(tool=="ffmpeg")return "FFmpeg couldn't read a usable audio track. Check the source or try your original export.";
        if(msg.Contains("private video")||msg.Contains("members-only")||msg.Contains("sign in")||msg.Contains("confirm your age")||msg.Contains("login required")||msg.Contains("restricted")||msg.Contains("drm")||msg.Contains("premium-only")||msg.Contains("not available in your country"))
            return "YouTube requires access or sign-in. Use your original file or an authorized Studio export.";
        if(msg.Contains("403")||msg.Contains("429")||msg.Contains("too many requests"))
            return "YouTube declined this download. Try an authorized export from Studio.";
        if(msg.Contains("unavailable")||msg.Contains("removed")||msg.Contains("404"))return "This video is unavailable. Check the link or use the original file.";
        if(msg.Contains("format")||msg.Contains("no video")||msg.Contains("no audio"))
            return "No accessible audio format was available. You can import an authorized export instead.";
        if(msg.Contains("timed out")||msg.Contains("network")||msg.Contains("connection")||msg.Contains("resolve")||msg.Contains("certificate"))
            return "Connection failed. Check your network and retry.";
        return "yt-dlp couldn't retrieve this video. Check the URL and availability or import an authorized file.";
    }
}
}
