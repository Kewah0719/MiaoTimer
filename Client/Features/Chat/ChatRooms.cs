using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

sealed partial class CatChat {
    readonly HashSet<string> pins=new HashSet<string>();
    readonly Dictionary<string,List<int>> unseen=new Dictionary<string,List<int>>();
    readonly HashSet<string> mentioned=new HashSet<string>();
    readonly Dictionary<string,Msg> recent=new Dictionary<string,Msg>();
    Friend[] roster=new Friend[0];bool sorting;
    Button mentionButton,shakeButton;
    string Peer(Msg m){return m.dst.StartsWith("#")||m.src==me?m.dst:m.src;}
    bool MentionsMe(Msg m){return m.kind=="send"&&m.dst.StartsWith("#")&&Regex.IsMatch(m.body,@"(?<![\w@-])@"+Regex.Escape(me)+@"(?![\w-])");}
    bool Alerts(string peer){return !focusMode&&(!muted.Contains(peer)||mentioned.Contains(peer));}
    void RestoreRecent(){pins.Clear();pins.UnionWith(Registry.GetValue(ServerKey,MuteKey()+"-pins",null) as string[]??new string[0]);}
    void ClearRecent(){recent.Clear();roster=new Friend[0];pins.Clear();unseen.Clear();mentioned.Clear();}
    void AddRecentMenu(ContextMenu menu){var pin=new MenuItem();menu.Items.Insert(0,pin);menu.Opened+=delegate{pin.IsEnabled=Selected()!=null;pin.Header=pins.Contains(Selected())?"取消置顶":"置顶会话";};pin.Click+=delegate{var p=Selected();if(p==null)return;if(!pins.Remove(p))pins.Add(p);Registry.SetValue(ServerKey,MuteKey()+"-pins",pins.ToArray(),RegistryValueKind.MultiString);SortRecent();};}
    void SortRecent(){if(sorting||friends==null)return;foreach(var f in roster){Msg last;List<int> ids;recent.TryGetValue(f.name,out last);unseen.TryGetValue(f.name,out ids);f.last=last==null?0:last.id;f.Badge=(pins.Contains(f.name)?"↑ ":"")+(mentioned.Contains(f.name)?"@ ":"")+(unread.Contains(f.name)?(ids!=null?ids.Count.ToString():"•"):"");f.Preview=last!=null?Snippet(last):(f.members!=null?"群聊 · "+f.members.Length+" 人":f.Presence);}
        var sorted=roster.OrderByDescending(f=>pins.Contains(f.name)).ThenByDescending(f=>f.last).ThenBy(f=>f.DisplayName).ToArray();var selected=Selected();sorting=true;
        try{friends.ItemsSource=sorted;friends.SelectedItem=sorted.FirstOrDefault(f=>f.name==selected)??sorted.FirstOrDefault();}finally{sorting=false;}
        if(Selected()!=draftPeer)ChangePeer();
    }
    void ReadConversation(string p){List<int> ids;if(unseen.TryGetValue(p,out ids)&&ids.Count>0){int first=ids[0];var session=token;w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(delegate{if(session!=token||Selected()!=p)return;var item=lines.Children.OfType<Border>().FirstOrDefault(b=>b.Tag is Msg&&((Msg)b.Tag).id==first);if(item!=null)item.BringIntoView();}));}unseen.Remove(p);mentioned.Remove(p);SortRecent();if(rememberSession)SaveSession();}
    void RememberIncoming(Msg m){string p=Peer(m);List<int> ids;if(!unseen.TryGetValue(p,out ids))unseen[p]=ids=new List<int>();ids.Add(m.id);unread.Add(p);if(MentionsMe(m))mentioned.Add(p);}
    void AddGroupTools(StackPanel left){var create=Btn(left,"＋ 发起群聊",delegate{return RoomDialog(null);});create.ToolTip="选择好友创建群聊";}
    async Task RoomDialog(Friend room){var session=token;var box=new StackPanel{Margin=new Thickness(14)};var dialog=ToolWindow(room==null?"发起群聊":"群资料",new ScrollViewer{Content=box,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},340,430);
        bool edit=room==null||room.owner==me;box.Children.Add(new TextBlock{Text="群名称"});var title=new TextBox{MaxLength=32,Text=room==null?"":room.nick,IsReadOnly=!edit,Padding=new Thickness(5)};box.Children.Add(title);box.Children.Add(new TextBlock{Text="群公告",Margin=new Thickness(0,7,0,0)});var notice=new TextBox{MaxLength=240,Text=room==null?"":room.bio,IsReadOnly=!edit,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(5)};box.Children.Add(notice);
        box.Children.Add(new TextBlock{Text=room==null?"选择至少两位好友":"群成员",Margin=new Thickness(0,8,0,4)});var choices=new List<CheckBox>();if(room==null){foreach(var f in roster.Where(f=>f.members==null)){var c=new CheckBox{Content=f.DisplayName+" · "+f.name,Tag=f.name};choices.Add(c);box.Children.Add(c);}}else box.Children.Add(new TextBlock{Text=string.Join("、",room.members),TextWrapping=TextWrapping.Wrap});
        var save=new Button{Content=room==null?"创建群聊":edit?"保存":"关闭",Margin=new Thickness(0,10,0,0)};box.Children.Add(save);var error=new TextBlock{TextWrapping=TextWrapping.Wrap};box.Children.Add(error);save.Click+=delegate{if(string.IsNullOrWhiteSpace(title.Text)||(room==null&&choices.Count(x=>x.IsChecked==true)<2)){error.Text="请填写群名，并选择至少两位好友。";return;}dialog.DialogResult=true;};if(dialog.ShowDialog()!=true||!edit||session!=token)return;
        var r=await Api(room==null?"room_create":"room_edit",new{peer=room==null?"":room.name,title=title.Text,notice=notice.Text,members=choices.Where(x=>x.IsChecked==true).Select(x=>(string)x.Tag).ToArray()});if(session==token){jumpTo=r.name;await Sync();}
    }
    void GroupControls(){var f=friends.SelectedItem as Friend;bool room=f!=null&&f.members!=null;if(mentionButton!=null)mentionButton.Visibility=room?Visibility.Visible:Visibility.Collapsed;if(shakeButton!=null)shakeButton.Visibility=room?Visibility.Collapsed:Visibility.Visible;}
    void PickMention(){var f=friends.SelectedItem as Friend;if(f==null||f.members==null)return;var menu=new ContextMenu{PlacementTarget=mentionButton};foreach(var name in f.members.Where(x=>x!=me)){var id=name;var item=new MenuItem{Header="@"+id};menu.Items.Add(item);item.Click+=delegate{int start=draft.SelectionStart;string insert=(start>0&&!char.IsWhiteSpace(draft.Text[start-1])?" ":"")+"@"+id+" ";draft.SelectedText=insert;draft.CaretIndex=start+insert.Length;draft.Focus();};}menu.IsOpen=true;}
}
