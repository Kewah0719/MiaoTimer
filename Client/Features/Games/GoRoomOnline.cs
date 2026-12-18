using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

sealed partial class GoRoom {
    readonly GoOnline online;
    static readonly int[] OnlineSizes={9,13,19};
    bool showOnlineSetup;
    int onlineMatchId;
    bool Network {get{return Get<ComboBox>("GoPlayMode").SelectedIndex==0;}}

    void WireOnline(){
        Get<ComboBox>("GoPlayMode").SelectionChanged+=delegate{Render();};
        Get<ComboBox>("GoPeers").SelectionChanged+=delegate{
            Get<Button>("GoInvite").IsEnabled=online.Available&&Get<ComboBox>("GoPeers").SelectedItem!=null;
        };
        Get<Button>("GoViewInvite").Click+=delegate{OpenInvitation();};
        Get<Button>("GoLogin").Click+=delegate{online.Login();};
        Get<Button>("GoInvite").Click+=async delegate{
            var peer=Get<ComboBox>("GoPeers").SelectedItem as string;
            int index=Get<ComboBox>("GoBoardSize").SelectedIndex;
            if(peer!=null&&index>=0&&await online.Send("invite",new{peer=peer,size=OnlineSizes[index]}))Focus();
        };
        Get<Button>("GoAccept").Click+=async delegate{if(await UpdateOnline("accept"))Focus();};
        Get<Button>("GoDecline").Click+=async delegate{if(await UpdateOnline("decline"))Focus();};
        Get<Button>("GoCancelInvite").Click+=async delegate{if(await UpdateOnline("leave"))Focus();};
        Get<Button>("GoResign").Click+=async delegate{await ResignOnline();};
        Get<Button>("GoOnlineNew").Click+=delegate{showOnlineSetup=true;Render();Focus();};
        Get<Button>("GoShowResult").Click+=delegate{showOnlineSetup=false;Render();Focus();};
    }

    public void OnlineChanged(){
        int id=online.Game==null?0:online.Game.id;
        if(id!=onlineMatchId){onlineMatchId=id;showOnlineSetup=false;}
        if(Network)Render();
        else ShowButton("GoViewInvite",online.Incoming);
    }

    public void OpenInvitation(){
        showOnlineSetup=false;
        Get<ComboBox>("GoPlayMode").SelectedIndex=0;
        Render();Focus();
    }

    async Task ChooseOnline(int point){
        var game=online.Game;
        if(game==null||!online.Available||!game.Active)return;
        if(game.Phase==GoPhase.Playing){
            if(game.Player!=online.MyColor){ShowFeedback("还没轮到你，等待对方落子。");return;}
            if(game.StoneAt(point)!=GoGame.Empty){ShowFeedback(board.Coordinate(point)+" 已有棋子，请选空点。");return;}
            await UpdateOnline("move",point);
        }else{
            if(game.StoneAt(point)==GoGame.Empty){ShowFeedback("请选择要标记的棋块，空点无需标记。");return;}
            await UpdateOnline("mark",point);
        }
    }

    Task<bool> UpdateOnline(string op,int? point=null,OnlineGoState expected=null){
        var game=expected??online.Game;
        if(game==null||!Network)return Task.FromResult(false);
        return online.Send(op,new{id=game.id,rev=game.rev,pos=point});
    }

