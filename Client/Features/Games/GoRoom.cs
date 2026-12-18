using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

sealed partial class GoRoom {
    readonly Window window;
    readonly GoBoard board=new GoBoard();
    const string ControlsHint="点击交叉点落子，也可用方向键选择、Enter 或空格落子。";
    object boardKey;
    IGoBoardPosition displayed;
    public FrameworkElement Root { get; private set; }
    public GoGame Match { get; private set; }

    public GoRoom(Window window,GoGame match,GoOnline online){
        this.window=window;Match=match;this.online=online;
        using(var xml=typeof(GoRoom).Assembly.GetManifestResourceStream("GoRoom.xaml"))Root=(FrameworkElement)XamlReader.Load(xml);
        Get<Border>("GoBoardSurface").Child=board;
        board.PointChosen+=async point=>{if(Network)await ChooseOnline(point);else ChoosePoint(point);};
        board.PointFocused+=ShowPoint;
        Get<Button>("GoRules").Click+=delegate{ShowRules();};
        Get<Button>("GoNewGame").Click+=delegate{NewGame();};
        Get<Button>("GoUndo").Click+=delegate{Match.Undo();Render("已撤回上一手。");board.Focus();};
        Get<Button>("GoPass").Click+=async delegate{
            if(Network){if(await UpdateOnline("pass"))Focus();return;}
            string color=ColorName(Match.Player);Match.Pass();
            Render(Match.Phase==GoPhase.Counting?null:color+"停一手；双方连续停一手后开始数子。");board.Focus();
        };
        Get<Button>("GoResume").Click+=async delegate{
            if(Network){if(await UpdateOnline("resume"))Focus();return;}
            Match.Resume();Render("已继续对局，死子标记已清除。");board.Focus();
        };
        Get<Button>("GoConfirmScore").Click+=async delegate{
            if(Network){if(await UpdateOnline("confirm"))Focus();return;}
            Match.Finish();Render();Get<Button>("GoNewGame").Focus();
        };
        WireOnline();
        OnlineChanged();
    }

    T Get<T>(string name) where T:FrameworkElement{return (T)Root.FindName(name);}
    public void Focus(){
        if(!Root.IsVisible)return;
        if(Get<FrameworkElement>("GoSetup").IsVisible){
            // ScrollViewer attaches its contents on layout the first time the setup page is shown.
            Root.UpdateLayout();
            foreach(var name in new[]{"GoLogin","GoAccept","GoPeers","GoCancelInvite","GoShowResult","GoPlayMode"}){
                var control=Get<Control>(name);if(control.IsVisible&&control.IsEnabled){control.Focus();return;}
            }
        }else if(displayed!=null&&displayed.Phase==GoPhase.Finished)Get<Button>(Network?"GoOnlineNew":"GoNewGame").Focus();
        else board.Focus();
    }
    static string ColorName(int player){return player==GoGame.Black?"黑棋":"白棋";}
    static string Points(double n){return n.ToString("0.#",CultureInfo.InvariantCulture);}
    static Visibility Visible(bool show){return show?Visibility.Visible:Visibility.Collapsed;}

    void ChoosePoint(int point){
        string coordinate=board.Coordinate(point);
        if(Match.Phase==GoPhase.Counting){
            if(Match.ToggleDead(point))Render(coordinate+(Match.IsDead(point)?" 所在棋块已标记为死子。":" 所在棋块已取消死子标记。"));
            else ShowFeedback("请选择棋子来标记死子，空点不需要标记。");
            return;
        }
        if(Match.Phase!=GoPhase.Playing)return;
        int player=Match.Player,captures=Captures(player);
        switch(Match.Play(point)){
            case GoMove.Played:
                int taken=Captures(player)-captures;
                Render(ColorName(player)+"落在 "+coordinate+(taken>0?"，提 "+taken+" 子。":"。"));break;
            case GoMove.Occupied: ShowFeedback(coordinate+" 已有棋子，请选空点。");break;
            case GoMove.Suicide: ShowFeedback(coordinate+" 落子后无气且不能提子，请换一点。");break;
            case GoMove.Repetition: ShowFeedback(coordinate+" 会重复本局棋形，请先在别处落子。");break;
        }
    }

    void ShowPoint(int point){
        if(displayed==null)return;
        int stone=displayed.StoneAt(point);
        string state=stone==GoGame.Empty?"空点":ColorName(stone)+(displayed.IsDead(point)?"（死子）":"");
        ShowFeedback(board.Coordinate(point)+" · "+state);
    }

    int Captures(int player){return player==GoGame.Black?Match.BlackCaptures:Match.WhiteCaptures;}

