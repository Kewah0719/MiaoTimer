using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

sealed class CatMusic {
    class Directory { public Channel[] channels {get;set;} }
    class Channel { public string title {get;set;} public string genre {get;set;} public Source[] playlists {get;set;} public string direct {get;set;} public override string ToString(){return string.IsNullOrEmpty(genre)?title:title+"  ·  "+genre;} }
    class RadioStation {public string name {get;set;} public string url_resolved {get;set;}}
    class Source { public string format {get;set;} public string url {get;set;} }
    readonly HttpClient http=new HttpClient(new WebRequestHandler { Proxy=System.Net.WebRequest.GetSystemWebProxy(),UseProxy=true,SslProtocols=System.Security.Authentication.SslProtocols.Tls12 }){Timeout=TimeSpan.FromSeconds(18)};
    readonly Window owner; Window window; ListBox stations; TextBlock status; Slider volume; MediaPlayer player; int generation;
    public CatMusic(Window owner,ContextMenu menu){this.owner=owner;var entry=new MenuItem{Header="喵喵FM"};menu.Items.Add(entry);entry.Click+=delegate{Open();};new CatSongs(owner,menu,http);owner.Closed+=delegate{if(window!=null)window.Close();http.Dispose();};}
    void Open(){if(window!=null){if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();return;}
        using(var xml=typeof(CatMusic).Assembly.GetManifestResourceStream("MusicWindow.xaml"))window=(Window)System.Windows.Markup.XamlReader.Load(xml);
        window.FontFamily=owner.FontFamily;((System.Windows.Shapes.Rectangle)window.FindName("Mascot")).Fill=new VisualBrush((Visual)owner.FindName("Cat")){Stretch=Stretch.Uniform};
        ((FrameworkElement)window.FindName("Handle")).MouseLeftButtonDown+=delegate{window.DragMove();};((Button)window.FindName("Mini")).Click+=delegate{window.WindowState=WindowState.Minimized;};((Button)window.FindName("Dismiss")).Click+=delegate{window.Close();};
        stations=(ListBox)window.FindName("Stations");status=(TextBlock)window.FindName("Status");volume=(Slider)window.FindName("Volume");volume.ValueChanged+=delegate{if(player!=null)player.Volume=volume.Value;};
        var china=(Button)window.FindName("China");var world=(Button)window.FindName("World");var source=(TextBlock)window.FindName("SourceName");domestic=true;
        Action paint=delegate{china.Background=domestic?Brushes.Bisque:Brushes.FloralWhite;world.Background=domestic?Brushes.FloralWhite:Brushes.Bisque;source.Text=domestic?"频道列表  /  Radio Browser":"频道列表  /  SomaFM";};paint();
        china.Click+=async delegate{if(!domestic){domestic=true;paint();await Load();}};world.Click+=async delegate{if(domestic){domestic=false;paint();await Load();}};
        ((Button)window.FindName("Listen")).Click+=async delegate{await Play();};((Button)window.FindName("Stop")).Click+=delegate{Stop();status.Text="已停止";};((Button)window.FindName("Refresh")).Click+=async delegate{await Load();};
        window.Closed+=delegate{Stop();window=null;};window.Loaded+=async delegate{await Load();};window.Show();}
    void Stop(){generation++;if(player!=null){var old=player;player=null;old.Close();}}
    bool domestic;
    async Task Load(){Stop();int id=generation;bool cn=domestic;stations.ItemsSource=null;status.Text="正在获取频道…";try{var raw=await http.GetStringAsync(cn?"https://de1.api.radio-browser.info/json/stations/search?countrycode=CN&codec=MP3&hidebroken=true&order=votes&reverse=true&limit=50":"https://api.somafm.com/channels.json");if(id!=generation)return;var json=new JavaScriptSerializer();var channels=cn?json.Deserialize<RadioStation[]>(raw).Where(r=>!string.IsNullOrWhiteSpace(r.name)&&ValidStream(r.url_resolved)).GroupBy(r=>r.url_resolved).Select(g=>new Channel{title=g.First().name.Trim(),direct=g.Key}).ToArray():json.Deserialize<Directory>(raw).channels.Where(c=>c.playlists!=null&&c.playlists.Any(p=>p.format=="mp3")).ToArray();stations.ItemsSource=channels;stations.SelectedItem=channels.FirstOrDefault(c=>c.title=="Groove Salad")??channels.FirstOrDefault();status.Text=channels.Length>0?"已加载 "+channels.Length+" 个频道，选择后点击播放":"暂无可用频道";}catch(Exception ex){if(id==generation)status.Text="频道加载失败："+(ex is TaskCanceledException?"连接超时，请检查系统代理后刷新。":ex.GetBaseException().Message);}}
    static bool ValidStream(string s){Uri u;return Uri.TryCreate(s,UriKind.Absolute,out u)&&(u.Scheme=="http"||u.Scheme=="https");}
    async Task Play(){var ch=stations.SelectedItem as Channel;if(ch==null)return;Stop();int id=generation;status.Text="连接中 · "+ch.title;
        if(ch.direct!=null){Tune(new[]{ch.direct},0,id,ch.title);return;}
        try{string playlist=await http.GetStringAsync(ch.playlists.First(p=>p.format=="mp3").url);if(id!=generation)return;var targets=playlist.Split('\n').Where(l=>l.StartsWith("File",StringComparison.OrdinalIgnoreCase)&&l.Contains("=")).Select(l=>l.Substring(l.IndexOf('=')+1).Trim()).Where(v=>v.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||v.StartsWith("http://",StringComparison.OrdinalIgnoreCase)).ToArray();Tune(targets,0,id,ch.title);}catch(Exception){if(id==generation)status.Text="连接失败，请重试或选择其他频道。";}}
    void Tune(string[] streams,int index,int id,string title){if(id!=generation)return;if(index>=streams.Length){status.Text="频道暂时无法播放，请换台或重试。";return;}var next=new MediaPlayer();player=next;next.Volume=volume.Value;
        next.MediaOpened+=delegate{if(player==next)status.Text="正在播放 · "+title;};next.MediaFailed+=delegate{if(player!=next)return;player=null;next.Close();Tune(streams,index+1,id,title);};next.MediaEnded+=delegate{if(player==next){Stop();status.Text="直播已结束";}};next.Open(new Uri(streams[index]));next.Play();}
}

