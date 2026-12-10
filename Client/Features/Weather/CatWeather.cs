using System;
using System.Globalization;
using System.Linq;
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
        var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};cityText=new TextBlock{FontFamily=w.FontFamily,FontSize=12,MaxWidth=62,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};var cityTag=new Border{Child=cityText,CornerRadius=new CornerRadius(7),Padding=new Thickness(5,1,5,1),Margin=new Thickness(0,0,4,0)};cityTag.SetResourceReference(Border.BackgroundProperty,"ThemeSurface");reading=new TextBlock{FontFamily=cityText.FontFamily,FontSize=14,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};row.Children.Add(cityTag);row.Children.Add(reading);
        badge=new Border{Width=101+scene.Margin.Left,Height=29,Child=row,Background=Brushes.FloralWhite,BorderBrush=Brushes.Sienna,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Padding=new Thickness(4,1,4,1)};badge.SetResourceReference(UIElement.OpacityProperty,"DesktopBubbleOpacity");Canvas.SetLeft(badge,3-scene.Margin.Left);Canvas.SetTop(badge,70);scene.Children.Add(badge);
        timer.Tick+=async delegate{await Refresh();};w.Loaded+=delegate{loaded=true;Apply(Enabled,Province,City,AutoCity);};w.Closed+=delegate{loaded=false;timer.Stop();if(pending!=null)pending.Cancel();http.Dispose();};
        badge.SetResourceReference(Border.BackgroundProperty,"ThemeHeader");badge.SetResourceReference(Border.BorderBrushProperty,"ThemeBubbleInk");cityText.SetResourceReference(TextBlock.ForegroundProperty,"ThemeBubbleInk");reading.SetResourceReference(TextBlock.ForegroundProperty,"ThemeBubbleInk");TextOptions.SetTextFormattingMode(badge,TextFormattingMode.Display);
    }
    public void Apply(bool enabled,string province,string city,bool auto){
        bool changed=City!=city||Province!=province||AutoCity!=auto;if(AutoCity!=auto||!enabled)locatedAt=DateTime.MinValue;AutoCity=auto;Enabled=enabled;Province=province;City=city;if(changed)last=null;
        badge.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;cityText.Text=City;timer.Stop();if(pending!=null)pending.Cancel();
        if(enabled&&loaded){timer.Start();StartRefresh();}
    }
    async void StartRefresh(){await Refresh();}
    class Place { public string admin1 {get;set;} public string name {get;set;} public double latitude {get;set;} public double longitude {get;set;} }
    class Places { public Place[] results {get;set;} }
    class Current { public double? temperature_2m {get;set;} public int? weather_code {get;set;} public string time {get;set;} }
    class Forecast { public Current current {get;set;} }
    string placeKey; Place place;
    static string Region(string s){return (s??"").Replace("维吾尔自治区","").Replace("壮族自治区","").Replace("回族自治区","").Replace("自治区","").TrimEnd('省','市');}
    static string Sky(int n){if(n==0)return "晴";if(n<=2)return "多云";if(n==3)return "阴";if(n<=48)return "雾";if(n<=57)return "毛毛雨";if(n<=67)return "雨";if(n<=77)return "雪";if(n<=82)return "阵雨";if(n<=86)return "阵雪";return "雷雨";}
    async Task<T> Fetch<T>(string url,CancellationToken ct){using(var r=await http.GetAsync(url,ct)){r.EnsureSuccessStatusCode();var bytes=await r.Content.ReadAsByteArrayAsync();ct.ThrowIfCancellationRequested();return new JavaScriptSerializer().Deserialize<T>(Encoding.UTF8.GetString(bytes));}}
    async Task<Observation> Backup(string province,string city,CancellationToken ct){
        var key=province+"/"+city;if(placeKey!=key){var matches=await Fetch<Places>("https://geocoding-api.open-meteo.com/v1/search?language=zh&countryCode=CN&count=10&name="+Uri.EscapeDataString(Region(city)),ct);place=(matches.results??new Place[0]).FirstOrDefault(x=>Region(x.name)==Region(city)&&Region(x.admin1)==Region(province));if(place==null){placeKey=null;throw new FormatException();}placeKey=key;}
        var url=string.Format(CultureInfo.InvariantCulture,"https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code&timezone=Asia%2FShanghai",place.latitude,place.longitude);var obs=(await Fetch<Forecast>(url,ct)).current;DateTime at;if(obs==null||!obs.temperature_2m.HasValue||!obs.weather_code.HasValue||!DateTime.TryParseExact(obs.time,"yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out at))throw new FormatException();return new Observation{degree=obs.temperature_2m.Value.ToString("0.#",CultureInfo.InvariantCulture),weather=Sky(obs.weather_code.Value),update_time=at.ToString("yyyyMMddHHmm")};}
    async Task Refresh(){
        if(!Enabled||!loaded)return;if(pending!=null)pending.Cancel();var request=pending=new CancellationTokenSource();
        if(last==null)reading.Text="获取天气中";
        try{string province=Province,city=City,mode="手动城市";
            if(AutoCity){if(DateTime.UtcNow-locatedAt>TimeSpan.FromHours(1)){if(last==null)cityText.Text="定位中…";
                try{using(var r=await http.GetAsync("https://whois.pconline.com.cn/ipJson.jsp?json=true",request.Token)){r.EnsureSuccessStatusCode();var bytes=await r.Content.ReadAsByteArrayAsync();request.Token.ThrowIfCancellationRequested();var loc=new JavaScriptSerializer().Deserialize<Location>(Encoding.GetEncoding(936).GetString(bytes));if(loc==null||string.IsNullOrWhiteSpace(loc.pro))throw new FormatException();var place=loc.city;if(string.IsNullOrWhiteSpace(place)||place=="市辖区"){if(!loc.pro.EndsWith("市"))throw new FormatException();place=loc.pro;}detectedCity=place;detectedProvince=loc.pro;locatedAt=DateTime.UtcNow;}}
                catch(Exception){request.Token.ThrowIfCancellationRequested();mode="定位失败，使用备用城市";}}
                if(mode=="手动城市"){city=detectedCity;province=detectedProvince;mode="按网络 IP 定位";}}
            if(string.IsNullOrWhiteSpace(city)||string.IsNullOrWhiteSpace(province))throw new FormatException();if(displayCity!=city){last=null;reading.Text="获取天气中";}displayCity=city;cityText.Text=city;
            string url="https://wis.qq.com/weather/common?source=pc&weather_type=observe&province="+Uri.EscapeDataString(province)+"&city="+Uri.EscapeDataString(city);
             Observation obs;string source="腾讯天气";try{var reply=await Fetch<Reply>(url,request.Token);obs=reply!=null&&reply.status==200&&reply.data!=null?reply.data.observe:null;double temp;
                if(obs==null||string.IsNullOrWhiteSpace(obs.weather)||!double.TryParse(obs.degree,NumberStyles.Float,CultureInfo.InvariantCulture,out temp))throw new FormatException();}
             catch(Exception){request.Token.ThrowIfCancellationRequested();obs=null;}
             if(obs==null){obs=await Backup(province,city,request.Token);source="Open-Meteo（估算）";}request.Token.ThrowIfCancellationRequested();
                DateTime at;string time=DateTime.TryParseExact(obs.update_time,"yyyyMMddHHmm",CultureInfo.InvariantCulture,DateTimeStyles.None,out at)?at.ToString("MM-dd HH:mm"):"未提供";
                reading.Text=obs.weather+" "+obs.degree+"°";last=source+" · "+province+" "+city+"\n"+mode+" · 数据时间："+time;
        }catch(Exception){if(!request.IsCancellationRequested&&last==null)reading.Text="天气暂不可用";}
        finally{if(pending==request)pending=null;request.Dispose();}
    }
}
