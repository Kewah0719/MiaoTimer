using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

sealed class GomokuState {
    public int id {get;set;} public int rev {get;set;} public string black {get;set;} public string white {get;set;} public string state {get;set;} public int[] moves {get;set;}
}

sealed class CatGames {
    readonly Window owner; readonly CatChat chat; readonly MenuItem entry;
    readonly GoOnline goOnline;
    Window w; Canvas board; int mode; bool busy; string account; string[] peers=new string[0]; GomokuState game;
    GoRoom goRoom; GoGame goMatch=new GoGame(9); Button activeCard,goCard; int notifiedGoInvite;
    readonly List<int>[] local={new List<int>(),new List<int>()};readonly string[] outcome={"",""};
    static readonly int[,] dirs={{1,0},{0,1},{1,1},{1,-1}};
    public CatGames(Window owner,CatChat chat,ContextMenu menu){this.owner=owner;this.chat=chat;entry=new MenuItem{Header="喵喵游戏"};menu.Items.Add(entry);entry.Click+=delegate{Open();};chat.GameSync+=Sync;goOnline=new GoOnline(chat);goOnline.Changed+=GoUpdated;owner.Closed+=delegate{if(w!=null)w.Close();};}
    T Get<T>(string id) where T:FrameworkElement{return (T)w.FindName(id);}
    bool Incoming {get{return game!=null && game.state=="invite" && game.white==account;}}
    static Visibility Vis(bool show){return show?Visibility.Visible:Visibility.Collapsed;}
    void Sync(GomokuState latest,string[] online){bool changed=account!=chat.PlayerName;if(changed){account=chat.PlayerName;game=null;}bool peersChanged=!online.SequenceEqual(peers);peers=online;
        bool newer=latest!=null&&(game==null||latest.id>game.id||(latest.id==game.id&&latest.rev>game.rev));if(newer)game=latest;
        UpdateInvitations();
        if(newer && Incoming){System.Media.SystemSounds.Asterisk.Play();if(w==null){mode=2;Open();}else if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;}
        if(w!=null && (changed||newer||peersChanged)){UpdatePeers();Render();}}
    void GoUpdated(){
        int id=goOnline.Incoming?goOnline.Game.id:0;
        bool notify=id!=0&&id!=notifiedGoInvite;notifiedGoInvite=id;
        if(notify){
            System.Media.SystemSounds.Asterisk.Play();
            if(w==null)Open();else if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
        }
        UpdateInvitations();
        if(goRoom!=null)goRoom.OnlineChanged();
    }
    void UpdateInvitations(){
        entry.Header=Incoming||goOnline.Incoming?"喵喵游戏 · 对局邀请":"喵喵游戏";
        if(w==null)return;
        var banner=Get<Button>("InviteBanner");banner.Visibility=Vis(Incoming);
        if(Incoming)banner.Content=game.black+" 邀请你玩五子棋 · 查看";
        banner=Get<Button>("GoInviteBanner");banner.Visibility=Vis(goOnline.Incoming);
        if(goOnline.Incoming)banner.Content=goOnline.Game.black+" 邀请你下围棋 · "+goOnline.Game.size+" 路";
    }
    void UpdatePeers(){var box=Get<ComboBox>("Peers");string old=box.SelectedItem as string;box.ItemsSource=peers;box.SelectedItem=peers.Contains(old)?old:peers.FirstOrDefault();}
    FrameworkElement currentRoom;
    void Lobby(){if(currentRoom!=null)currentRoom.Visibility=Visibility.Collapsed;currentRoom=null;Get<FrameworkElement>("Lobby").Visibility=Visibility.Visible;Get<Button>("BackLobby").Visibility=Visibility.Collapsed;Get<TextBlock>("Heading").Text=w.Title="喵喵游戏";FitRoom(false);if(activeCard!=null)activeCard.Focus();}
    void Enter(string title,FrameworkElement room){if(currentRoom!=null)currentRoom.Visibility=Visibility.Collapsed;Get<FrameworkElement>("Lobby").Visibility=Visibility.Collapsed;currentRoom=room;room.Visibility=Visibility.Visible;Get<Button>("BackLobby").Visibility=Visibility.Visible;Get<TextBlock>("Heading").Text=w.Title="喵喵游戏 · "+title;FitRoom(room==Get<ContentControl>("GoRoomHost"));}
    void FitRoom(bool go){
        Rect area=SystemParameters.WorkArea;
        var source=PresentationSource.FromVisual(w);
        if(source!=null){
            var screen=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(w).Handle).WorkingArea;
            var toDip=source.CompositionTarget.TransformFromDevice;
            area=new Rect(toDip.Transform(new Point(screen.Left,screen.Top)),toDip.Transform(new Point(screen.Right,screen.Bottom)));
        }
        double width=Math.Min(go?480:450,area.Width-8),height=Math.Min(go?704:575,area.Height-8);
        double dx=(w.Width-width)/2,dy=(w.Height-height)/2;
        w.Width=width;w.Height=height;
        if(source!=null&&(dx!=0||dy!=0)){
            w.Left=Math.Max(area.Left+4,Math.Min(area.Right-width-4,w.Left+dx));
            w.Top=Math.Max(area.Top+4,Math.Min(area.Bottom-height-4,w.Top+dy));
        }
    }
    static FrameworkElement GameIcon(bool go){
        var tile=new Canvas{Width=44,Height=44};
        int start=go?6:7,end=go?38:37,step=go?8:10;
        for(int p=start;p<=end;p+=step){tile.Children.Add(new Line{X1=p,Y1=start,X2=p,Y2=end,Stroke=Brushes.Peru});tile.Children.Add(new Line{X1=start,Y1=p,X2=end,Y2=p,Stroke=Brushes.Peru});}
        var points=go?new[]{new Point(14,22),new Point(22,22),new Point(22,14),new Point(30,22)}:new[]{new Point(17,17),new Point(27,17),new Point(27,27)};
        double size=go?8:9;
        for(int i=0;i<points.Length;i++){var p=points[i];var stone=new Ellipse{Width=size,Height=size,Fill=i==1?Brushes.Ivory:Brushes.DarkSlateGray,Stroke=Brushes.SaddleBrown};Canvas.SetLeft(stone,p.X-size/2);Canvas.SetTop(stone,p.Y-size/2);tile.Children.Add(stone);}
        return new Border{Child=tile,CornerRadius=new CornerRadius(8),Background=Brushes.Wheat,BorderBrush=Brushes.Sienna,BorderThickness=new Thickness(1)};
    }
    Button AddGame(string title,string description,FrameworkElement icon,Action launch){
        var card=new DockPanel();icon.Margin=new Thickness(0,0,12,0);card.Children.Add(icon);
        var arrow=new TextBlock{Text="›",FontSize=22,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,2,0)};
        DockPanel.SetDock(arrow,Dock.Right);card.Children.Add(arrow);
        var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};labels.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.Bold,FontSize=17});
        labels.Children.Add(new TextBlock{Text=description,Margin=new Thickness(0,4,0,0),FontSize=13,TextWrapping=TextWrapping.Wrap});card.Children.Add(labels);
        var button=new Button{Content=card,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(12),Margin=new Thickness(0,0,2,8)};
        AutomationProperties.SetName(button,title+" · "+description);
        button.Click+=delegate{activeCard=button;launch();};Get<StackPanel>("Catalog").Children.Add(button);
        return button;
    }
    void OpenGo(){
        var host=Get<ContentControl>("GoRoomHost");
        if(goRoom==null){goRoom=new GoRoom(w,goMatch,goOnline);host.Content=goRoom.Root;}
        Enter("围棋",host);goRoom.Focus();
    }
    void Open(){if(w!=null){w.WindowState=WindowState.Normal;Lobby();w.Activate();return;}
        using(var xml=typeof(CatGames).Assembly.GetManifestResourceStream("GameWindow.xaml"))w=(Window)System.Windows.Markup.XamlReader.Load(xml);w.FontFamily=owner.FontFamily;board=Get<Canvas>("Board");
        Get<Rectangle>("Portrait").Fill=new VisualBrush((Visual)owner.FindName("Cat")){Stretch=Stretch.Uniform};Get<FrameworkElement>("Handle").MouseLeftButtonDown+=delegate{w.DragMove();};Get<Button>("CloseGame").Click+=delegate{w.Close();};Get<Button>("Minimize").Click+=delegate{w.WindowState=WindowState.Minimized;};
        var modes=Get<ComboBox>("Mode");modes.SelectedIndex=mode;modes.SelectionChanged+=delegate{mode=modes.SelectedIndex;Render();};
        Action play=delegate{if(Incoming)modes.SelectedIndex=2;Enter("五子棋",Get<FrameworkElement>("GomokuRoom"));};
        AddGame("五子棋","人机对弈  ·  同机双人  ·  好友对弈",GameIcon(false),play);
        goCard=AddGame("围棋","好友对弈  ·  同机双人  ·  9 / 13 / 19 路",GameIcon(true),OpenGo);
        Get<Button>("GoInviteBanner").Click+=delegate{activeCard=goCard;OpenGo();goRoom.OpenInvitation();};
        Get<Button>("InviteBanner").Click+=delegate{play();};Get<Button>("BackLobby").Click+=delegate{Lobby();};
        w.KeyDown+=(s,e)=>{if(e.Key==Key.Escape&&currentRoom!=null){e.Handled=true;Lobby();}};Lobby();
        Get<Button>("NewGame").Click+=delegate{local[mode].Clear();outcome[mode]="";Render();};Get<Button>("Login").Click+=delegate{chat.OpenLogin();};
        Get<Button>("Invite").Click+=async delegate{await Act("invite",new{peer=Get<ComboBox>("Peers").SelectedItem as string});};Get<Button>("Accept").Click+=async delegate{modes.SelectedIndex=2;await Act("accept",new{id=game.id});};Get<Button>("Decline").Click+=async delegate{await Act("decline",new{id=game.id});};Get<Button>("Leave").Click+=async delegate{if(game.state=="playing"&&MessageBox.Show(w,"确定认输并结束这局棋？","喵喵游戏",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;await Act("leave",new{id=game.id});};
        board.MouseLeftButtonDown+=async(s,e)=>{var pt=e.GetPosition(board);int x=(int)Math.Round((pt.X-24)/24),y=(int)Math.Round((pt.Y-24)/24);if(!Inside(x,y))return;int p=y*15+x;if(mode==2){if(!busy&&MyTurn()&&!game.moves.Contains(p))await Act("move",new{id=game.id,rev=game.rev,pos=p});}else{var moves=local[mode];if(outcome[mode]!=""||moves.Contains(p))return;LocalMove(p);if(mode==0&&outcome[0]=="")LocalMove(Computer(moves));Render();}};
        w.Closed+=delegate{if(goRoom!=null)goMatch=goRoom.Match;goRoom=null;activeCard=null;goCard=null;w=null;board=null;currentRoom=null;};UpdatePeers();UpdateInvitations();Render();w.Show();}
    async Task Act(string op,object data){if(busy)return;busy=true;Render();try{var result=await chat.GameAction(op,data);Sync(result,peers);}catch(Exception ex){if(w!=null)MessageBox.Show(w,ex.Message,"喵喵游戏");}finally{busy=false;if(w!=null)Render();}}
    bool MyTurn(){return game!=null&&game.state=="playing"&&(game.moves.Length%2==0?game.black:game.white)==account;}
    static bool Inside(int x,int y){return x>=0&&x<15&&y>=0&&y<15;}
    static int Run(int[] b,int p,int color,int axis){int count=1;for(int sign=-1;sign<=1;sign+=2){int dx=dirs[axis,0]*sign,dy=dirs[axis,1]*sign,x=p%15+dx,y=p/15+dy;while(Inside(x,y)&&b[y*15+x]==color){count++;x+=dx;y+=dy;}}return count;}
    static int[] Cells(IList<int> moves){var b=new int[225];for(int i=0;i<moves.Count;i++)b[moves[i]]=1+i%2;return b;}
    void LocalMove(int p){var m=local[mode];int color=1+m.Count%2;m.Add(p);var b=Cells(m);if(Enumerable.Range(0,4).Any(a=>Run(b,p,color,a)>=5))outcome[mode]=color==1?"黑棋获胜！":"白棋获胜！";else if(m.Count==225)outcome[mode]="平局";}
    static int Computer(List<int> moves){var b=Cells(moves);int best=0,score=-1;for(int p=0;p<225;p++)if(b[p]==0){int value=16-Math.Abs(p%15-7)-Math.Abs(p/15-7);for(int a=0;a<4;a++){int attack=Run(b,p,2,a),block=Run(b,p,1,a);if(attack>=5)return p;value+=block>=5?1000000:block*block*block*8;value+=attack*attack*attack*10;}if(value>score){score=value;best=p;}}return best;}
    void Render(){if(w==null)return;bool net=mode==2,logged=account!=null,pending=game!=null&&game.state=="invite",playing=game!=null&&game.state=="playing";string text;
        Get<Button>("NewGame").Visibility=Vis(!net);Get<FrameworkElement>("OnlineTools").Visibility=Vis(net);Get<Button>("Login").Visibility=Vis(!logged);Get<Button>("Invite").Visibility=Vis(logged);Get<Button>("Invite").IsEnabled=!busy&&!pending&&!playing&&peers.Length>0;
        Get<Button>("Accept").Visibility=Get<Button>("Decline").Visibility=Vis(Incoming);var leave=Get<Button>("Leave");leave.Visibility=Vis(net&&(playing||(pending&&!Incoming)));leave.Content=playing?"认输":"取消邀请";Get<FrameworkElement>("Actions").IsEnabled=!busy;
        Get<TextBlock>("Notice").Text=Incoming?game.black+" 邀请你下一局五子棋。":net?"双方轮流落子 · 无禁手 · 连五或以上获胜":"黑棋先行 · 横、竖或斜向连五子获胜";
        IList<int> moves=net?(IList<int>)(game==null?new int[0]:game.moves):local[mode];
        if(!net)text=outcome[mode]!=""?outcome[mode]:mode==0?"你执黑棋，对战喵喵电脑":"轮到"+(moves.Count%2==0?"黑":"白")+"棋落子";
        else if(!logged)text="登录喵喵聊天后即可邀请好友。";
        else if(game==null)text=peers.Length==0?"暂时没有在线好友。":"选择一位在线喵友开始对弈。";
        else {string result;switch(game.state){case "invite":result=Incoming?"等待你接受":"已发送邀请（5 分钟有效）";break;case "playing":result=MyTurn()?"轮到你落子":"等待对方落子";break;case "expired":result="邀请已过期";break;case "declined":result="邀请已拒绝";break;case "cancelled":result="邀请已取消";break;case "black_won":result="黑棋获胜";break;case "white_won":result="白棋获胜";break;case "black_resigned":result="黑棋认输，白棋获胜";break;case "white_resigned":result="白棋认输，黑棋获胜";break;default:result="平局";break;}text="黑："+game.black+"   白："+game.white+"  ·  "+result;}
        Get<TextBlock>("Status").Text=text;board.Children.Clear();for(int i=0;i<15;i++){double n=24+i*24;Line(n,24,n,360);Line(24,n,360,n);}foreach(int p in new[]{48,56,112,168,176})Dot(p,5,Brushes.SaddleBrown);for(int i=0;i<moves.Count;i++)Dot(moves[i],21,i%2==0?Brushes.DarkSlateGray:Brushes.Ivory);if(moves.Count>0)Dot(moves[moves.Count-1],5,Brushes.Coral);}
    void Line(double x,double y,double xx,double yy){board.Children.Add(new Line{X1=x,Y1=y,X2=xx,Y2=yy,Stroke=Brushes.Peru,IsHitTestVisible=false});}
    void Dot(int p,double d,Brush fill){var dot=new Ellipse{Width=d,Height=d,Fill=fill,Stroke=d>10?Brushes.SaddleBrown:null,IsHitTestVisible=false};Canvas.SetLeft(dot,24+24*(p%15)-d/2);Canvas.SetTop(dot,24+24*(p/15)-d/2);board.Children.Add(dot);}
}
