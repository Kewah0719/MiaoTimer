using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;

sealed partial class CatChat {
    static readonly string[] Faces=CatAvatars.Names;
    class Profile {public string nick {get;set;} public string bio {get;set;} public int avatar {get;set;} public string revision {get;set;} public string photo {get;set;} public string Face {get{return Faces[Math.Max(0,Math.Min(5,avatar))];}} internal ImageSource decoded; [System.Web.Script.Serialization.ScriptIgnore] public ImageSource PortraitImage {get{if(decoded==null&&photo!=null)try{using(var stream=new MemoryStream(Convert.FromBase64String(photo))){var pic=new PngBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];pic.Freeze();decoded=pic;}}catch(Exception){decoded=CatAvatars.Get(avatar);}return decoded??CatAvatars.Get(avatar);}}}
    class Friend:Profile {public string relation {get;set;} public string remark {get;set;} public Dictionary<string,string> memberNames {get;set;} public bool HasPortrait {get{return members==null||photo!=null;}}  public string owner {get;set;} public string[] members {get;set;} public int last; public string Preview {get;set;} public string Badge {get;set;} public new string Face {get{return members==null?base.Face:"群";}} public string name {get;set;} public bool online {get;set;} public string status {get;set;} public string DisplayName {get{return string.IsNullOrWhiteSpace(remark)?(string.IsNullOrWhiteSpace(nick)?name:nick):remark;}} public string Presence {get{return PresenceLabel(status??(online?"online":"offline"));}} public override string ToString(){return Face+" "+DisplayName+"\n"+Presence+" · "+name+"\n"+bio;} }
    [StructLayout(LayoutKind.Sequential)] struct InputTime {public uint size,tick;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputTime input);
    static bool IdleFiveMinutes(){var input=new InputTime{size=(uint)Marshal.SizeOf(typeof(InputTime))};return GetLastInputInfo(ref input)&&unchecked((uint)Environment.TickCount-input.tick)>=300000u;}
    static string PresenceLabel(string state){return state=="busy"?"忙碌":state=="away"?"离开":state=="offline"?"离线":"在线";}
    string manualPresence="online";
    static StackPanel PresenceBadge(string state,bool arrow){var row=new StackPanel{Orientation=Orientation.Horizontal};var color=state=="busy"?Color.FromRgb(216,78,78):state=="away"?Color.FromRgb(220,153,54):Color.FromRgb(74,148,104);row.Children.Add(new System.Windows.Shapes.Ellipse{Width=9,Height=9,Fill=new SolidColorBrush(color),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});row.Children.Add(new TextBlock{Text=PresenceLabel(state)+(arrow?" ▾":"")});return row;}
    string UpdatePresence(){var state=IdleFiveMinutes()?"away":manualPresence;var button=(Button)w.FindName("PresenceButton");if(!Equals(button.Tag,state)){button.Tag=state;button.Content=PresenceBadge(state,true);}button.ToolTip=state!=manualPresence?"键鼠已闲置 5 分钟，活动后恢复"+PresenceLabel(manualPresence):"更改在线状态";return state;}
    void PresenceMenu(object sender,RoutedEventArgs e){var button=(Button)sender;var menu=new ContextMenu{PlacementTarget=button,Placement=PlacementMode.Bottom};foreach(var s in new[]{"online","busy","away"}){var state=s;var item=new MenuItem{Header=PresenceBadge(state,false),IsChecked=manualPresence==state};System.Windows.Automation.AutomationProperties.SetName(item,PresenceLabel(state));menu.Items.Add(item);item.Click+=async delegate{manualPresence=state;UpdatePresence();await Sync();};}menu.IsOpen=true;}
    Profile myProfile;
    class Msg { public bool busy; public string failure; public string nonce {get;set;} public int reply_to {get;set;} public int id {get;set;} public string src {get;set;} public string dst {get;set;} public string kind {get;set;} public string body {get;set;} public long ts {get;set;} }
    bool bootstrapped;
    class Reply {public bool more {get;set;} public Msg[] previews {get;set;} public string image {get;set;} public int id {get;set;} public GomokuState game {get;set;} public bool go_supported {get;set;} public OnlineGoState go {get;set;} public Profile profile {get;set;} public string token {get;set;} public string name {get;set;} public int baseline {get;set;} public string error {get;set;} public Friend[] rooms {get;set;} public Friend[] friends {get;set;} public string[] requests {get;set;} public string[] pending {get;set;} public Msg[] messages {get;set;} }
    public string PlayerName {get{return me;}}
    public event Action<GomokuState,string[]> GameSync;
    public event Action<bool?,OnlineGoState,string[]> GoSync;
    public void OpenLogin(){Open();}
    public async Task<GomokuState> GameAction(string op,object payload){var session=token;if(session==null||me==null)throw new Exception("请先登录喵喵聊天。");var r=await Api("game_"+op,payload);if(token!=session)throw new Exception("当前账号已变更。");if(r.game==null)throw new Exception("请更新并重启聊天服务。");return r.game;}
    public async Task<OnlineGoState> GoAction(string op,object payload){
        var session=token;if(session==null||me==null)throw new Exception("请先登录喵喵聊天。");
        var result=await Api("go_"+op,payload);
        if(token!=session)throw new Exception("当前账号已变更。");
        if(!result.go_supported||result.go==null)throw new Exception("请更新并重启聊天服务以使用联机围棋。");
        return result.go;
    }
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
    readonly ChatTray tray;
    public CatChat(Window owner,Canvas cat,ContextMenu menu){this.owner=owner;this.cat=cat;tray=new ChatTray(ToggleFromTray);entry=new MenuItem {Header="喵喵聊天"};menu.Items.Add(entry);entry.Click+=delegate {Open();};timer.Tick+=async delegate {await Sync();};owner.Loaded+=delegate{if(Registry.GetValue(ServerKey,"ChatSession",null) is byte[])Open(false);};owner.Closed+=delegate {timer.Stop();tray.Dispose();if(w!=null){closing=true;w.Close();}};}
    void ToggleFromTray(){
        if(w!=null && w.IsVisible && w.WindowState!=WindowState.Minimized){w.WindowState=WindowState.Minimized;return;}
        Open();
    }
    bool closing;
    bool readCheckQueued;
    void QueueReadCheck(){
        if(readCheckQueued || closing)return;
        readCheckQueued=true;
        w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(delegate{
            readCheckQueued=false;
            if(closing || !w.IsVisible || !w.IsActive || w.WindowState==WindowState.Minimized)return;
            RefreshUnread();
        }));
    }
    string jumpTo;
    readonly HashSet<string> unread=new HashSet<string>();
    readonly SolidColorBrush unreadInk=new SolidColorBrush(Colors.ForestGreen);
    void RefreshUnread(){
        if(jumpTo!=null && friends!=null && conversations!=null){
            var peer=friends.Items.Cast<Friend>().FirstOrDefault(f=>f.name==jumpTo);
            if(peer==null)return; // A restored session may still be loading its friend list.
            jumpTo=null;friends.SelectedItem=peer;friends.ScrollIntoView(peer);SwitchPage(false);
        }
        if(w!=null && w.IsActive && w.WindowState!=WindowState.Minimized && conversations!=null && conversations.IsVisible && friends!=null && unread.Remove(Selected()))ReadConversation(Selected());
        tray.Update(w,string.Join("、",unread.Where(id=>Alerts(id)).Select(NoticeName)));
        if(unread.Any(id=>Alerts(id)) && !unreadInk.HasAnimatedProperties){
            entry.Foreground=unreadInk;
            unreadInk.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(Colors.ForestGreen,Color.FromRgb(122,200,141),TimeSpan.FromMilliseconds(650)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
        }else if(!unread.Any(id=>Alerts(id)) && unreadInk.HasAnimatedProperties){
            unreadInk.BeginAnimation(SolidColorBrush.ColorProperty,null);entry.ClearValue(Control.ForegroundProperty);
        }
    }
    void Open(bool show=true){if(w==null){using(var xml=typeof(CatChat).Assembly.GetManifestResourceStream("ChatWindow.xaml"))w=(Window)System.Windows.Markup.XamlReader.Load(xml);w.FontFamily=owner.FontFamily;w.MaxHeight=SystemParameters.WorkArea.Height-16;
        ((System.Windows.Shapes.Rectangle)w.FindName("Portrait")).Fill=new VisualBrush(cat){Stretch=Stretch.Uniform};((FrameworkElement)w.FindName("DragBar")).MouseLeftButtonDown+=delegate{w.DragMove();};((Button)w.FindName("CloseChat")).Click+=delegate{w.Hide();};
        ((Button)w.FindName("MinimizeChat")).Click+=delegate{w.WindowState=WindowState.Minimized;};
        w.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape && conversations!=null && conversations.IsVisible){e.Handled=true;w.Hide();}};
        var portrait=(FrameworkElement)w.FindName("Portrait");portrait.MouseLeftButtonDown+=(s,e)=>{if(token!=null && chatPages!=null && chatPages.IsVisible){e.Handled=true;SwitchPage(false);draft.Focus();}};
        w.Activated+=delegate{if(jumpTo==null&&unread.Count>0){var latest=history.LastOrDefault(m=>m.src!=me&&unread.Contains(Peer(m)));jumpTo=latest!=null?Peer(latest):unread.First();}QueueReadCheck();};
        w.StateChanged+=delegate{if(w.WindowState!=WindowState.Minimized)QueueReadCheck();};w.MaxWidth=SystemParameters.WorkArea.Width-12;SetupGear((Button)w.FindName("Gear"));
        w.Closing+=(s,e)=>{if(!closing){e.Cancel=true;w.Hide();}};Login();Restore();} if(show){
            var latest=history.LastOrDefault(m=>m.src!=me && unread.Contains(Peer(m)));jumpTo=latest!=null?Peer(latest):unread.FirstOrDefault();
            RefreshUnread();w.Show();if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;w.Activate();RefreshUnread();}}
    void Page(string title){((Border)w.FindName("ChatHost")).Child=null;((TextBlock)w.FindName("NickTitle")).Visibility=Visibility.Visible;w.Title="秒秒喵";panel=(StackPanel)w.FindName("PageBody");panel.Children.Clear();((TextBlock)w.FindName("Subtitle")).Text=title.Replace("喵友聊天 · ","");info=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Teal,Margin=new Thickness(0,2,0,4)};panel.Children.Add(info);}
    TextBox Field(string label,string val){panel.Children.Add(new TextBlock {Text=label});var t=new TextBox {Text=val,Padding=new Thickness(4),Margin=new Thickness(0,1,0,4)};panel.Children.Add(t);return t;}
    StackPanel Row(){var row=new StackPanel {Orientation=Orientation.Horizontal};panel.Children.Add(row);return row;}
    Button Btn(StackPanel row,string label,Func<Task> action,bool lockWhileBusy=true){var b=new Button {Content=label,Background=Brushes.Bisque,Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,3,5,3)};row.Children.Add(b);b.Click+=async delegate {if(lockWhileBusy)b.IsEnabled=false;try{await action();}catch(Exception ex){info.Text=ex.Message;}finally{if(lockWhileBusy)b.IsEnabled=true;}};return b;}
    async Task<Reply> Api(string op,object data){ConfigureTransport();var session=token;using(var req=new HttpRequestMessage(HttpMethod.Post,endpoint+"/"+op)){if(session!=null)req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",session);req.Content=new StringContent(json.Serialize(data),Encoding.UTF8,"application/json");using(var resp=await http.SendAsync(req)){var r=json.Deserialize<Reply>(await resp.Content.ReadAsStringAsync());if(!resp.IsSuccessStatusCode){if(op=="shake" && (int)resp.StatusCode==429)throw new ShakeCooldownException();if(resp.StatusCode==HttpStatusCode.Unauthorized && session!=null && session==token){Reset();}throw new Exception(r.error??"服务端请求失败");}return r;}}}
    async void SignOut(object sender,RoutedEventArgs e){
        var button=(MenuItem)sender;button.IsEnabled=false;timer.Stop();
        try{await Api("logout",new{});}
        catch(HttpRequestException){}catch(TaskCanceledException){}
        catch(Exception ex){if(token!=null){info.Text=ex.Message;timer.Start();return;}}
        finally{button.IsEnabled=true;}
        if(token!=null)Reset();
    }
    void Forget(){using(var k=Registry.CurrentUser.OpenSubKey(@"Software\MiaoTimer",true)){if(k!=null)k.DeleteValue("ChatSession",false);}}
    bool rememberSession;
    void SaveSession(){var bytes=Encoding.UTF8.GetBytes(json.Serialize(new[]{url,me,token,json.Serialize(myProfile),Math.Max(after,baseline).ToString(),json.Serialize(unread.ToArray()),json.Serialize(unseen),json.Serialize(mentioned.ToArray())}));Registry.SetValue(ServerKey,"ChatSession",ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));}
    async void Restore(){var saved=Registry.GetValue(ServerKey,"ChatSession",null) as byte[];if(saved==null)return;var form=panel;form.IsEnabled=false;info.Text="正在自动登录…";
        try{var data=json.Deserialize<string[]>(Encoding.UTF8.GetString(ProtectedData.Unprotect(saved,null,DataProtectionScope.CurrentUser)));url=ServerUrl(SavedServer());if((data.Length!=4&&data.Length!=6&&data.Length!=8)||url!=data[0]){Forget();info.Text="";return;}token=data[2];
            Reply restored;
            if(data.Length==4){ // Older sessions have no read checkpoint. Import existing history silently once.
                restored=await Api("sync",new{after=int.MaxValue,compact=true});if(closing)return;baseline=restored.baseline;
            }else{restored=await Api("sync",new{after=int.MaxValue});if(closing)return;baseline=int.Parse(data[4]);unread.UnionWith(json.Deserialize<string[]>(data[5]));if(data.Length==8){foreach(var kv in json.Deserialize<Dictionary<string,List<int>>>(data[6]))unseen[kv.Key]=kv.Value;mentioned.UnionWith(json.Deserialize<string[]>(data[7]));}}
            me=data[1];myProfile=restored.profile??json.Deserialize<Profile>(data[3]);rememberSession=true;SaveSession();Chat();timer.Start();await Sync();}
        catch(Exception){bool expired=token==null;token=null;info.Text=expired?"请重新登录。":"自动登录未完成，请检查连接或手动登录。";}finally{form.IsEnabled=true;}}
    void Reset(){timer.Stop();ClearTools();ClearRecent();rememberSession=false;Forget();token=null;me=null;after=0;jumpTo=null;history.Clear();unread.Clear();RefreshUnread();if(GameSync!=null)GameSync(null,new string[0]);if(GoSync!=null)GoSync(null,null,null);Login();}
    const string ServerKey=@"HKEY_CURRENT_USER\Software\MiaoTimer";
    string SavedServer(){return (string)Registry.GetValue(ServerKey,"ChatServer","http://127.0.0.1:8765");}
    void ClearSavedLogin(){using(var k=Registry.CurrentUser.OpenSubKey(@"Software\MiaoTimer",true)){if(k!=null)k.DeleteValue("SavedLogin",false);}}
    string[] ReadSavedLogin(){var data=Registry.GetValue(ServerKey,"SavedLogin",null) as byte[];if(data==null)return null;try{var v=json.Deserialize<string[]>(Encoding.UTF8.GetString(ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser)));return v!=null && v.Length==3 && v[0]==ServerUrl(SavedServer())?v:null;}catch(CryptographicException){return null;}}
    void StoreLogin(string user,string password){var bytes=Encoding.UTF8.GetBytes(json.Serialize(new[]{url,user,password}));try{Registry.SetValue(ServerKey,"SavedLogin",ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));}finally{Array.Clear(bytes,0,bytes.Length);}}
    string ServerUrl(string value){Uri u;if(!Uri.TryCreate(value.Trim(),UriKind.Absolute,out u)||!(u.Scheme=="https"||(u.Scheme=="http"&&u.IsLoopback))||u.UserInfo.Length>0)throw new Exception("请填写 HTTPS 邀请地址；本机可使用 HTTP。");if(u.Fragment.Length>0&&(u.Scheme!="https"||u.Fragment.Length!=65||!u.Fragment.Substring(1).All(Uri.IsHexDigit)))throw new Exception("请粘贴完整的邀请地址。");return u.AbsoluteUri.TrimEnd('/');}
    void Login(){AuthPage(false,"");}
    void AuthCard(string title){Page(title);var main=panel;main.Children.Remove(info);var area=new Grid {MinHeight=Math.Max(280,Math.Min(w.Height,w.MaxHeight)-100)};main.Children.Add(area);panel=new StackPanel();area.Children.Add(new Border{Child=panel,MaxWidth=350,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Ivory,BorderBrush=Brushes.BurlyWood,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(22)});panel.Children.Add(new TextBlock{Text=title,FontSize=20,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center});panel.Children.Add(info);}
    void ConnectionPage(string account){AuthCard("连接设置");var server=Field("服务地址或完整邀请地址",SavedServer());var row=Row();Btn(row,"保存并返回",delegate{Registry.SetValue(ServerKey,"ChatServer",ServerUrl(server.Text));AuthPage(false,account);return Task.FromResult(0);});Btn(row,"返回登录",delegate{AuthPage(false,account);return Task.FromResult(0);});}
    void AuthPage(bool register,string account){
        ((Button)w.FindName("PresenceButton")).Visibility=Visibility.Collapsed;
        ((Button)w.FindName("Gear")).Visibility=Visibility.Collapsed;
        ((System.Windows.Shapes.Rectangle)w.FindName("Portrait")).Fill=new VisualBrush(cat){Stretch=Stretch.Uniform};
        AuthCard(register?"注册喵友账号":"登录喵友聊天");
        var name=Field(register?"账号（2–24 字）":"账号",account);panel.Children.Add(new TextBlock {Text=register?"密码（至少 6 位）":"密码"});var pw=new PasswordBox {Padding=new Thickness(5),MaxLength=128};panel.Children.Add(pw);
        var remember=new CheckBox {Content="下次自动登录",VerticalContentAlignment=VerticalAlignment.Center};var save=new CheckBox{Content="保存账号密码",VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,18,0)};
        if(!register){var options=Row();options.HorizontalAlignment=HorizontalAlignment.Center;options.Margin=new Thickness(0,9,0,6);options.Children.Add(save);options.Children.Add(remember);var saved=ReadSavedLogin();if(saved!=null&&(account==""||account==saved[1])){name.Text=saved[1];pw.Password=saved[2];save.IsChecked=true;name.TextChanged+=delegate{if(name.Text!=saved[1]&&pw.Password==saved[2])pw.Clear();};}save.Unchecked+=delegate{ClearSavedLogin();};}
        var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;
        Btn(row,register?"注册并登录":"登录",async delegate {if(string.IsNullOrWhiteSpace(name.Text)||pw.Password.Length==0)throw new Exception("请输入账号和密码。");if(register && pw.Password.Length<6)throw new Exception("注册密码至少需要 6 位。");url=ServerUrl(SavedServer());var user=name.Text.Trim();var password=pw.Password;var form=panel;form.IsEnabled=false;try{var r=await Api(register?"register":"login",new{name=user,password=password});if(save.IsChecked==true)StoreLogin(user,password);pw.Clear();token=r.token;me=r.name;myProfile=r.profile??new Profile{nick=me,bio=""};baseline=r.baseline;rememberSession=remember.IsChecked==true;if(rememberSession)SaveSession();else Forget();Chat();timer.Start();await Sync();}catch(HttpRequestException){throw new Exception("连接失败，请在「连接设置」检查服务地址。");}finally{form.IsEnabled=true;}});((Button)row.Children[0]).IsDefault=true;
        Btn(row,register?"返回登录":"注册账号",delegate{AuthPage(!register,name.Text.Trim());return Task.FromResult(0);});if(!register)Btn(row,"连接设置",delegate{ConnectionPage(name.Text.Trim());return Task.FromResult(0);});
    }
    string Selected(){var f=friends.SelectedItem as Friend;return f==null?null:f.name;}
    Grid conversations;TabControl chatPages; TextBlock conversation,detailsLine;
    void SetupGear(Button gear){
        UpdateRequestBadge(gear,0);
        var menu=new ContextMenu{PlacementTarget=gear,Placement=System.Windows.Controls.Primitives.PlacementMode.Top,FontFamily=w.FontFamily};
        string[] labels={"返回会话","个人资料","好友管理"};
        for(int i=0;i<labels.Length;i++){int page=i-1;var item=new MenuItem{Header=labels[i]};item.Click+=delegate{if(page>=0)chatPages.SelectedIndex=page;SwitchPage(page>=0);};menu.Items.Add(item);}
        var backgrounds=new MenuItem{Header="聊天背景"};menu.Items.Add(backgrounds);
        var names=new[]{"奶油爪印","晴空白云","薄荷新叶","星月浅紫","樱花粉雪"};
        for(int i=0;i<names.Length;i++){int index=i;var choice=new MenuItem{Header=names[i],IsCheckable=true,IsChecked=i==WallpaperIndex()};backgrounds.Items.Add(choice);choice.Click+=delegate{Registry.SetValue(ServerKey,"ChatWallpaper",index);foreach(MenuItem x in backgrounds.Items)x.IsChecked=x==choice;if(wall!=null)wall.Background=Wallpaper(index);};}
        var logout=new MenuItem{Header="退出登录"};logout.Click+=SignOut;menu.Items.Add(logout);
        gear.Click+=delegate{((MenuItem)menu.Items[0]).Visibility=conversations.IsVisible?Visibility.Collapsed:Visibility.Visible;menu.IsOpen=true;};
    }
    void UpdateRequestBadge(Button gear,int count){var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(new TextBlock{Text="⚙",FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=14});if(count>0){var badge=new Border{Background=Brushes.Crimson,CornerRadius=new CornerRadius(8),Padding=new Thickness(4,1,4,1),Margin=new Thickness(3,0,0,0),Child=new TextBlock{Text=count>99?"99+":count.ToString(),Foreground=Brushes.White,FontSize=10,FontWeight=FontWeights.Bold}};row.Children.Add(badge);}gear.Content=row;}
    void SwitchPage(bool settings){chatPages.Visibility=settings?Visibility.Visible:Visibility.Collapsed;conversations.Visibility=settings?Visibility.Collapsed:Visibility.Visible;var portrait=(FrameworkElement)w.FindName("Portrait");portrait.Cursor=settings?System.Windows.Input.Cursors.Hand:null;portrait.ToolTip=settings?"点击返回聊天":null;RefreshUnread();info.Text="";}
    void ShowProfile(){((System.Windows.Shapes.Rectangle)w.FindName("Portrait")).Fill=new ImageBrush(myProfile.PortraitImage){Stretch=Stretch.Uniform};((TextBlock)w.FindName("NickTitle")).Visibility=Visibility.Collapsed;((TextBlock)w.FindName("Subtitle")).Text="";}
    Border wall;
    static int WallpaperIndex(){var n=Registry.GetValue(ServerKey,"ChatWallpaper",0);return n is int&&(int)n>=0&&(int)n<5?(int)n:0;}
    static Brush Wallpaper(int index){
        var bases=new[]{"#FFF7EA","#E9F5FF","#EDF9F1","#F2EFFA","#FFF0F3"};var accents=new[]{"#EEDCC2","#FFFFFF","#CBDFCE","#DDD4EC","#F5CDDA"};
        var motifs=new[]{"M 3,16 C 2,12 7,8 10,8 C 14,8 20,14 17,17 Q 15,19 11,17 Q 4,20 3,16 Z M 0,6 a 2,3 0 1 0 4,0 a 2,3 0 1 0 -4,0 M 6,3 a 2,3 0 1 0 4,0 a 2,3 0 1 0 -4,0 M 12,4 a 2,3 0 1 0 4,0 a 2,3 0 1 0 -4,0 M 17,8 a 2,3 0 1 0 4,0 a 2,3 0 1 0 -4,0","M 0,14 Q -1,8 6,8 C 9,-2 21,0 22,9 Q 31,9 29,16 L 4,17 Z","M 0,16 Q 1,1 20,0 Q 17,17 0,16 Z M 13,22 Q 18,12 29,14 Q 24,25 13,22 Z","M 15,0 A 10,10 0 1 0 22,16 Q 6,17 15,0 Z M 28,0 L 29,4 33,5 29,6 28,10 27,6 23,5 27,4 Z","M 9,12 Q -4,8 3,3 Q 8,1 10,9 Q 6,-4 14,0 Q 20,2 13,10 Q 23,2 23,10 Q 23,14 15,14 Q 26,20 18,22 Q 13,22 11,16 Q 9,27 4,21 Q 1,16 9,12 Z"};
        var color=new BrushConverter();var group=new DrawingGroup();using(var d=group.Open()){d.DrawRectangle((Brush)color.ConvertFromString(bases[index]),null,new Rect(0,0,156,96));var pattern=Geometry.Parse(motifs[index]);var ink=(Brush)color.ConvertFromString(accents[index]);foreach(var p in new[]{new Point(14,12),new Point(93,58)}){d.PushTransform(new TranslateTransform(p.X,p.Y));d.DrawGeometry(ink,null,pattern);d.Pop();}}
        var brush=new DrawingBrush(group){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,156,96)};brush.Freeze();return brush;
    }
    static string MakePortrait(string path){
        using(var stream=File.OpenRead(path)){if(stream.Length>12*1024*1024)throw new Exception("请选择 12 MB 以内的图片。");var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];int width=frame.PixelWidth,height=frame.PixelHeight;if((long)width*height>40000000)throw new Exception("图片尺寸太大，请裁剪后再试。");int side=Math.Min(width,height);var crop=new CroppedBitmap(frame,new Int32Rect((width-side)/2,(height-side)/2,side,side));var visual=new DrawingVisual();RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);using(var d=visual.RenderOpen())d.DrawImage(crop,new Rect(0,0,96,96));var bitmap=new RenderTargetBitmap(96,96,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var output=new MemoryStream()){encoder.Save(output);return Convert.ToBase64String(output.ToArray());}}
    }
    void ProfilePage(){var grid=new Grid{Margin=new Thickness(8)};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(165)});grid.ColumnDefinitions.Add(new ColumnDefinition());chatPages.Items.Add(new TabItem{Header="个人资料",Content=grid});var parent=panel;
        var identity=new StackPanel();var tile=new Border{Child=identity,Padding=new Thickness(12),Margin=new Thickness(0,0,15,0),CornerRadius=new CornerRadius(14),VerticalAlignment=VerticalAlignment.Top};tile.SetResourceReference(Border.BackgroundProperty,"ThemeHeader");grid.Children.Add(tile);
        var preview=new Image{Source=myProfile.PortraitImage,Width=72,Height=72,Margin=new Thickness(0,4,0,8)};identity.Children.Add(preview);var display=new TextBlock{Text=myProfile.nick,TextAlignment=TextAlignment.Center,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap};identity.Children.Add(display);identity.Children.Add(new TextBlock{Text="账号："+me,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,8)});
        panel=new StackPanel();Grid.SetColumn(panel,1);grid.Children.Add(panel);panel.Children.Add(new TextBlock{Text="选择头像",FontSize=16,FontWeight=FontWeights.Bold});var faces=new WrapPanel();panel.Children.Add(faces);var choices=new List<RadioButton>();string photo=myProfile.photo;int selected=myProfile.avatar;
        for(int i=0;i<Faces.Length;i++){
            var card=new StackPanel();card.Children.Add(new Image{Source=CatAvatars.Get(i),Width=46,Height=46});card.Children.Add(new TextBlock{Text=Faces[i],FontSize=12,HorizontalAlignment=HorizontalAlignment.Center});
            var face=new RadioButton{Content=card,ToolTip=Faces[i],VerticalContentAlignment=VerticalAlignment.Center,IsChecked=photo==null&&selected==i,Margin=new Thickness(0,2,10,6)};int id=i;face.Checked+=delegate{selected=id;photo=null;preview.Source=CatAvatars.Get(id);};System.Windows.Automation.AutomationProperties.SetName(face,Faces[i]);choices.Add(face);faces.Children.Add(face);
        }
        Btn(identity,"从本地选图…",delegate{var file=new OpenFileDialog{Filter="图片|*.png;*.jpg;*.jpeg;*.bmp",Title="选择头像（自动居中裁剪）"};if(file.ShowDialog(w)==true){var data=MakePortrait(file.FileName);preview.Source=new Profile{photo=data}.PortraitImage;photo=data;foreach(var c in choices)c.IsChecked=false;}return Task.FromResult(0);});
        var nick=Field("昵称",myProfile.nick);nick.MaxLength=24;var bio=Field("个性签名",myProfile.bio??"");bio.MaxLength=80;var actions=Row();actions.HorizontalAlignment=HorizontalAlignment.Right;Btn(actions,"保存个人资料",async delegate{if(string.IsNullOrWhiteSpace(nick.Text))throw new Exception("请填写昵称。");var session=token;var r=await Api(photo==null&&myProfile.revision==null?"profile":"profile_photo",new{nick=nick.Text.Trim(),bio=bio.Text.Trim(),avatar=selected,photo=photo??""});if(token!=session)return;myProfile=r.profile;display.Text=myProfile.nick;if(rememberSession)SaveSession();ShowProfile();info.Text="个人资料已保存";});panel=parent;}
    void Chat(){bootstrapped=false;after=baseline;Page("当前账号 · "+me);ShowProfile();((Button)w.FindName("Gear")).Visibility=Visibility.Visible;
        var status=(Button)w.FindName("PresenceButton");status.Click-=PresenceMenu;status.Click+=PresenceMenu;status.Visibility=Visibility.Visible;manualPresence="online";UpdatePresence();
        chatPages=new TabControl {BorderThickness=new Thickness(0),Padding=new Thickness(8)};chatPages.SetResourceReference(Control.BackgroundProperty,"ThemeSurface");panel.Children.Add(chatPages);
        var columns=conversations=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(190)});columns.ColumnDefinitions.Add(new ColumnDefinition());((Border)w.FindName("ChatHost")).Child=columns;ProfilePage();SwitchPage(false);
        panel=new StackPanel {Margin=new Thickness(8)};chatPages.Items.Add(new TabItem{Header="好友管理",Content=panel});panel.Children.Add(new TextBlock{Text="好友管理",FontWeight=FontWeights.Bold});var add=Field("好友账号","");var row=Row();Btn(row,"发送申请",async delegate{await Api("request",new{peer=add.Text.Trim()});add.Clear();await Sync();});pending=new TextBlock {TextWrapping=TextWrapping.Wrap};panel.Children.Add(pending);requests=new ComboBox {ToolTip="收到的好友申请"};panel.Children.Add(requests);var rr=Row();foreach(var a in new[]{"accept","decline"}){var op=a;Btn(rr,op=="accept"?"同意申请":"拒绝申请",async delegate{var p=requests.SelectedItem as string;if(p==null)throw new Exception("当前没有选中的申请。");await Api(op,new{peer=p});await Sync();});}
        var sidebar=new DockPanel{Margin=new Thickness(0,0,12,0)};columns.Children.Add(sidebar);panel=new StackPanel();DockPanel.SetDock(panel,Dock.Top);sidebar.Children.Add(panel);AddGroupTools(panel);
        panel.Children.Add(new TextBlock{Text="最近会话",FontWeight=FontWeights.Bold,Margin=new Thickness(0,8,0,3)});friends=new ListBox {BorderThickness=new Thickness(0),Background=Brushes.Transparent,HorizontalContentAlignment=HorizontalAlignment.Stretch,ItemTemplate=(DataTemplate)w.FindResource("FriendRow")};ScrollViewer.SetHorizontalScrollBarVisibility(friends,ScrollBarVisibility.Disabled);sidebar.Children.Add(friends);friends.Resources[typeof(ScrollBar)]=w.FindResource("CatScroll");
        var right=new DockPanel();Grid.SetColumn(right,1);columns.Children.Add(right);panel=new StackPanel();DockPanel.SetDock(panel,Dock.Top);right.Children.Add(panel);conversation=new TextBlock{FontWeight=FontWeights.Bold,TextTrimming=TextTrimming.CharacterEllipsis};panel.Children.Add(conversation);detailsLine=new TextBlock{FontSize=12,Foreground=Brushes.DimGray,TextTrimming=TextTrimming.CharacterEllipsis};panel.Children.Add(detailsLine);
        panel=new StackPanel();DockPanel.SetDock(panel,Dock.Bottom);right.Children.Add(panel);
        lines=new StackPanel();log=new ScrollViewer {Content=lines,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};log.Resources[typeof(ScrollBar)]=w.FindResource("CatScroll");wall=new Border{Child=log,Background=Wallpaper(WallpaperIndex()),CornerRadius=new CornerRadius(12),Padding=new Thickness(8),Margin=new Thickness(0,5,0,6)};right.Children.Add(wall);
        InitTools();var toolbar=new DockPanel();panel.Children.Add(toolbar);var historyTools=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(historyTools,Dock.Right);toolbar.Children.Add(historyTools);AddHistoryDrawer(historyTools);
        var tools=new StackPanel{Orientation=Orientation.Horizontal};toolbar.Children.Add(tools);AddStickerPicker(tools);conversation.MouseLeftButtonUp+=async delegate{var room=friends.SelectedItem as Friend;if(room==null||room.members==null)return;try{await RoomDialog(room);}catch(Exception ex){info.Text=ex.Message;}};
        ShowLog();draft=new TextBox{MinHeight=40,MaxLength=2000,Padding=new Thickness(4),Margin=new Thickness(0,1,0,4)};System.Windows.Automation.AutomationProperties.SetName(draft,"消息输入框");panel.Children.Add(draft);AttachMentions(draft);
        friends.SelectionChanged+=delegate{if(!sorting)ChangePeer();};row=Row();row.HorizontalAlignment=HorizontalAlignment.Right;foreach(var v in new[]{"shake","send"}){var op=v;var button=Btn(row,op=="send"?"发送":"抖一抖",async delegate {var p=Selected();if(p==null)throw new Exception("请先选中好友。");var body=draft.Text;if(op=="send"&&string.IsNullOrWhiteSpace(body))return;if(op=="send")draft.Clear();await QueueSend(op,p,op=="shake"?"":body);},op!="shake");
            if(op=="send"){button.Background=new SolidColorBrush(Color.FromRgb(42,111,95));button.Foreground=Brushes.White;button.FontWeight=FontWeights.Bold;}
            else{
                button.Background=new SolidColorBrush(Color.FromRgb(229,244,237));button.Foreground=new SolidColorBrush(Color.FromRgb(48,91,78));
                var label=new StackPanel{Orientation=Orientation.Horizontal};
                var bell=new System.Windows.Shapes.Path{Width=15,Height=15,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0),Stroke=button.Foreground,StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Data=Geometry.Parse("M 4,12 Q 6,10 6,7 C 6,1 14,1 14,7 Q 14,10 16,12 Z M 8,15 Q 10,17 12,15 M 2,5 L 1,8 M 18,5 L 19,8")};
                label.Children.Add(bell);label.Children.Add(new TextBlock{Text="抖一抖",VerticalAlignment=VerticalAlignment.Center});button.Content=label;System.Windows.Automation.AutomationProperties.SetName(button,"抖一抖");
            }
            if(op=="shake"){shakeButton=button;shakeHint=new TextBlock{Text=ShakeTooFast,Foreground=Brushes.Teal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0),Visibility=Visibility.Collapsed};row.Children.Insert(0,shakeHint);shakeHintTimer=new DispatcherTimer();shakeHintTimer.Tick+=delegate{HideShakeHint();};}
            if(op=="send"){button.ToolTip="按 Enter 发送";draft.ToolTip="Ctrl+V 粘贴截图";draft.PreviewKeyDown+=PasteImage;draft.KeyDown+=(s,e)=>{if(e.Key!=System.Windows.Input.Key.Enter || System.Windows.Input.Keyboard.Modifiers!=System.Windows.Input.ModifierKeys.None)return;e.Handled=true;if(!e.IsRepeat && button.IsEnabled && !string.IsNullOrWhiteSpace(draft.Text))button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};}
        }}
    static readonly string[] Stickers=("贴贴 收到 晚安 加油 早安 谢谢 抱抱 干杯 庆祝 撒花 害羞 心动 疑惑 震惊 委屈 生气 偷笑 摸鱼 开饭 喝茶 "+
        "点赞 思考 拜拜 辛苦啦 欢迎 好久不见 在吗 来啦 没问题 好耶 别急 等我 对不起 原谅你 同意 不行 保密 听你的 交给我 明天见 "+
        "开心 得意 期待 感动 满足 惊喜 傲娇 紧张 发呆 好奇 心虚 无语 尴尬 羡慕 崩溃 困困 放空 淡定 无辜 笑哭 "+
        "晒太阳 看月亮 看书 听歌 追剧 打游戏 画画 拍照 收快递 睡午觉 吃西瓜 吃蛋糕 喝奶茶 啃饼干 吃火锅 吃寿司 吃布丁 吃草莓 吃面 喝果汁 "+
        "蹦蹦 摇尾巴 爱心扑通 转圈圈 招财猫 开心跳 摇头晃脑 亲亲 起舞 挥爪 欢呼扭扭 点点头 打气 揉揉脸 打滚 踩奶 左右摇 音浪 心花怒放 谢幕").Split(' ');
    static readonly string[] StickerMarks=("♥ ✓ Zz ★ ☀ 🎁 🫂 🥂 🎉 🌸 ☺ 💕 ? ! 💧 💢 🤭 🐟 🍚 🍵 "+
        "👍 … 👋 ☕ ✿ ✨ ? 🐾 OK ♪ ⌛ ⏳ ♡ ♥ ✓ × 🔒 ♬ ★ ☾ "+
        "☀ ♛ ☆ ♡ ☺ 🎈 ♕ ! … ? 汗 — 囧 ☆ ⚡ Zz ☁ ○ ♡ 😂 "+
        "☀ ☾ 📖 ♫ 📺 🎮 🎨 📷 📦 Zz 🍉 🍰 🧋 🍪 🍲 🍣 🍮 🍓 🍜 🧃 "+
        "↑ ≈ ♥ ✧ ¥ ↑ ♪ ♡ ♫ 👋 ★ ✓ ⚡ ☺ ↻ 🐾 ↔ ♫ 🌸 ✿").Split(' ');
    static string StickerCode(string label){return "[秒秒喵·"+label+"]";}
    async void PasteImage(object sender,KeyEventArgs e){
        if(e.Key!=Key.V || Keyboard.Modifiers!=ModifierKeys.Control)return;
        try{
            if(!Clipboard.ContainsImage())return;
            e.Handled=true;if(e.IsRepeat)return;
            var peer=Selected();var session=token;if(peer==null)throw new Exception("请先选中好友。");
            var source=Clipboard.GetImage();if(source==null)throw new Exception("无法读取剪贴板图片，请重新截图。");
            string body=null;BitmapSource scaled=source;
            for(double scale=Math.Min(1,1600.0/Math.Max(source.PixelWidth,source.PixelHeight));;scale*=0.72){
                scaled=scale==1?source:new TransformedBitmap(source,new ScaleTransform(scale,scale));
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(scaled));
                using(var stream=new MemoryStream()){encoder.Save(stream);if(stream.Length<=1048576){body=Convert.ToBase64String(stream.ToArray());break;}}
            }
            var content=new StackPanel{Margin=new Thickness(12)};
            var dialog=ToolWindow("发送图片给 "+peer,content,360,double.NaN);dialog.SizeToContent=SizeToContent.Height;
            content.Children.Add(new Image{Source=scaled,MaxHeight=230,Stretch=Stretch.Uniform});
            dialog.Resources[typeof(Button)]=w.FindResource(typeof(Button));
            dialog.FontFamily=w.FontFamily;dialog.FontSize=w.FontSize;
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};content.Children.Add(buttons);
            var cancel=new Button{Content="取消",IsCancel=true,Margin=new Thickness(0,0,8,0)};var send=new Button{Content="发送图片",IsDefault=true};buttons.Children.Add(cancel);buttons.Children.Add(send);send.Click+=delegate{dialog.DialogResult=true;};
            if(dialog.ShowDialog()!=true || token!=session)return;
            await QueueSend("image",peer,body);
        }catch(Exception ex){info.Text="图片未发送："+ex.Message;}
    }
    readonly System.Threading.SemaphoreSlim previewSlots=new System.Threading.SemaphoreSlim(3);
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Msg,Task<BitmapSource>> previews=new System.Runtime.CompilerServices.ConditionalWeakTable<Msg,Task<BitmapSource>>();
    async Task<BitmapSource> FetchPreview(Msg m,string session){await previewSlots.WaitAsync();try{if(token!=session||Peer(m)!=Selected())throw new OperationCanceledException();var r=await Api("attachment",new{id=m.id});if(token!=session)throw new OperationCanceledException();return await Task.Run<BitmapSource>(delegate{using(var stream=new MemoryStream(Convert.FromBase64String(r.image))){var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.DecodePixelWidth=265;pic.StreamSource=stream;pic.EndInit();pic.Freeze();return pic;}});}finally{previewSlots.Release();}}
    FrameworkElement LiveImage(Msg m){var session=token;var host=new ContentControl{Content=new TextBlock{Text="图片加载中…"}};bool waiting=false;
        Action load=async delegate{if(waiting||!host.IsVisible||session!=token)return;waiting=true;Task<BitmapSource> task=null;try{task=previews.GetValue(m,key=>FetchPreview(key,session));var thumb=await task;if(token!=session)return;var open=(Button)MessageContent(m,true);open.Content=new Image{Source=thumb,MaxWidth=265,MaxHeight=190,Stretch=Stretch.Uniform};open.Padding=new Thickness(0);open.ToolTip="查看大图";bool atEnd=log.ScrollableHeight-log.VerticalOffset<2;host.Content=open;if(atEnd&&host.IsVisible)log.ScrollToEnd();}catch(Exception){Task<BitmapSource> cached;if(previews.TryGetValue(m,out cached)&&cached==task)previews.Remove(m);if(session==token)host.Content=MessageContent(m,true);}finally{waiting=false;}};
        host.IsVisibleChanged+=delegate{if(host.Content is TextBlock)load();};return host;}
    FrameworkElement MessageContent(Msg m,bool archive=false){
        if(!archive&&m.kind=="image"&&m.body==null)return LiveImage(m);
        if(m.kind=="image"&&m.body==null){var load=new Button{Content="查看图片",ToolTip="点击加载原图"};var session=token;load.Click+=async delegate{if(session!=token)return;load.IsEnabled=false;try{var r=await Api("attachment",new{id=m.id});if(session==token&&!string.IsNullOrEmpty(r.image)){var image=new Msg{kind="image",body=r.image};ViewImage(image);}}catch(Exception ex){info.Text=ex.Message;}finally{load.IsEnabled=true;}};return load;}
        if(m.kind=="send"&&m.body!=null&&m.body.StartsWith("[秒秒喵·",StringComparison.Ordinal)){int index=Array.FindIndex(Stickers,s=>StickerCode(s)==m.body);if(index>=0)return Sticker(index);}
        if(m.kind=="image")try{
            using(var stream=new MemoryStream(Convert.FromBase64String(m.body))){
                var picture=new BitmapImage();picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;picture.DecodePixelWidth=265;picture.StreamSource=stream;picture.EndInit();picture.Freeze();
                var thumb=new Image{Source=picture,MaxWidth=265,MaxHeight=190,Stretch=Stretch.Uniform,Cursor=Cursors.Hand,ToolTip="??????"};thumb.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;ViewImage(m);};return thumb;
            }
        }catch(Exception){return new TextBlock{Text="[图片无法显示]"};}
        return new TextBlock{Text=m.kind=="shake"?"抖了一下喵喵":m.body,TextWrapping=TextWrapping.Wrap};
    }
    FrameworkElement Sticker(int i){
        var group=new StackPanel();var picture=new Grid{Width=33,Height=25};group.Children.Add(picture);
        var catFace=new Image{Width=22,Height=22,Source=CatAvatars.Get(i%6),RenderTransformOrigin=new Point(.5,.65)};picture.Children.Add(catFace);
        if(i>=80){var motion=new TransformGroup();var tilt=new RotateTransform();var lift=new TranslateTransform();var pulse=new ScaleTransform(1,1);motion.Children.Add(pulse);motion.Children.Add(tilt);motion.Children.Add(lift);catFace.RenderTransform=motion;
            var anim=new DoubleAnimation{From=i%3==0?-15:i%3==1?0:.82,To=i%3==0?15:i%3==1?-4:1.12,Duration=TimeSpan.FromMilliseconds(300+i%4*80),AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
            Animatable target=i%3==0?(Animatable)tilt:i%3==1?(Animatable)lift:pulse;var property=i%3==0?RotateTransform.AngleProperty:i%3==1?TranslateTransform.YProperty:ScaleTransform.ScaleYProperty;
            catFace.IsVisibleChanged+=delegate{target.BeginAnimation(property,catFace.IsVisible?anim:null);};}
        picture.Children.Add(new TextBlock{Text=StickerMarks[i],FontFamily=new FontFamily("Segoe UI Emoji, Segoe UI Symbol"),FontWeight=FontWeights.Bold,FontSize=11,Foreground=new[]{Brushes.Crimson,Brushes.Teal,Brushes.SlateBlue,Brushes.DarkOrange}[i%4],HorizontalAlignment=HorizontalAlignment.Right});group.Children.Add(new TextBlock{Text=Stickers[i],FontSize=11,TextAlignment=TextAlignment.Center});return group;
    }
    void AddStickerPicker(StackPanel row){var button=new Button{Content=new Image{Source=CatAvatars.Get(3),Width=22,Height=22},Padding=new Thickness(5,2,5,2),Margin=new Thickness(0,3,5,3),ToolTip="喵喵表情"};System.Windows.Automation.AutomationProperties.SetName(button,"喵喵表情");row.Children.Add(button);
        var layout=new StackPanel{Width=280};var tabs=new UniformGrid{Columns=5};layout.Children.Add(tabs);var items=new UniformGrid{Columns=5};layout.Children.Add(items);
        var shell=new Border{BorderBrush=Brushes.BurlyWood,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(5),Child=layout};shell.SetResourceReference(Border.BackgroundProperty,"ThemeSurface");
        var pop=new Popup{PlacementTarget=button,Placement=PlacementMode.Top,StaysOpen=true,AllowsTransparency=true,Child=shell};
        Action<int> page=delegate(int n){items.Children.Clear();for(int t=0;t<tabs.Children.Count;t++)((Button)tabs.Children[t]).FontWeight=t==n?FontWeights.Bold:FontWeights.Normal;
            for(int i=n*20;i<(n+1)*20;i++){string code=StickerCode(Stickers[i]);var choice=new Button{Content=Sticker(i),Padding=new Thickness(3,2,3,2),Margin=new Thickness(1),ToolTip="发送："+Stickers[i]};items.Children.Add(choice);choice.Click+=async delegate{var peer=Selected();pop.IsOpen=false;if(peer==null)return;try{await QueueSend("send",peer,code);}catch(Exception ex){info.Text=ex.Message;}};}};
        foreach(string name in new[]{"常用","招呼","心情","日常","动态"}){int n=tabs.Children.Count;var tab=new Button{Content=name,Padding=new Thickness(6,3,6,3),Margin=new Thickness(1)};tabs.Children.Add(tab);tab.Click+=delegate{page(n);};}
        MouseButtonEventHandler outside=delegate{if(!button.IsMouseOver&&!shell.IsMouseOver)pop.IsOpen=false;};EventHandler inactive=delegate{pop.IsOpen=false;};
        pop.Opened+=delegate{w.PreviewMouseDown+=outside;w.Deactivated+=inactive;};pop.Closed+=delegate{w.PreviewMouseDown-=outside;w.Deactivated-=inactive;};button.IsVisibleChanged+=delegate{if(!button.IsVisible)pop.IsOpen=false;};
        button.Click+=delegate{if(pop.IsOpen){pop.IsOpen=false;return;}if(Selected()==null){info.Text="请先选中好友。";return;}if(items.Children.Count==0)page(0);pop.IsOpen=true;};}
    IEnumerable<Msg> RecentMessages(string peer){
        var latest=new Stack<Msg>(50);
        foreach(var source in new[]{outbox,history})for(int i=source.Count-1;i>=0&&latest.Count<50;i--)if(Peer(source[i])==peer)latest.Push(source[i]);
        return latest;
    }
    void ShowLog(){var p=Selected();var friend=friends.SelectedItem as Friend;conversation.Text=friend==null?"会话":friend.DisplayName;detailsLine.Visibility=friend==null?Visibility.Collapsed:Visibility.Visible;SetDetails(friend);lines.Children.Clear();if(refreshDrawer!=null)refreshDrawer();
        long? previous=null;
        foreach(var m in RecentMessages(p)){
            if(previous.HasValue && m.ts-previous.Value>5*60){
                var divider=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,8),IsHitTestVisible=false};
                var caption=new TextBlock{Text="以下为新消息",FontSize=12,Foreground=Brushes.Gray,Margin=new Thickness(10,0,10,0)};
                divider.Children.Add(new Border{Width=40,Height=1,VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Silver});divider.Children.Add(caption);
                divider.Children.Add(new Border{Width=40,Height=1,VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Silver});lines.Children.Add(divider);
            }
            previous=m.ts;
            bool mine=m.src==me;var group=new StackPanel();group.Children.Add(new TextBlock{Text=m.src+" · "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(m.ts).ToLocalTime().ToString("MM-dd HH:mm:ss"),FontSize=11,Foreground=Brushes.DimGray});int i=m.kind=="send"?Array.FindIndex(Stickers,s=>StickerCode(s)==m.body || "[秒秒\u732b·"+s+"]"==m.body):-1;group.Children.Add(i>=0?Sticker(i):MessageContent(m));var bubble=new Border{Child=group,MaxWidth=285,HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left,CornerRadius=new CornerRadius(11),Background=mine?new SolidColorBrush(Color.FromRgb(205,235,222)):Brushes.Bisque,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,3,0,3)};Decorate(m,group,bubble);lines.Children.Add(WithFailureIndicator(m,bubble));}if(lines.Children.Count==0)lines.Children.Add(new TextBlock{Text=p==null?"在左侧选择喵友，或到「聊天设置」添加好友。":"和 "+p+" 打个招呼吧。",TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Foreground=Brushes.Gray,Margin=new Thickness(0,62,0,0)});log.ScrollToEnd();}
    readonly Queue<string> shakeNames=new Queue<string>();
    bool showingShake;
    public event Action ShakeStarting;
    public event Action MessageArrived;
    bool focusMode; Popup activeShake;DispatcherTimer shakeHold;
    public void SetFocusMode(bool active){focusMode=active;if(active){CloseNote();shakeNames.Clear();if(shakeHold!=null)shakeHold.Stop();if(activeShake!=null)activeShake.IsOpen=false;activeShake=null;showingShake=false;cat.BeginAnimation(Canvas.LeftProperty,null);}RefreshUnread();}
    public bool ShakeVisible {get{return showingShake;}}
    static DoubleAnimation Jiggle(){return new DoubleAnimation(-6,6,TimeSpan.FromMilliseconds(65)){AutoReverse=true,RepeatBehavior=new RepeatBehavior(5),FillBehavior=FillBehavior.Stop};}
    void ShakeWindow(){var motion=Jiggle();motion.IsAdditive=true;w.BeginAnimation(Window.LeftProperty,motion);}
    void ReceiveShake(string sender){
        if(w.IsActive && w.IsVisible && w.WindowState!=WindowState.Minimized && conversations.IsVisible && Selected()==sender){
            ShakeWindow();return;
        }
        shakeNames.Enqueue(sender);ShowCatShake();
    }
    void ShowCatShake(){
        if(showingShake || shakeNames.Count==0 || !owner.IsVisible)return;
        showingShake=true;if(ShakeStarting!=null)ShakeStarting();var name=shakeNames.Dequeue();
        var motion=Jiggle();motion.IsAdditive=true;cat.BeginAnimation(Canvas.LeftProperty,motion);
        var popup=new System.Windows.Controls.Primitives.Popup {PlacementTarget=cat,Placement=System.Windows.Controls.Primitives.PlacementMode.Top,AllowsTransparency=true,IsHitTestVisible=false,Child=new Border {CornerRadius=new CornerRadius(12),BorderBrush=Brushes.Sienna,BorderThickness=new Thickness(2),Background=Brushes.Cornsilk,Padding=new Thickness(9,5,9,5),Child=new TextBlock {Text=NoticeName(name)+" 抖了你一下",FontFamily=owner.FontFamily,Foreground=Brushes.SaddleBrown,MaxWidth=225,TextWrapping=TextWrapping.Wrap}}};
        ((FrameworkElement)popup.Child).SetResourceReference(UIElement.OpacityProperty,"DesktopBubbleOpacity");activeShake=popup;popup.IsOpen=true;var hold=shakeHold=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3)};hold.Tick+=delegate{hold.Stop();popup.IsOpen=false;activeShake=null;showingShake=false;ShowCatShake();};hold.Start();
    }
    async Task Sync(){
        if(token==null||polling)return;var session=token;polling=true;
        try{var r=await Api("sync",new{after=after,rooms=true,compact=true,go=true,bootstrap=!bootstrapped,presence=UpdatePresence(),known_portraits=roster.Where(x=>x.photo!=null).ToDictionary(x=>x.name,x=>x.revision)});if(token!=session)return;
            UpdateRequestBadge((Button)w.FindName("Gear"),r.requests==null?0:r.requests.Length);
            if(r.previews==null)throw new Exception("请更新并重启聊天服务以使用分页聊天记录。");if(!bootstrapped){foreach(var m in r.previews)recent[Peer(m)]=m;bootstrapped=true;}
            var online=r.friends.Where(f=>f.online).Select(f=>f.name).ToArray();
            if(GameSync!=null)GameSync(r.game,online);
            if(GoSync!=null)GoSync(r.go_supported,r.go,online);
            var cached=roster.Where(x=>x.photo!=null).ToDictionary(x=>x.name);foreach(var f in r.friends.Concat(r.rooms??new Friend[0])){Friend old;if(f.photo==null&&f.revision!=null&&cached.TryGetValue(f.name,out old)&&old.revision==f.revision){f.photo=old.photo;f.decoded=old.decoded;}}
            var next=r.friends.Concat(r.rooms??new Friend[0]).ToArray();bool changed=!roster.Select(RosterKey).SequenceEqual(next.Select(RosterKey));roster=next;
            if(!requests.Items.Cast<string>().SequenceEqual(r.requests)){var prev=requests.SelectedItem as string;requests.ItemsSource=r.requests;requests.SelectedItem=r.requests.Contains(prev)?prev:r.requests.FirstOrDefault();}
            pending.Text="收到申请："+r.requests.Length+(r.pending.Length==0?"":" · 等待同意："+string.Join("、",r.pending));
            foreach(var m in r.messages){Received(m);Msg previous;if(!recent.TryGetValue(Peer(m),out previous)||previous.id<m.id)recent[Peer(m)]=m;after=m.id;if(m.src==me||m.id<=baseline)continue;RememberIncoming(m);
                if(focusMode)continue;if(MessageArrived!=null&&(!muted.Contains(Peer(m))||MentionsMe(m)))MessageArrived();if(m.kind=="shake"){if(!muted.Contains(m.src)&&DateTime.UtcNow.Subtract(new DateTime(1970,1,1).AddSeconds(m.ts)).TotalSeconds<30)ReceiveShake(m.src);}else NotifyCat(m);
            }
            if(changed||r.messages.Length>0){SortRecent();ShowLog();GroupControls();}RefreshUnread();if(r.messages.Length>0&&rememberSession&&after>baseline)SaveSession();if(info.Text.StartsWith("连接中断"))ShowReconnected();
        }catch(Exception ex){if(token==session){info.Text="连接中断，正在重试："+ex.Message;if(GoSync!=null)GoSync(null,null,null);}}finally{polling=false;}}
    int reconnectNotice;
    async void ShowReconnected(){const string message="已重新连接";var label=info;int notice=++reconnectNotice;label.Text=message;await Task.Delay(2000);if(notice==reconnectNotice&&label==info&&label.Text==message)label.Text="";}
    static string RosterKey(Friend f){return f.ToString()+"\n"+(f.photo!=null?f.revision:"")+"\n"+string.Join("、",(f.members??new string[0]).Select(x=>MemberLabel(f,x)));}
}
