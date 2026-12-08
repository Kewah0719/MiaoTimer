using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

sealed class CatChat {
    class Friend { public string name {get;set;} public bool online {get;set;} public override string ToString(){return (online?"● 在线  ":"○ 离线  ")+name;} }
    class Msg { public int id {get;set;} public string src {get;set;} public string dst {get;set;} public string kind {get;set;} public string body {get;set;} public long ts {get;set;} }
    class Reply {public string token {get;set;} public string name {get;set;} public int baseline {get;set;} public string error {get;set;} public Friend[] friends {get;set;} public string[] requests {get;set;} public string[] pending {get;set;} public Msg[] messages {get;set;} }
    HttpClient http; string configured,endpoint;
    void ConfigureTransport(){
        if(configured==url)return;var u=new Uri(url);var handler=new WebRequestHandler {AllowAutoRedirect=false};
        if(u.Fragment.Length>0){var pin=u.Fragment.Substring(1);if(u.Scheme!="https" || pin.Length!=64 || !pin.All(Uri.IsHexDigit))throw new Exception("邀请地址不完整，请重新粘贴整行地址。");
            handler.UseProxy=false;handler.SslProtocols=System.Security.Authentication.SslProtocols.Tls12;
            handler.ServerCertificateValidationCallback=(s,cert,chain,errors)=>{if(cert==null)return false;using(var hash=System.Security.Cryptography.SHA256.Create())return string.Equals(BitConverter.ToString(hash.ComputeHash(cert.GetRawCertData())).Replace("-",""),pin,StringComparison.OrdinalIgnoreCase);};}
        if(http!=null)http.Dispose();http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(8)};configured=url;endpoint=u.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }
    readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=8000000};
    readonly Window owner; readonly Canvas cat; readonly MenuItem entry; readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};
    Window w; StackPanel panel,lines; ScrollViewer log; TextBlock info; ListBox friends; ComboBox requests; TextBox draft; TextBlock pending;
    string url,token,me; bool polling; int after,baseline; readonly List<Msg> history=new List<Msg>();
    public CatChat(Window owner,Canvas cat,ContextMenu menu){this.owner=owner;this.cat=cat;entry=new MenuItem {Header="猫友聊天"};menu.Items.Add(entry);entry.Click+=delegate {Open();};timer.Tick+=async delegate {await Sync();};owner.Closed+=delegate {timer.Stop();if(w!=null){closing=true;w.Close();}};}
    bool closing;
    void Open(){if(w==null){using(var xml=typeof(CatChat).Assembly.GetManifestResourceStream("ChatWindow.xaml"))w=(Window)System.Windows.Markup.XamlReader.Load(xml);w.FontFamily=owner.FontFamily;w.MaxHeight=SystemParameters.WorkArea.Height-16;
        ((System.Windows.Shapes.Rectangle)w.FindName("Portrait")).Fill=new VisualBrush(cat){Stretch=Stretch.Uniform};((FrameworkElement)w.FindName("DragBar")).MouseLeftButtonDown+=delegate{w.DragMove();};((Button)w.FindName("CloseChat")).Click+=delegate{w.Hide();};
        ((Button)w.FindName("MinimizeChat")).Click+=delegate{w.WindowState=WindowState.Minimized;};
        w.Closing+=(s,e)=>{if(!closing){e.Cancel=true;w.Hide();}};Login();} w.Show();if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;w.Activate();entry.Header="猫友聊天";}
    void Page(string title){panel=(StackPanel)w.FindName("PageBody");panel.Children.Clear();((TextBlock)w.FindName("Subtitle")).Text=title.Replace("猫友聊天 · ","");info=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Teal,Margin=new Thickness(0,2,0,4)};panel.Children.Add(info);}
    TextBox Field(string label,string val){panel.Children.Add(new TextBlock {Text=label});var t=new TextBox {Text=val,Padding=new Thickness(4),Margin=new Thickness(0,1,0,4)};panel.Children.Add(t);return t;}
    StackPanel Row(){var row=new StackPanel {Orientation=Orientation.Horizontal};panel.Children.Add(row);return row;}
    void Btn(StackPanel row,string label,Func<Task> action){var b=new Button {Content=label,Background=Brushes.Bisque,Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,3,5,3)};row.Children.Add(b);b.Click+=async delegate {b.IsEnabled=false;try{await action();}catch(Exception ex){info.Text=ex.Message;}finally{b.IsEnabled=true;}};}
    async Task<Reply> Api(string op,object data){ConfigureTransport();using(var req=new HttpRequestMessage(HttpMethod.Post,endpoint+"/"+op)){if(token!=null)req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);req.Content=new StringContent(json.Serialize(data),Encoding.UTF8,"application/json");using(var resp=await http.SendAsync(req)){var r=json.Deserialize<Reply>(await resp.Content.ReadAsStringAsync());if(!resp.IsSuccessStatusCode){if(resp.StatusCode==HttpStatusCode.Unauthorized && token!=null){Reset();}throw new Exception(r.error??"服务端请求失败");}return r;}}}
    async void SignOut(object sender,RoutedEventArgs e){
        var button=(Button)sender;button.IsEnabled=false;timer.Stop();
        try{await Api("logout",new{});}
        catch(HttpRequestException){}catch(TaskCanceledException){}
        catch(Exception ex){if(token!=null){info.Text=ex.Message;timer.Start();return;}}
        finally{button.IsEnabled=true;}
        if(token!=null)Reset();
    }
    void Reset(){timer.Stop();token=null;me=null;after=0;history.Clear();entry.Header="猫友聊天";Login();}
    void Login(){
        Page("猫友聊天 · 登录");
        var signOut=(Button)w.FindName("SignOut");signOut.Visibility=Visibility.Collapsed;signOut.Click-=SignOut;signOut.Click+=SignOut;
        var name=Field("账号（2–24 字）","");panel.Children.Add(new TextBlock {Text="密码（至少 8 位）"});var pw=new PasswordBox {Padding=new Thickness(4),MaxLength=128};panel.Children.Add(pw);var row=Row();
        var details=new StackPanel {Margin=new Thickness(8,4,0,0)};
        var settings=new Expander {Header="聊天连接设置",Content=details,IsExpanded=false,Margin=new Thickness(0,10,0,0)};panel.Children.Add(settings);
        details.Children.Add(new TextBlock {Text="粘贴开服好友发来的完整邀请地址。"});details.Children.Add(new TextBlock {Text="服务地址"});
        var server=new TextBox {Text=(string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\MiaoTimer","ChatServer","http://127.0.0.1:8765"),Padding=new Thickness(4)};details.Children.Add(server);
        foreach(var op0 in new[]{"login","register"}){var op=op0;Btn(row,op=="login"?"登录":"注册并登录",async delegate {Uri u;if(!Uri.TryCreate(server.Text.Trim(),UriKind.Absolute,out u)||!(u.Scheme=="https"||(u.Scheme=="http"&&u.IsLoopback))||u.UserInfo.Length>0){settings.IsExpanded=true;throw new Exception("共享服务请填写 HTTPS 地址；本机可使用 HTTP。");}url=u.AbsoluteUri.TrimEnd('/');row.IsEnabled=false;try{var r=await Api(op,new{name=name.Text.Trim(),password=pw.Password});pw.Clear();token=r.token;me=r.name;baseline=r.baseline;Registry.SetValue(@"HKEY_CURRENT_USER\Software\MiaoTimer","ChatServer",url);Chat();timer.Start();await Sync();}catch(HttpRequestException){throw new Exception("连接失败，请展开「聊天连接设置」检查服务地址。");}finally{row.IsEnabled=true;}});}
    }
    string Selected(){var f=friends.SelectedItem as Friend;return f==null?null:f.name;}
    void Chat(){Page("当前账号 · "+me);((Button)w.FindName("SignOut")).Visibility=Visibility.Visible;var main=panel;panel=new StackPanel {Margin=new Thickness(8)};var manage=new Expander {Header="好友管理 · 添加与申请",Content=panel,Foreground=Brushes.SaddleBrown};main.Children.Add(manage);var add=Field("好友账号","");var row=Row();Btn(row,"发送申请",async delegate{await Api("request",new{peer=add.Text.Trim()});add.Clear();await Sync();});pending=new TextBlock {TextWrapping=TextWrapping.Wrap};panel.Children.Add(pending);requests=new ComboBox {ToolTip="收到的好友申请"};panel.Children.Add(requests);var rr=Row();foreach(var a in new[]{"accept","decline"}){var op=a;Btn(rr,op=="accept"?"同意申请":"拒绝申请",async delegate{var p=requests.SelectedItem as string;if(p==null)throw new Exception("当前没有选中的申请。");await Api(op,new{peer=p});await Sync();});}panel=main;
        panel.Children.Add(new TextBlock{Text="我的猫友",FontWeight=FontWeights.Bold,Margin=new Thickness(0,8,0,3)});friends=new ListBox {MaxHeight=80,MinHeight=24,BorderThickness=new Thickness(0),Background=Brushes.Transparent,ToolTip="选择聊天好友"};panel.Children.Add(friends);
        lines=new StackPanel();log=new ScrollViewer {Height=180,Content=lines,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};panel.Children.Add(new Border{Child=log,Background=Brushes.WhiteSmoke,CornerRadius=new CornerRadius(12),Padding=new Thickness(10),Margin=new Thickness(0,6,0,9)});friends.SelectionChanged+=delegate {ShowLog();};ShowLog();draft=Field("写给猫友","");draft.MaxLength=2000;row=Row();foreach(var v in new[]{"send","shake"}){var op=v;Btn(row,op=="send"?"发送":"抖一抖",async delegate {var p=Selected();if(p==null)throw new Exception("请先选中好友。");var body=draft.Text;await Api(op,new{peer=p,body=body});if(op=="send"&&draft.Text==body)draft.Clear();await Sync();});}}
    void ShowLog(){var p=Selected();lines.Children.Clear();foreach(var m in history.Where(m=>m.src==p||m.dst==p)){bool mine=m.src==me;var group=new StackPanel();group.Children.Add(new TextBlock{Text=m.src+" · "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(m.ts).ToLocalTime().ToString("MM-dd HH:mm"),FontSize=11,Foreground=Brushes.DimGray});group.Children.Add(new TextBlock{Text=m.kind=="shake"?"抖了一下猫猫":m.body,TextWrapping=TextWrapping.Wrap});lines.Children.Add(new Border{Child=group,MaxWidth=285,HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left,CornerRadius=new CornerRadius(11),Background=mine?new SolidColorBrush(Color.FromRgb(205,235,222)):Brushes.Bisque,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,3,0,3)});}if(lines.Children.Count==0)lines.Children.Add(new TextBlock{Text=p==null?"还没有选中猫友\n在上方「好友管理」添加好友吧。":"和 "+p+" 打个招呼吧。",TextAlignment=TextAlignment.Center,Foreground=Brushes.Gray,Margin=new Thickness(0,62,0,0)});log.ScrollToEnd();}
    readonly Queue<string> shakeNames=new Queue<string>();
    bool showingShake;
    static DoubleAnimation Jiggle(){return new DoubleAnimation(-6,6,TimeSpan.FromMilliseconds(65)){AutoReverse=true,RepeatBehavior=new RepeatBehavior(5),FillBehavior=FillBehavior.Stop};}
    void ReceiveShake(string sender){
        if(w.IsActive && w.IsVisible && w.WindowState!=WindowState.Minimized && Selected()==sender){
            var motion=Jiggle();motion.IsAdditive=true;w.BeginAnimation(Window.LeftProperty,motion);return;
        }
        shakeNames.Enqueue(sender);ShowCatShake();
    }
    void ShowCatShake(){
        if(showingShake || shakeNames.Count==0 || !owner.IsVisible)return;
        showingShake=true;var name=shakeNames.Dequeue();
        var motion=Jiggle();motion.IsAdditive=true;cat.BeginAnimation(Canvas.LeftProperty,motion);
        var popup=new System.Windows.Controls.Primitives.Popup {PlacementTarget=cat,Placement=System.Windows.Controls.Primitives.PlacementMode.Top,AllowsTransparency=true,IsHitTestVisible=false,Child=new Border {CornerRadius=new CornerRadius(12),BorderBrush=Brushes.Sienna,BorderThickness=new Thickness(2),Background=Brushes.Cornsilk,Padding=new Thickness(9,5,9,5),Child=new TextBlock {Text=name+" 抖了你一下",FontFamily=owner.FontFamily,Foreground=Brushes.SaddleBrown,MaxWidth=225,TextWrapping=TextWrapping.Wrap}}};
        popup.IsOpen=true;var hold=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};hold.Tick+=delegate{hold.Stop();popup.IsOpen=false;showingShake=false;ShowCatShake();};hold.Start();
    }
    async Task Sync(){if(token==null||polling)return;string session=token;polling=true;try{var r=await Api("sync",new{after=after});if(token!=session)return;var p=Selected();if(!friends.Items.Cast<Friend>().Select(f=>f.ToString()).SequenceEqual(r.friends.Select(f=>f.ToString()))){friends.ItemsSource=r.friends;friends.SelectedItem=r.friends.FirstOrDefault(f=>f.name==p)??r.friends.FirstOrDefault();}if(!requests.Items.Cast<string>().SequenceEqual(r.requests)){var prev=requests.SelectedItem as string;requests.ItemsSource=r.requests;requests.SelectedItem=r.requests.Contains(prev)?prev:r.requests.FirstOrDefault();}pending.Text="收到申请："+r.requests.Length+(r.pending.Length==0?"":" · 等待同意："+string.Join("、",r.pending));foreach(var m in r.messages){history.Add(m);after=m.id;if(m.dst==me&&m.id>baseline){if(!w.IsActive)entry.Header="猫友聊天 · 新消息";if(m.kind=="shake"&&DateTime.UtcNow.Subtract(new DateTime(1970,1,1).AddSeconds(m.ts)).TotalSeconds<30)ReceiveShake(m.src);}}if(r.messages.Length>0)ShowLog();if(info.Text.StartsWith("连接中断"))info.Text="已重新连接";}catch(Exception ex){if(token==session)info.Text="连接中断，正在重试："+ex.Message;}finally{polling=false;}}
}
