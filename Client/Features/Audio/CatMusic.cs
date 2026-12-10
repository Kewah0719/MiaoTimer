using System;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Threading;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

sealed class CatMusic {
    public event Action<bool> PlaybackChanged;
    class Directory { public Channel[] channels {get;set;} }
    class Channel { public string title {get;set;} public string genre {get;set;} public Source[] playlists {get;set;} public string direct {get;set;} public override string ToString(){return string.IsNullOrEmpty(genre)?title:title+"  ·  "+genre;} }
    static readonly Channel[] DomesticChannels={
        new Channel{title="中国之声",genre="中央广播电视总台",direct="https://ngcdn001.cnr.cn/live/zgzs/index.m3u8"},
        new Channel{title="经济之声",genre="中央广播电视总台",direct="https://ngcdn002.cnr.cn/live/jjzs/index.m3u8"},
        new Channel{title="香港电台第一台",genre="综合",direct="https://stm.rthk.hk/radio1"},
        new Channel{title="香港电台第四台",genre="古典音乐",direct="https://stm.rthk.hk/radio4"},
        new Channel{title="香港电台第五台",genre="文化生活",direct="https://stm.rthk.hk/radio5"}
    };
    class Source { public string format {get;set;} public string url {get;set;} }
    readonly HttpClient http=new HttpClient(new WebRequestHandler { Proxy=System.Net.WebRequest.GetSystemWebProxy(),UseProxy=true,SslProtocols=System.Security.Authentication.SslProtocols.Tls12 }){Timeout=TimeSpan.FromSeconds(18)};
    readonly Window owner; Window window; ListBox stations; TextBlock status; Slider volume; Process player; DispatcherTimer deadline; int generation;
    public CatMusic(Window owner,ContextMenu menu){this.owner=owner;var entry=new MenuItem{Header="喵喵FM"};menu.Items.Add(entry);entry.Click+=delegate{Open();};new CatSongs(owner,menu,http);owner.Closed+=delegate{if(window!=null)window.Close();http.Dispose();};}
    void Open(){if(window!=null){if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();return;}
        using(var xml=typeof(CatMusic).Assembly.GetManifestResourceStream("MusicWindow.xaml"))window=(Window)System.Windows.Markup.XamlReader.Load(xml);
        window.FontFamily=owner.FontFamily;((System.Windows.Shapes.Rectangle)window.FindName("Mascot")).Fill=new VisualBrush((Visual)owner.FindName("Cat")){Stretch=Stretch.Uniform};
        ((FrameworkElement)window.FindName("Handle")).MouseLeftButtonDown+=delegate{window.DragMove();};((Button)window.FindName("Mini")).Click+=delegate{window.WindowState=WindowState.Minimized;};((Button)window.FindName("Dismiss")).Click+=delegate{window.Close();};
        stations=(ListBox)window.FindName("Stations");status=(TextBlock)window.FindName("Status");volume=(Slider)window.FindName("Volume");volume.ValueChanged+=delegate{if(player!=null)try{player.StandardInput.WriteLine(volume.Value.ToString(CultureInfo.InvariantCulture));}catch(System.IO.IOException){}catch(InvalidOperationException){}};
        var china=(Button)window.FindName("China");var world=(Button)window.FindName("World");var source=(TextBlock)window.FindName("SourceName");domestic=true;
        Action paint=delegate{china.Background=domestic?Brushes.Bisque:Brushes.FloralWhite;world.Background=domestic?Brushes.FloralWhite:Brushes.Bisque;source.Text=domestic?"国内直播  /  央广 · 地方电台 · 香港电台":"频道列表  /  SomaFM";};paint();
        china.Click+=async delegate{if(!domestic){domestic=true;paint();await Load();}};world.Click+=async delegate{if(domestic){domestic=false;paint();await Load();}};
        ((Button)window.FindName("Listen")).Click+=async delegate{await Play();};((Button)window.FindName("Stop")).Click+=delegate{Stop();status.Text="已停止";};((Button)window.FindName("Refresh")).Click+=async delegate{await Load();};
        window.Closed+=delegate{Stop();window=null;};window.Loaded+=async delegate{await Load();};window.Show();}
    void Stop(){generation++;ReleasePlayer();}
    void ReleasePlayer(){if(deadline!=null){deadline.Stop();deadline=null;}var old=player;player=null;if(old==null)return;if(PlaybackChanged!=null)PlaybackChanged(false);try{if(!old.HasExited)old.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}finally{old.Dispose();}}
    bool domestic;
    async Task Load(){Stop();int id=generation;stations.ItemsSource=null;status.Text="正在获取频道…";try{
        var channels=DomesticChannels;
        if(domestic){using(var reader=new System.IO.StreamReader(typeof(CatMusic).Assembly.GetManifestResourceStream("DomesticRadio.json")))channels=channels.Concat(new JavaScriptSerializer().Deserialize<Channel[]>(reader.ReadToEnd())).ToArray();}
        else{var raw=await http.GetStringAsync("https://api.somafm.com/channels.json");if(id!=generation)return;channels=new JavaScriptSerializer().Deserialize<Directory>(raw).channels.Where(c=>c.playlists!=null&&c.playlists.Any(p=>p.format=="mp3")).ToArray();}
        stations.ItemsSource=channels;stations.SelectedItem=channels.FirstOrDefault(c=>c.title=="Groove Salad")??channels.FirstOrDefault();status.Text=channels.Length>0?"已加载 "+channels.Length+" 个频道，选择后点击播放":"暂无可用频道";}catch(Exception ex){if(id==generation)status.Text="频道加载失败："+(ex is TaskCanceledException?"连接超时，请检查系统代理后刷新。":ex.GetBaseException().Message);}}
    async Task Play(){var ch=stations.SelectedItem as Channel;if(ch==null)return;Stop();int id=generation;status.Text="连接中 · "+ch.title;
        if(ch.direct!=null){Tune(new[]{ch.direct},0,id,ch.title);return;}
        try{string playlist=await http.GetStringAsync(ch.playlists.First(p=>p.format=="mp3").url);if(id!=generation)return;var targets=playlist.Split('\n').Where(l=>l.StartsWith("File",StringComparison.OrdinalIgnoreCase)&&l.Contains("=")).Select(l=>l.Substring(l.IndexOf('=')+1).Trim()).Where(v=>v.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||v.StartsWith("http://",StringComparison.OrdinalIgnoreCase)).ToArray();Tune(targets,0,id,ch.title);}catch(Exception){if(id==generation)status.Text="连接失败，请重试或选择其他频道。";}}
    void Tune(string[] streams,int index,int id,string title){
        if(id!=generation)return;if(index>=streams.Length){status.Text="频道暂时无法播放，请换台或重试。";return;}
        var next=new Process{StartInfo=new ProcessStartInfo(typeof(CatMusic).Assembly.Location,"--fm-player"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true},EnableRaisingEvents=true};player=next;
        Action retry=delegate{if(player!=next||id!=generation)return;ReleasePlayer();owner.Dispatcher.BeginInvoke(new Action(delegate{Tune(streams,index+1,id,title);}));};
        next.OutputDataReceived+=(s,e)=>{if(e.Data=="opened")owner.Dispatcher.BeginInvoke(new Action(delegate{if(player==next){deadline.Stop();status.Text="正在播放 · "+title;if(PlaybackChanged!=null)PlaybackChanged(true);}}));};
        next.Exited+=delegate{owner.Dispatcher.BeginInvoke(new Action(delegate{if(player!=next)return;if(next.ExitCode==0){Stop();status.Text="直播已结束";}else retry();}));};
        try{next.Start();next.BeginOutputReadLine();next.StandardInput.AutoFlush=true;next.StandardInput.WriteLine(new Uri(streams[index]).AbsoluteUri);next.StandardInput.WriteLine(volume.Value.ToString(CultureInfo.InvariantCulture));
            deadline=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};deadline.Tick+=delegate{retry();};deadline.Start();
        }catch(Exception){retry();}
    }
}