    void ShowFeedback(string message){
        ShowMessage("GoFeedback",message);
    }

    void ShowMessage(string name,string message){
        var feedback=Get<TextBlock>(name);
        if(feedback.Text==message)return;
        feedback.Text=message;
        if(feedback.IsVisible && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)){
            var peer=UIElementAutomationPeer.CreatePeerForElement(feedback);
            if(peer!=null)peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    void Render(string message=null){
        bool net=Network;
        var remote=online.Game;
        bool setup=net&&(remote==null||(!remote.Active&&(!remote.HasResult||showOnlineSetup)));
        Get<FrameworkElement>("GoSetup").Visibility=Visible(setup);
        Get<FrameworkElement>("GoMatchView").Visibility=Visible(!setup);
        ShowButton("GoViewInvite",!net&&online.Incoming);
        if(setup){displayed=null;RenderSetup();return;}

        displayed=net?(IGoBoardPosition)remote:Match;
        GoPhase phase=displayed.Phase;
        bool playing=phase==GoPhase.Playing,counting=phase==GoPhase.Counting;
        int color=online.MyColor;
        bool allowed=!net||online.Available&&color!=GoGame.Empty;
        bool myTurn=allowed&&(!net||color==displayed.Player);
        var score=net?(remote.score==null?null:remote.score.ToScore()):playing?null:Match.Score();
        Get<TextBlock>("GoMode").Text=displayed.Size+" 路"+(net?" · 你执"+ColorName(color):"棋盘");
        SetPlayerCard("Black",net?remote.black:null,playing&&displayed.Player==GoGame.Black,
            score==null?"提子 "+(net?remote.black_captures:Match.BlackCaptures):score.BlackStones+" 子 + "+score.BlackTerritory+" 地",
            score==null?null:Points(score.Black)+" 点");
        SetPlayerCard("White",net?remote.white:null,playing&&displayed.Player==GoGame.White,
            score==null?"提子 "+(net?remote.white_captures:Match.WhiteCaptures):score.WhiteStones+" 子 + "+score.WhiteTerritory+" 地 + "+Points(score.Komi),
            score==null?null:Points(score.White)+" 点");

        object key=net?(object)remote.id:Match;
        board.Draw(displayed,score,(playing&&myTurn)||(counting&&allowed),!Equals(boardKey,key));
        boardKey=key;
        string title;
        if(net){title=OnlineTitle(remote,score);message=OnlineFeedback(remote,score);}
        else if(playing){title="轮到"+ColorName(Match.Player);if(message==null)message=ControlsHint;}
        else if(counting){title="数子确认";if(message==null)message="选择棋块标记死子，再选可恢复；方点表示归属。";}
        else{title=ScoreTitle(score,score.Black>score.White?GoGame.Black:GoGame.White);message="本局已结算 · 白贴 "+Points(score.Komi)+" 点";}
        Get<TextBlock>("GoHeadline").Text=title;
        ShowFeedback(message);
        ShowButton("GoNewGame",!net);
        ShowButton("GoOnlineNew",net&&remote.HasResult);
        ShowButton("GoUndo",!net&&playing,Match.MoveNumber>0);
        ShowButton("GoResign",net&&remote.Active,allowed);
        ShowButton("GoPass",playing,myTurn);
        ShowButton("GoResume",counting,allowed);
        bool confirmed=net&&remote.Confirmed(color);
        Get<Button>("GoConfirmScore").Content=confirmed?"已确认 · 等待对方":"确认结算";
        ShowButton("GoConfirmScore",counting,allowed&&!confirmed);
    }

    static string ScoreTitle(GoScore score,int winner){return ColorName(winner)+"胜 "+Points(Math.Abs(score.Black-score.White))+" 点";}

    void ShowButton(string name,bool visible,bool enabled=true){
        var button=Get<Button>(name);button.Visibility=Visible(visible);button.IsEnabled=enabled;
    }

    void SetPlayerCard(string side,string account,bool active,string detail,string total){
        Get<Border>("Go"+side+"Card").SetResourceReference(Border.BackgroundProperty,active?"ThemeAccent":"ThemeHeader");
        var name=Get<TextBlock>("Go"+side+"Name");name.Text=(side=="Black"?"黑棋":"白棋")+(account==null?"":" · "+account);name.ToolTip=name.Text;
        Get<TextBlock>("Go"+side+"Info").Text=detail;
        Get<TextBlock>("Go"+side+"State").Text=total??(active?"本手":"");
    }

    void NewGame(){
        var content=new StackPanel{Margin=new Thickness(16,12,16,14)};
        bool inProgress=Match.MoveNumber>0 && Match.Phase!=GoPhase.Finished;
        content.Children.Add(Paragraph(inProgress?"开新局会清除当前对局。请选择棋盘大小。":"选择棋盘大小，黑棋先行。"));
        var sizes=new StackPanel{Margin=new Thickness(0,2,0,8)};content.Children.Add(sizes);
        var options=new[]{9,13,19};
        var labels=new[]{"快速入门","进阶练习","标准棋盘"};
        var choices=new RadioButton[options.Length];
        RadioButton selected=null;
        for(int i=0;i<options.Length;i++){
            var choice=new RadioButton{GroupName="GoSize",Content=options[i]+" 路 · "+labels[i],
                Padding=new Thickness(4,2,0,2),MinHeight=28,VerticalContentAlignment=VerticalAlignment.Center,IsChecked=options[i]==Match.Size};
            choices[i]=choice;sizes.Children.Add(choice);
            if(choice.IsChecked==true)selected=choice;
        }
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};content.Children.Add(actions);
        var dialog=Dialog("围棋 · 新对局",content);
        var cancel=DialogButton("取消",false);var start=DialogButton("开始对局",true);
        cancel.Margin=new Thickness(0,0,8,0);
        cancel.IsCancel=true;start.IsDefault=true;actions.Children.Add(cancel);actions.Children.Add(start);
        start.Click+=delegate{dialog.DialogResult=true;};
        dialog.Loaded+=delegate{if(selected!=null)selected.Focus();};
        if(dialog.ShowDialog()!=true)return;
        for(int i=0;i<choices.Length;i++)if(choices[i].IsChecked==true){Match=new GoGame(options[i]);break;}
        Render();board.Focus();
    }

