using System;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

sealed class CatWeather {
    class Observation { public string degree {get;set;} public string weather {get;set;} public string update_time {get;set;} }
    class Data { public Observation observe {get;set;} }
    class Reply { public int status {get;set;} public Data data {get;set;} }
    class Location {public string pro {get;set;} public string city {get;set;}}
    public bool AutoCity {get;private set;}
    string detectedProvince,detectedCity,displayCity; DateTime locatedAt;
    readonly HttpClient http=new HttpClient(new WebRequestHandler{Proxy=System.Net.WebRequest.GetSystemWebProxy(),SslProtocols=System.Security.Authentication.SslProtocols.Tls12}){Timeout=TimeSpan.FromSeconds(10)};
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(10)};
    readonly Border badge; readonly TextBlock cityText,reading; CancellationTokenSource pending; bool loaded; string last;
    public bool Enabled {get;private set;} public string Province {get;private set;} public string City {get;private set;}
    public CatWeather(Window w,Canvas scene,string key){
        Enabled=!object.Equals(Registry.GetValue(key,"WeatherEnabled",1),0);Province=Registry.GetValue(key,"WeatherProvince","北京市") as string??"北京市";City=Registry.GetValue(key,"WeatherCity","北京市") as string??"北京市";
        AutoCity=!object.Equals(Registry.GetValue(key,"WeatherAutoCity",Province=="北京市"&&City=="北京市"?1:0),0);
        var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};cityText=new TextBlock{FontSize=11,MaxWidth=64,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0),Foreground=Brushes.Teal,TextTrimming=TextTrimming.CharacterEllipsis};reading=new TextBlock{FontSize=13,FontWeight=FontWeights.Bold,Foreground=Brushes.SaddleBrown,TextTrimming=TextTrimming.CharacterEllipsis};row.Children.Add(cityText);row.Children.Add(reading);
        badge=new Border{Width=101+scene.Margin.Left,Height=29,Child=row,Background=Brushes.FloralWhite,BorderBrush=Brushes.Sienna,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Padding=new Thickness(4,1,4,1)};Canvas.SetLeft(badge,3-scene.Margin.Left);Canvas.SetTop(badge,70);scene.Children.Add(badge);
        timer.Tick+=async delegate{await Refresh();};w.Loaded+=delegate{loaded=true;Apply(Enabled,Province,City,AutoCity);};w.Closed+=delegate{loaded=false;timer.Stop();if(pending!=null)pending.Cancel();http.Dispose();};
    }
    public void Apply(bool enabled,string province,string city,bool auto){
        bool changed=City!=city||Province!=province||AutoCity!=auto;if(AutoCity!=auto||!enabled)locatedAt=DateTime.MinValue;AutoCity=auto;Enabled=enabled;Province=province;City=city;if(changed)last=null;
        badge.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;cityText.Text=City;timer.Stop();if(pending!=null)pending.Cancel();
        if(enabled&&loaded){timer.Start();StartRefresh();}
    }
    async void StartRefresh(){await Refresh();}
    async Task Refresh(){
        if(!Enabled||!loaded)return;if(pending!=null)pending.Cancel();var request=pending=new CancellationTokenSource();
        if(last==null){reading.Text="获取天气中";badge.ToolTip="腾讯天气 · 正在更新";}
        try{string province=Province,city=City,mode="手动城市";
            if(AutoCity){if(DateTime.UtcNow-locatedAt>TimeSpan.FromHours(1)){if(last==null)cityText.Text="定位中…";
                try{using(var r=await http.GetAsync("https://whois.pconline.com.cn/ipJson.jsp?json=true",request.Token)){r.EnsureSuccessStatusCode();var bytes=await r.Content.ReadAsByteArrayAsync();request.Token.ThrowIfCancellationRequested();var loc=new JavaScriptSerializer().Deserialize<Location>(Encoding.GetEncoding(936).GetString(bytes));if(loc==null||string.IsNullOrWhiteSpace(loc.pro))throw new FormatException();var place=loc.city;if(string.IsNullOrWhiteSpace(place)||place=="市辖区"){if(!loc.pro.EndsWith("市"))throw new FormatException();place=loc.pro;}detectedCity=place;detectedProvince=loc.pro;locatedAt=DateTime.UtcNow;}}
                catch(Exception){request.Token.ThrowIfCancellationRequested();mode="定位失败，使用备用城市";}}
                if(mode=="手动城市"){city=detectedCity;province=detectedProvince;mode="按网络 IP 定位";}}
            if(string.IsNullOrWhiteSpace(city)||string.IsNullOrWhiteSpace(province))throw new FormatException();if(displayCity!=city){last=null;reading.Text="获取天气中";}displayCity=city;cityText.Text=city;
            string url="https://wis.qq.com/weather/common?source=pc&weather_type=observe&province="+Uri.EscapeDataString(province)+"&city="+Uri.EscapeDataString(city);
            using(var r=await http.GetAsync(url,request.Token)){r.EnsureSuccessStatusCode();var raw=Encoding.UTF8.GetString(await r.Content.ReadAsByteArrayAsync());if(request.IsCancellationRequested)return;
                var reply=new JavaScriptSerializer().Deserialize<Reply>(raw);var obs=reply!=null&&reply.status==200&&reply.data!=null?reply.data.observe:null;double temp;
                if(obs==null||string.IsNullOrWhiteSpace(obs.weather)||!double.TryParse(obs.degree,NumberStyles.Float,CultureInfo.InvariantCulture,out temp))throw new FormatException();
                DateTime at;string time=DateTime.TryParseExact(obs.update_time,"yyyyMMddHHmm",CultureInfo.InvariantCulture,DateTimeStyles.None,out at)?at.ToString("MM-dd HH:mm"):"未提供";
                reading.Text=obs.weather+" "+obs.degree+"°";last="腾讯天气 · "+province+" "+city+"\n"+mode+" · 观测时间："+time;badge.ToolTip=last;}
        }catch(Exception){if(!request.IsCancellationRequested){if(last==null)reading.Text="天气暂不可用";badge.ToolTip=(last??"请检查网络及天气设置中的省市名称")+"\n更新失败，10 分钟后重试";}}
        finally{if(pending==request)pending=null;request.Dispose();}
    }
}
