using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using Microsoft.Win32;

sealed class CatNews {
    readonly HttpClient http=new HttpClient(new WebRequestHandler{Proxy=System.Net.WebRequest.GetSystemWebProxy(),SslProtocols=System.Security.Authentication.SslProtocols.Tls12}){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=1024*1024};
    readonly DispatcherTimer rotate=new DispatcherTimer{Interval=TimeSpan.FromSeconds(10)}, update=new DispatcherTimer{Interval=TimeSpan.FromMinutes(5)};
    readonly Border card; readonly TextBlock title; List<string> headlines=new List<string>();int index;bool loaded,stale; CancellationTokenSource request;
    public bool Enabled{get;private set;}
    public CatNews(Window w,Canvas scene,string key){
        Enabled=!object.Equals(Registry.GetValue(key,"NewsEnabled",1),0);
        title=new TextBlock{FontSize=12,LineHeight=14,MaxHeight=56,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Brushes.SaddleBrown};
        card=new Border{Child=title,Width=101+scene.Margin.Left,MinHeight=64,Padding=new Thickness(8,5,8,5),CornerRadius=new CornerRadius(10),BorderBrush=Brushes.Sienna,BorderThickness=new Thickness(1),Background=Brushes.FloralWhite};card.SetResourceReference(UIElement.OpacityProperty,"DesktopBubbleOpacity");Canvas.SetLeft(card,3-scene.Margin.Left);Canvas.SetTop(card,103);scene.Children.Add(card);
        rotate.Tick+=delegate{if(headlines.Count>0){index=(index+1)%headlines.Count;Display();}};update.Tick+=async delegate{await Refresh();};w.Loaded+=delegate{loaded=true;Apply(Enabled);};w.Closed+=delegate{loaded=false;Apply(false);http.Dispose();};
    }
    void Display(){title.Text=headlines.Count>0?headlines[index]:stale?"新闻暂不可用":"获取新闻中…";}
    public void Apply(bool enabled){Enabled=enabled;card.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;if(!enabled||!loaded){rotate.Stop();update.Stop();if(request!=null){request.Cancel();request=null;}return;}if(update.IsEnabled)return;Display();rotate.Start();update.Start();StartRefresh();}
    async void StartRefresh(){await Refresh();}
    async Task Refresh(){if(request!=null)return;var current=request=new CancellationTokenSource();try{using(var r=await http.GetAsync("https://www.chinanews.com.cn/rss/scroll-news.xml",current.Token)){r.EnsureSuccessStatusCode();var bytes=await r.Content.ReadAsByteArrayAsync();if(current.IsCancellationRequested)return;var doc=new XmlDocument{XmlResolver=null};using(var xml=XmlReader.Create(new MemoryStream(bytes),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))doc.Load(xml);
            var fresh=new List<string>();foreach(XmlNode node in doc.SelectNodes("/rss/channel/item/title")){var text=node.InnerText.Trim();if(text.Length>0&&!fresh.Contains(text))fresh.Add(text);if(fresh.Count==10)break;}if(fresh.Count==0)throw new FormatException();int keep=headlines.Count==0?-1:fresh.IndexOf(headlines[index]);headlines=fresh;index=Math.Max(0,keep);stale=false;Display();}}
        catch(Exception){if(!current.IsCancellationRequested){stale=true;Display();}}finally{if(request==current)request=null;current.Dispose();}}
}