sealed class CatSongs {
    class Audio {public string download_url {get;set;}}
    static Song[] ReadStreetPage(string html){
        const string pattern=@"<h4\b[^>]*>\s*<a\b[^>]*href=""(?<path>/[^""/?#]+/songs/\d+/)""[^>]*>(?<title>.*?)</a>\s*</h4>\s*<h5\b[^>]*>\s*<a\b[^>]*>(?<artist>.*?)</a>";
        var matches=System.Text.RegularExpressions.Regex.Matches(html,pattern,System.Text.RegularExpressions.RegexOptions.Singleline,TimeSpan.FromSeconds(2));
        return matches.Cast<System.Text.RegularExpressions.Match>().Select(m=>new Song{page="https://www.streetvoice.cn"+m.Groups["path"].Value,upload_name=Plain(m.Groups["title"].Value),user_real_name=Plain(m.Groups["artist"].Value)}).Where(s=>s.upload_name.Length>0).GroupBy(s=>s.page).Select(g=>g.First()).Take(10).ToArray();}
    static string Plain(string text){return System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(text,"<[^>]+>",""),@"\s+"," ").Trim();}
    bool domesticSongs;
    Microsoft.Web.WebView2.Wpf.WebView2 embedded;
    async void OpenEmbedded(Song song){
        Stop();var host=Find<ContentControl>("EmbeddedPlayer");var status=Find<TextBlock>("Status");var view=new Microsoft.Web.WebView2.Wpf.WebView2();embedded=view;bool direct=song.page==null;
        try{view.CreationProperties=new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties{UserDataFolder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MiaoTimer","WebPlayer")};host.Height=direct?66:160;host.Content=view;host.Visibility=Visibility.Visible;status.Text="正在加载播放器 · "+song;
            await view.EnsureCoreWebView2Async();if(embedded!=view)return;
            view.CoreWebView2.NewWindowRequested+=(s,e)=>{e.Handled=true;};view.NavigationCompleted+=(s,e)=>{if(embedded==view && (!direct || !e.IsSuccess))status.Text=e.IsSuccess?"点击下方播放器内的 ▶ 收听 · "+song:"播放器加载失败，请检查网络后重试。";};
            if(direct){
                view.CoreWebView2.WebMessageReceived+=(s,e)=>{if(embedded!=view)return;switch(e.TryGetWebMessageAsString()){
                    case "playing":status.Text="正在播放 · "+song+"\n授权："+song.license_name;break;
                    case "ended":status.Text="播放完毕";break;
                    case "error":status.Text="音源加载失败，请检查网络或换一首重试。";break;
                    case "paused":status.Text="已暂停 · "+song;break;
                    case "manual":status.Text="点击下方 ▶ 收听 · "+song;break;}};
                var src=System.Net.WebUtility.HtmlEncode(song.Stream.AbsoluteUri);var vol=Find<Slider>("Volume").Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                view.NavigateToString("<!doctype html><meta charset=utf-8><body style='margin:5px;background:#fffaef'><audio controls data-source=\""+src+"\" style='width:100%'></audio>"+
                    "<script>const a=document.querySelector('audio'),msg=x=>chrome.webview.postMessage(x);"+
                    "for(const [evt,text] of [['playing','playing'],['ended','ended'],['error','error'],['pause','paused']])a.addEventListener(evt,()=>msg(text));"+
                    "chrome.webview.addEventListener('message',e=>{if(typeof e.data==='number')a.volume=e.data});a.volume="+vol+";a.src=a.dataset.source;"+
                    "a.play().catch(e=>{if(e.name==='NotAllowedError')msg('manual');else if(e.name!=='AbortError')msg('error')});</script>");return;}
            var id=new Uri(song.page).Segments.Last().TrimEnd('/');view.Source=new Uri("https://www.streetvoice.cn/music/embed/?s=s&id="+id);
        }catch(Exception ex){if(embedded==view){Stop();status.Text="内置播放器无法启动，请确认已安装 Edge WebView2 运行时。";status.ToolTip=ex.GetBaseException().Message;}}}
    class Song {
        public string upload_name {get;set;} public string user_real_name {get;set;} public string license_name {get;set;}
        public Audio[] files {get;set;} public Uri Stream {get;set;} public string page;
        public override string ToString(){return System.Net.WebUtility.HtmlDecode(upload_name+" · "+user_real_name);}
    }
    readonly Window owner; readonly HttpClient http; Window win; int searchId;
    Song[] results=new Song[0];int pageIndex;
    void SetResults(Song[] items){results=items;DisplayPage(0);}
    void DisplayPage(int index){int pages=(results.Length+9)/10;pageIndex=Math.Max(0,Math.Min(index,pages-1));var list=Find<ListBox>("Stations");list.ItemsSource=results.Skip(pageIndex*10).Take(10).ToArray();list.SelectedIndex=list.Items.Count>0?0:-1;if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);Find<TextBlock>("PageLabel").Text=pages==0?"暂无结果":(pageIndex+1)+" / "+pages+" 页";Find<Button>("PrevPage").IsEnabled=pageIndex>0;Find<Button>("NextPage").IsEnabled=pageIndex+1<pages;}
    T Find<T>(string name) where T:FrameworkElement{return (T)win.FindName(name);}
    public CatSongs(Window owner,ContextMenu menu,HttpClient http){this.owner=owner;this.http=http;var item=new MenuItem{Header="喵喵音乐"};menu.Items.Add(item);item.Click+=delegate{Open();};owner.Closed+=delegate{if(win!=null)win.Close();};}
    void Open(){if(win!=null){win.WindowState=WindowState.Normal;win.Activate();return;}
        using(var xml=typeof(CatSongs).Assembly.GetManifestResourceStream("MusicWindow.xaml"))win=(Window)System.Windows.Markup.XamlReader.Load(xml);
        Find<Grid>("PlayerSlot").Visibility=Visibility.Visible;
        Find<StackPanel>("Pager").Visibility=Visibility.Visible;Find<Button>("PrevPage").Click+=delegate{DisplayPage(pageIndex-1);};Find<Button>("NextPage").Click+=delegate{DisplayPage(pageIndex+1);};
        // Reserve two lines for playback status and attribution so starting a song doesn't move the controls.
        Find<TextBlock>("Status").Height=40;Find<TextBlock>("Status").TextTrimming=TextTrimming.CharacterEllipsis;
        win.AllowsTransparency=false;win.Background=Brushes.FloralWhite;win.Title=Find<TextBlock>("Heading").Text="喵喵音乐";win.FontFamily=owner.FontFamily;Find<System.Windows.Shapes.Rectangle>("Mascot").Fill=new VisualBrush((Visual)owner.FindName("Cat")){Stretch=Stretch.Uniform};
        // Clip the native window too: WebView2 needs an opaque host, but its corners need not be rectangular.
        System.Windows.Shell.WindowChrome.SetWindowChrome(win,new System.Windows.Shell.WindowChrome{CornerRadius=((Border)win.Content).CornerRadius,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(0),CaptionHeight=0,UseAeroCaptionButtons=false});
        Find<Button>("Dismiss").ToolTip="关闭音乐";Find<Button>("Dismiss").Click+=delegate{win.Close();};Find<Button>("Mini").Click+=delegate{win.WindowState=WindowState.Minimized;};Find<FrameworkElement>("Handle").MouseLeftButtonDown+=delegate{win.DragMove();};
        Find<Button>("Refresh").Visibility=Visibility.Collapsed;Find<FrameworkElement>("SearchBar").Visibility=Visibility.Visible;Find<Button>("China").Content="街声 StreetVoice";Find<Button>("World").Content="ccMixter";Action<bool> select=cn=>{searchId++;domesticSongs=cn;Stop();SetResults(new Song[0]);Find<Button>("China").Background=cn?Brushes.Bisque:Brushes.FloralWhite;Find<Button>("World").Background=cn?Brushes.FloralWhite:Brushes.Bisque;Find<Button>("Listen").Content="播放";Find<Button>("Stop").IsEnabled=true;Find<Slider>("Volume").IsEnabled=!cn;Find<TextBlock>("SourceName").Text=(cn?"街声 StreetVoice · 官方歌曲页":"ccMixter · 开放授权音乐")+" · 最多 50 首";Find<TextBlock>("Status").Text="输入歌曲关键词，按回车搜索。";};select(true);Find<Button>("China").Click+=delegate{select(true);};Find<Button>("World").Click+=delegate{select(false);};
        var q=Find<TextBox>("Query");Find<Button>("SearchButton").Click+=async delegate{await Search(q.Text);};q.KeyDown+=async (s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;await Search(q.Text);}};
        Find<Button>("Listen").Click+=delegate{Play();};Find<ListBox>("Stations").MouseDoubleClick+=delegate{Play();};Find<Button>("Stop").Click+=delegate{Stop();Find<TextBlock>("Status").Text="已停止";};Find<Slider>("Volume").ValueChanged+=(s,e)=>{if(!domesticSongs && embedded!=null && embedded.CoreWebView2!=null)embedded.CoreWebView2.PostWebMessageAsJson(e.NewValue.ToString(System.Globalization.CultureInfo.InvariantCulture));};win.Closed+=delegate{searchId++;Stop();win=null;};win.Show();q.Focus();}
    async Task Search(string term){int id=++searchId;var status=Find<TextBlock>("Status");term=term.Trim();SetResults(new Song[0]);if(term.Length==0){status.Text="请先输入关键词。";return;}status.Text="正在搜索…";
        try{var url=(domesticSongs?"https://www.streetvoice.cn/search/?type=song&q=":"https://ccmixter.org/api/query?f=json&limit=50&tags=remix&search=")+Uri.EscapeDataString(term);var raw=await http.GetStringAsync(url);if(id!=searchId)return;
            if(domesticSongs){var found=new System.Collections.Generic.List<Song>();var seen=new System.Collections.Generic.HashSet<string>();for(int page=1;page<=5;page++){var batch=ReadStreetPage(raw);found.AddRange(batch.Where(s=>seen.Add(s.page)));if(page==5||batch.Length==0||!raw.Contains("page="+(page+1)))break;raw=await http.GetStringAsync(url+"&page="+(page+1));if(id!=searchId)return;}SetResults(found.Take(50).ToArray());status.Text=results.Length==0?"没有找到歌曲，试试其他关键词。":"找到 "+results.Length+" 首，双击播放。";return;}
            var songs=new JavaScriptSerializer().Deserialize<Song[]>(raw)??new Song[0];foreach(var song in songs){foreach(var file in song.files??new Audio[0]){Uri u;if(Uri.TryCreate(file.download_url,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.AbsolutePath.EndsWith(".mp3",StringComparison.OrdinalIgnoreCase)){song.Stream=u;break;}}}
            SetResults(songs.Where(s=>s.Stream!=null).Take(50).ToArray());status.Text=results.Length==0?"没有找到可播放作品，试试其他关键词。":"找到 "+results.Length+" 首，双击播放。";
        }catch(Exception ex){if(id==searchId)status.Text="搜索失败，请检查网络后重试："+ex.GetBaseException().Message;}}
    void Stop(){if(embedded!=null){var v=embedded;embedded=null;var h=Find<ContentControl>("EmbeddedPlayer");h.Content=null;h.Visibility=Visibility.Collapsed;v.Dispose();}}
    void Play(){var song=Find<ListBox>("Stations").SelectedItem as Song;if(song!=null)OpenEmbedded(song);}
}
