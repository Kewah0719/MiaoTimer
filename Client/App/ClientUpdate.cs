using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

[assembly: AssemblyVersion("1.0.0.0")]

// The single-exe update channel is for releases using the bundled WebView2 dependency version.
sealed class ClientUpdate {
    const string Repo="Kewah0719/MiaoTimer",Exe="MiaoTimer.exe",Stage="MiaoTimer.update.exe";
    const int MaxBytes=32*1024*1024;
    class Asset {public string name {get;set;} public string digest {get;set;} public int size {get;set;}}
    class Release {public string tag_name {get;set;} public bool prerelease {get;set;} public bool draft {get;set;} public Asset[] assets {get;set;}}
    readonly Window owner;readonly MenuItem item=new MenuItem{Header="检查更新"};
    readonly HttpClient http=new HttpClient(new HttpClientHandler{UseProxy=true,Proxy=WebRequest.GetSystemWebProxy(),SslProtocols=System.Security.Authentication.SslProtocols.Tls12}){Timeout=TimeSpan.FromSeconds(60),MaxResponseContentBufferSize=MaxBytes};
    bool busy,closed;string skipped;
    static string CurrentPath {get{return Assembly.GetExecutingAssembly().Location;}}
    static string Hash(string path){using(var sha=SHA256.Create())using(var file=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();}
    static void Delete(string path){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
    public ClientUpdate(Window w,ContextMenu menu){owner=w;menu.Items.Add(item);http.DefaultRequestHeaders.UserAgent.ParseAdd("MiaoTimer/"+Assembly.GetExecutingAssembly().GetName().Version);item.Click+=async delegate{await Check(true);};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromHours(12)};timer.Tick+=async delegate{await Check(false);};owner.Loaded+=async delegate{timer.Start();await Check(false);};owner.Closed+=delegate{closed=true;timer.Stop();http.Dispose();};}
    async Task Check(bool manual){if(busy||closed)return;busy=true;item.IsEnabled=false;item.Header="正在检查更新…";string temp=null;
        try{Release release;using(var response=await http.GetAsync("https://api.github.com/repos/"+Repo+"/releases/latest")){
            if(response.StatusCode==HttpStatusCode.NotFound){if(manual&&!closed)MessageBox.Show(owner,"当前没有可用的公开正式版本。","检查更新");return;}response.EnsureSuccessStatusCode();release=new JavaScriptSerializer().Deserialize<Release>(await response.Content.ReadAsStringAsync());}
            if(closed)return;Version latest;var tag=release.tag_name??"";if(release.draft||release.prerelease||!Regex.IsMatch(tag,@"^v\d+\.\d+\.\d+$")||!Version.TryParse(tag.Substring(1)+".0",out latest))throw new InvalidDataException("发布版本号无效。");
            var current=Assembly.GetExecutingAssembly().GetName().Version;if(latest<=current){if(manual)MessageBox.Show(owner,"当前已是最新版本："+current.ToString(3),"检查更新");return;}if(!manual&&skipped==tag)return;
            var asset=(release.assets??new Asset[0]).SingleOrDefault(a=>a.name==Exe);if(asset==null||asset.size<=0||asset.size>MaxBytes||!Regex.IsMatch(asset.digest??"",@"^sha256:[0-9a-f]{64}$"))throw new InvalidDataException("此版本缺少可校验的客户端安装文件。");
            if(MessageBox.Show(owner,"发现新版 "+tag+"（当前 "+current.ToString(3)+"）。\n下载完成后将重启客户端，请先保存未发送内容。现在更新？","秒秒喵 · 在线更新",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes){skipped=tag;return;}
            item.Header="正在下载新版…";var dir=Path.GetDirectoryName(CurrentPath);if(!Path.GetFileName(CurrentPath).Equals(Exe,StringComparison.OrdinalIgnoreCase))throw new IOException("请从 MiaoTimer.exe 启动更新。");temp=Path.Combine(dir,".miao-"+Guid.NewGuid().ToString("N")+".tmp");
            var bytes=await http.GetByteArrayAsync("https://github.com/"+Repo+"/releases/download/"+tag+"/"+Exe);if(closed)return;if(bytes.Length!=asset.size)throw new InvalidDataException("下载不完整。");File.WriteAllBytes(temp,bytes);
            var digest=asset.digest.Substring(7);if(Hash(temp)!=digest)throw new InvalidDataException("更新文件校验失败。");var assembly=AssemblyName.GetAssemblyName(temp);if(assembly.Name!="MiaoTimer"||assembly.Version!=latest)throw new InvalidDataException("程序版本与发布标签不一致。");
            var staged=Path.Combine(dir,Stage);File.Copy(temp,staged,true);Process.Start(new ProcessStartInfo(staged,"--apply-update "+Process.GetCurrentProcess().Id+" "+digest){UseShellExecute=false,WorkingDirectory=dir});Application.Current.Shutdown();
        }catch(Exception ex){if(!closed&&(manual||temp!=null))MessageBox.Show(owner,"更新未完成："+ex.GetBaseException().Message,"检查更新");}finally{if(temp!=null)Delete(temp);busy=false;item.IsEnabled=true;item.Header="检查更新";}}
    public static int Apply(string[] args){int pid;if(args.Length!=3||!int.TryParse(args[1],out pid)||!Regex.IsMatch(args[2],@"^[0-9a-f]{64}$")||!Path.GetFileName(CurrentPath).Equals(Stage,StringComparison.OrdinalIgnoreCase))return 1;
        string dir=Path.GetDirectoryName(CurrentPath),target=Path.Combine(dir,Exe),backup=target+".previous",copy=Path.Combine(dir,".miao-"+Guid.NewGuid().ToString("N")+".tmp");bool replaced=false;
        try{try{using(var old=Process.GetProcessById(pid)){if(!old.HasExited&&!old.WaitForExit(15000))throw new IOException("旧客户端未退出。");}}catch(ArgumentException){}File.Copy(CurrentPath,copy);if(Hash(copy)!=args[2])throw new InvalidDataException("安装前校验失败。");File.Replace(copy,target,backup);replaced=true;Launch(target);return 0;}
        catch(Exception ex){try{if(replaced)File.Replace(backup,target,null);Launch(target);}catch(Exception){}MessageBox.Show("更新安装失败："+ex.Message,"秒秒喵");return 1;}finally{Delete(copy);}}
    static void Launch(string path){Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false});}
}