    void ShowRules(){
        var content=new StackPanel{Margin=new Thickness(16,12,16,14)};
        AddRule(content,"落子与提子","黑棋先行，轮流在交叉点落子。连在一起的棋子没有相邻空点（气）时会被提走。落子后自己无气且未提子，或会重复本局棋形，都不能下。");
        AddRule(content,"停一手与数子","双方连续停一手后数子。点选棋块标记或取消死子。如有争议可继续下棋。双方确认后计算活子和围住的空点，白棋加 "+Points(GoGame.Komi)+" 点，分高者胜。");
        AddRule(content,"操作","鼠标悬停预览，点击落子；也可用 Tab 聚焦棋盘，方向键选点，Enter 或空格确认。离线模式可悔棋。");
        AddRule(content,"联网对弈","只能在自己的回合落子或停一手。数子时双方都可标记死子，调整后需双方重新确认。关闭窗口不会结束棋局。");
        var dialog=Dialog("围棋 · 对局规则",content);
        var done=DialogButton("知道了",true);done.IsDefault=true;done.HorizontalAlignment=HorizontalAlignment.Right;content.Children.Add(done);
        done.Click+=delegate{dialog.Close();};dialog.ShowDialog();
    }

    Window Dialog(string title,FrameworkElement content){
        Window dialog;
        using(var xml=typeof(GoRoom).Assembly.GetManifestResourceStream("ToolWindow.xaml"))dialog=(Window)XamlReader.Load(xml);
        dialog.Owner=window;dialog.Title=title;dialog.FontFamily=window.FontFamily;dialog.Width=Math.Min(420,window.ActualWidth-20);
        dialog.SizeToContent=SizeToContent.Height;dialog.MaxHeight=SystemParameters.WorkArea.Height-16;
        dialog.SetResourceReference(Control.ForegroundProperty,"ThemeBubbleInk");
        dialog.Resources[typeof(Button)]=window.FindResource(typeof(Button));
        ((TextBlock)dialog.FindName("Heading")).Text=title;
        ((ContentControl)dialog.FindName("Body")).Content=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        ((Button)dialog.FindName("Dismiss")).Click+=delegate{dialog.Close();};
        ((FrameworkElement)dialog.FindName("Handle")).MouseLeftButtonDown+=delegate{dialog.DragMove();};
        dialog.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;dialog.Close();}};
        return dialog;
    }

    static void AddRule(Panel panel,string title,string description){
        panel.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.Bold});
        panel.Children.Add(Paragraph(description));
    }

    static TextBlock Paragraph(string text){return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,10)};}
    static Button DialogButton(string text,bool primary){
        var button=new Button{Content=text,MinHeight=32,Padding=new Thickness(12,4,12,4)};
        if(primary)button.SetResourceReference(Control.BackgroundProperty,"ThemeAccent");
        return button;
    }
}