    async Task ResignOnline(){
        var game=online.Game;
        if(game==null||!game.Active||!online.Available)return;
        var content=new StackPanel{Margin=new Thickness(16,12,16,14)};
        content.Children.Add(Paragraph("认输将结束当前联机对局，判对方获胜。"));
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};content.Children.Add(actions);
        var cancel=DialogButton("继续对局",true);cancel.IsCancel=true;cancel.IsDefault=true;
        var resign=DialogButton("确认认输",false);actions.Children.Add(cancel);actions.Children.Add(resign);
        var dialog=Dialog("围棋 · 确认认输",content);
        resign.Click+=delegate{dialog.DialogResult=true;};dialog.Loaded+=delegate{cancel.Focus();};
        if(dialog.ShowDialog()==true&&await UpdateOnline("leave",expected:game))Focus();
    }

    string ConnectionNotice(){
        if(online.Busy)return "正在提交到服务器…";
        if(online.Link==GoLink.Offline)return "聊天服务连接中断，正在重连。棋局会在重新连接后同步。";
        if(online.Link==GoLink.Unsupported)return "聊天服务尚不支持联机围棋，请让服务端更新后重启。";
        if(online.Link==GoLink.Checking&&online.Account!=null)return "正在同步在线好友与围棋对局…";
        return online.Error;
    }

    void RenderSetup(){
        var match=online.Game;
        bool logged=online.Account!=null,pending=match!=null&&match.state=="invite";
        bool ready=logged&&online.Link==GoLink.Ready,canInvite=ready&&!pending;
        var peers=Get<ComboBox>("GoPeers");
        if(!ReferenceEquals(peers.ItemsSource,online.Peers)){
            var selected=peers.SelectedItem as string;
            peers.ItemsSource=online.Peers;peers.SelectedItem=online.Peers.Contains(selected)?selected:online.Peers.FirstOrDefault();
        }
        Get<TextBlock>("GoMode").Text=pending?match.size+" 路":"";
        string title,help;
        if(!logged){title="邀好友一起下围棋";help="双方登录同一喵喵聊天服务、添加好友后，即可发起联机对局。";}
        else if(pending){
            title=online.Incoming?match.black+" 邀请你下围棋":"等待 "+match.white+" 接受";
            help=online.Incoming?match.size+" 路 · 你执白棋，对方执黑先行。":match.size+" 路 · 你执黑先行，邀请 5 分钟内有效。";
        }else{
            title="邀请好友对弈";
            string last=match==null?"":match.state=="declined"?"上次邀请已拒绝。":match.state=="expired"?"上次邀请已过期。":match.state=="cancelled"?"上次邀请已取消。":"";
            help=last+(online.Peers.Length==0?"暂无在线好友。请先在喵喵聊天中添加好友，等对方上线后再邀请。":"选择在线好友和棋盘大小，发送邀请。发起方执黑先行。");
        }
        Get<TextBlock>("GoSetupTitle").Text=title;
        ShowMessage("GoSetupHelp",ConnectionNotice()??help);
        ShowButton("GoLogin",!logged);
        Get<FrameworkElement>("GoInviteFields").Visibility=Visible(canInvite);
        Get<FrameworkElement>("GoInviteFields").IsEnabled=online.Available;
        ShowButton("GoInvite",canInvite,online.Available&&peers.SelectedItem!=null);
        ShowButton("GoAccept",pending&&online.Incoming,online.Available);
        ShowButton("GoDecline",pending&&online.Incoming,online.Available);
        ShowButton("GoCancelInvite",pending&&!online.Incoming,online.Available);
        ShowButton("GoShowResult",match!=null&&match.HasResult);
    }

    string OnlineTitle(OnlineGoState match,GoScore score){
        if(match.state=="black_resigned")return "黑棋认输，白棋获胜";
        if(match.state=="white_resigned")return "白棋认输，黑棋获胜";
        if(match.state=="scored")return ScoreTitle(score,match.score.winner);
        if(match.Phase==GoPhase.Counting)return "数子确认 · 双方同意后结算";
        return match.Player==online.MyColor?"轮到你落子（"+ColorName(match.Player)+"）":"等待对方落子（"+ColorName(match.Player)+"）";
    }

    string OnlineFeedback(OnlineGoState match,GoScore score){
        string notice=ConnectionNotice();
        if(notice!=null&&match.Active)return notice;
        if(match.HasResult)return score==null?"本局已结束。":"双方已确认 · 白贴 "+Points(score.Komi)+" 点";
        if(match.Phase==GoPhase.Counting){
            if(match.Confirmed(online.MyColor))return "你已确认，正在等待对方。调整死子会重置双方确认。";
            if(match.Confirmed(3-online.MyColor))return "对方已确认。请核对死子标记，再确认结算。";
            return "点击棋块标记死子，方点表示归属；有争议可继续下棋。";
        }
        if(match.passes==1)return "上一手已停一手；双方连续停一手后开始数子。";
        if(!online.Peers.Contains(match.PlayerName(3-online.MyColor)))return "对方暂未上线。关闭窗口也不会结束棋局。";
        if(match.LastPoint>=0)return "上一手："+board.Coordinate(match.LastPoint)+" · "+(match.Player==online.MyColor?"请在空交叉点落子。":"等对方落子后会自动同步。");
        return match.Player==online.MyColor?ControlsHint:"等对方落子后会自动同步。";
    }
}
