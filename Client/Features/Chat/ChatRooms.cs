using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

sealed partial class CatChat {
    readonly HashSet<string> pins=new HashSet<string>();
    readonly Dictionary<string,List<int>> unseen=new Dictionary<string,List<int>>();
    readonly HashSet<string> mentioned=new HashSet<string>();
    readonly Dictionary<string,Msg> recent=new Dictionary<string,Msg>();
    Friend[] roster=new Friend[0];bool sorting;
    Button shakeButton;
    string Peer(Msg m){return m.dst.StartsWith("#")||m.src==me?m.dst:m.src;}
    bool MentionsMe(Msg m){return m.kind=="send"&&m.dst.StartsWith("#")&&Regex.IsMatch(m.body,@"@(?:所有人|"+Regex.Escape(me)+@")(?![\w-])");}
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
        string photo=null;var preview=new Image{Width=48,Height=48,Source=room==null?CatAvatars.Get(0):room.PortraitImage};box.Children.Add(preview);if(edit){var pick=new Button{Content="选择群头像…"};box.Children.Add(pick);pick.Click+=delegate{var file=new OpenFileDialog{Filter="图片|*.png;*.jpg;*.jpeg;*.bmp"};if(file.ShowDialog(dialog)==true)try{photo=MakePortrait(file.FileName);preview.Source=new Profile{photo=photo}.PortraitImage;}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};}
        var choices=new List<CheckBox>();if(room==null){box.Children.Add(new TextBlock{Text="选择至少两位好友",Margin=new Thickness(0,8,0,4)});foreach(var f in roster.Where(f=>f.members==null)){var c=new CheckBox{Content=f.DisplayName+" · "+f.name,Tag=f.name};choices.Add(c);box.Children.Add(c);}}
        var save=new Button{Content=room==null?"创建群聊":edit?"保存":"关闭",Margin=new Thickness(0,10,0,0)};box.Children.Add(save);var error=new TextBlock{TextWrapping=TextWrapping.Wrap};box.Children.Add(error);save.Click+=delegate{if(string.IsNullOrWhiteSpace(title.Text)||(room==null&&choices.Count(x=>x.IsChecked==true)<2)){error.Text="请填写群名，并选择至少两位好友。";return;}dialog.DialogResult=true;};if(dialog.ShowDialog()!=true||!edit||session!=token)return;
        var r=await Api(room==null?"room_create":"room_edit",new{peer=room==null?"":room.name,title=title.Text,notice=notice.Text,photo=photo,members=choices.Where(x=>x.IsChecked==true).Select(x=>(string)x.Tag).ToArray()});if(session==token){jumpTo=r.name;await Sync();}
    }
    static string MemberLabel(Friend room,string id){string nick;return room.memberNames!=null&&room.memberNames.TryGetValue(id,out nick)&&nick!=id?nick+" · "+id:id;}
    void GroupControls(){var f=friends.SelectedItem as Friend;bool room=f!=null&&f.members!=null;conversation.Cursor=room?Cursors.Hand:Cursors.Arrow;conversation.ToolTip=room?"查看群资料":null;if(shakeButton!=null)shakeButton.Visibility=room?Visibility.Collapsed:Visibility.Visible;}
    void SetDetails(Friend f){detailsLine.Inlines.Clear();detailsLine.ToolTip=null;if(f==null)return;if(f.members==null){detailsLine.Text="账号："+f.name+"    签名："+(string.IsNullOrWhiteSpace(f.bio)?"暂无签名":f.bio);detailsLine.ToolTip=detailsLine.Text;return;}
        var members=new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("群聊 · "+f.members.Length+" 人")){Foreground=detailsLine.Foreground,ToolTip="查看群成员"};members.Click+=delegate{ShowMembers();};detailsLine.Inlines.Add(members);var notice=" · 公告："+(string.IsNullOrWhiteSpace(f.bio)?"暂无":f.bio);detailsLine.Inlines.Add(new System.Windows.Documents.Run(notice){ToolTip=notice});}
    // Windows' Simplified Chinese collation orders Han characters by pronunciation.
    static readonly StringComparer Pinyin=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),true);
    static char MemberInitial(string nick){string s=nick.TrimStart();if(s.Length==0)return '~';var ch=char.ToUpperInvariant(s[0]);if(ch<'\u3400'||ch>'\u9fff')return ch;
        const string starts="阿八嚓咑妸发旮哈丌咔垃妈拿噢妑七亽仨他屲夕丫帀",letters="ABCDEFGHJKLMNOPQRSTWXYZ";
        for(int i=starts.Length-1;i>=0;i--)if(Pinyin.Compare(ch.ToString(),starts[i].ToString())>=0)return letters[i];return 'A';}
    async void ShowMembers(){var room=friends.SelectedItem as Friend;if(room==null||room.members==null)return;var session=token;
        try{var r=await Api("room_members",new{peer=room.name});if(token!=session||Selected()!=room.name)return;
            var list=new ListBox{Margin=new Thickness(10),Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            var dialog=ToolWindow(room.DisplayName+" · "+r.friends.Length+" 位成员",list,335,390);
            foreach(var member in r.friends.OrderByDescending(x=>x.name==room.owner).ThenBy(x=>MemberInitial(x.DisplayName)).ThenBy(x=>x.DisplayName,Pinyin).ThenBy(x=>x.name,StringComparer.Ordinal)){
                var person=member;var row=new DockPanel{Margin=new Thickness(2,4,2,4)};row.Children.Add(new Image{Source=person.PortraitImage,Width=34,Height=34,Margin=new Thickness(0,0,10,0)});
                if(person.name==room.owner){var tag=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(5,1,5,1),VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock{Text="群主",FontSize=11}};tag.SetResourceReference(Border.BackgroundProperty,"ThemeHeader");DockPanel.SetDock(tag,Dock.Right);row.Children.Add(tag);}
                row.Children.Add(new TextBlock{Text=person.DisplayName,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});var item=new ListBoxItem{Content=row,ContextMenu=new ContextMenu()};list.Items.Add(item);var profile=new MenuItem{Header="个人资料"};item.ContextMenu.Items.Add(profile);profile.Click+=delegate{if(token==session)MemberCard(dialog,person);};
            }dialog.ShowDialog();
        }catch(Exception ex){if(token==session)info.Text="群成员加载失败："+ex.Message;}}
    void MemberCard(Window parent,Friend person){var body=new StackPanel{Margin=new Thickness(16)};var dialog=ToolWindow("个人资料",body,320,double.NaN);dialog.Owner=parent;dialog.SizeToContent=SizeToContent.Height;
        body.Children.Add(new Image{Source=person.PortraitImage,Width=64,Height=64});foreach(var line in new[]{"昵称："+person.DisplayName,"账号："+person.name,"签名："+(string.IsNullOrWhiteSpace(person.bio)?"暂无签名":person.bio)})body.Children.Add(new TextBlock{Text=line,Margin=new Thickness(0,6,0,0),TextWrapping=TextWrapping.Wrap});
        if(person.name!=me&&person.relation!="friend"&&!roster.Any(x=>x.name==person.name)){var add=new Button{Margin=new Thickness(0,12,0,0),Content=person.relation=="incoming"?"同意好友申请":person.relation=="pending"?"已发送好友申请":"添加为好友",IsEnabled=person.relation!="pending"};body.Children.Add(add);var message=new TextBlock{TextWrapping=TextWrapping.Wrap};body.Children.Add(message);add.Click+=async delegate{add.IsEnabled=false;try{bool incoming=person.relation=="incoming";await Api(incoming?"accept":"request",new{peer=person.name});person.relation=incoming?"friend":"pending";if(incoming)add.Visibility=Visibility.Collapsed;else add.Content="已发送好友申请";await Sync();}catch(Exception ex){message.Text=ex.Message;add.IsEnabled=true;}};}
        dialog.ShowDialog();}
    void AttachMentions(TextBox input){
        var items=new ListBox{MinWidth=160,MaxHeight=210,Focusable=false,Background=Brushes.Transparent,BorderThickness=new Thickness(0)};var shell=new Border{Child=items,Padding=new Thickness(4),CornerRadius=new CornerRadius(9),BorderBrush=Brushes.BurlyWood,BorderThickness=new Thickness(1)};shell.SetResourceReference(Border.BackgroundProperty,"ThemeSurface");var popup=new Popup{Child=shell,PlacementTarget=input,Placement=PlacementMode.Top,AllowsTransparency=true,StaysOpen=true};int anchor=-1;string peer=null;
        Action choose=delegate{var item=items.SelectedItem as ListBoxItem;int end=input.CaretIndex;if(item==null||peer!=Selected()||anchor<0||end<=anchor||input.Text[anchor]!='@')return;string insert="@"+(string)item.Tag+" ";if(input.Text.Length-(end-anchor)+insert.Length>input.MaxLength)return;popup.IsOpen=false;input.Select(anchor,end-anchor);input.SelectedText=insert;input.CaretIndex=anchor+insert.Length;input.Focus();};
        Action refresh=delegate{var f=friends.SelectedItem as Friend;int end=input.CaretIndex;var match=Regex.Match(input.Text.Substring(0,end),@"@([^\s@]*)$");if(!input.IsKeyboardFocused||!input.IsVisible||input.SelectionLength!=0||f==null||f.members==null||!match.Success){popup.IsOpen=false;return;}peer=f.name;anchor=match.Index;string term=match.Groups[1].Value;items.Items.Clear();foreach(string id in new[]{"所有人"}.Concat(f.members.Where(x=>x!=me))){var label=id=="所有人"?id:MemberLabel(f,id);if(label.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)items.Items.Add(new ListBoxItem{Content="@"+label,Tag=id,Focusable=false});}popup.IsOpen=items.Items.Count>0;if(popup.IsOpen)items.SelectedIndex=0;};
        input.TextChanged+=delegate{input.Dispatcher.BeginInvoke(DispatcherPriority.Input,refresh);};input.SelectionChanged+=delegate{if(popup.IsOpen)refresh();};input.LostKeyboardFocus+=delegate{popup.IsOpen=false;};input.IsVisibleChanged+=delegate{if(!input.IsVisible)popup.IsOpen=false;};items.PreviewMouseLeftButtonDown+=(s,e)=>{var item=ItemsControl.ContainerFromElement(items,e.OriginalSource as DependencyObject) as ListBoxItem;if(item==null)return;e.Handled=true;items.SelectedItem=item;choose();};input.PreviewKeyDown+=(s,e)=>{if(!popup.IsOpen)return;if(e.Key==Key.Up||e.Key==Key.Down){e.Handled=true;items.SelectedIndex=(items.SelectedIndex+(e.Key==Key.Down?1:-1)+items.Items.Count)%items.Items.Count;items.ScrollIntoView(items.SelectedItem);}else if(e.Key==Key.Enter||e.Key==Key.Tab){e.Handled=true;choose();}else if(e.Key==Key.Escape){e.Handled=true;popup.IsOpen=false;}};
    }
}
