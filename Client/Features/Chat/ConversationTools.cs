using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

sealed partial class CatChat {
    readonly List<Msg> outbox=new List<Msg>();
    sealed class ShakeCooldownException:Exception {}
    const string ShakeTooFast="抖一抖频率太快";
    readonly System.Diagnostics.Stopwatch shakeClock=System.Diagnostics.Stopwatch.StartNew();
    readonly Dictionary<string,long> lastShake=new Dictionary<string,long>();
    readonly Dictionary<string,string> drafts=new Dictionary<string,string>();
    readonly Dictionary<string,Msg> quotes=new Dictionary<string,Msg>();
    readonly HashSet<string> muted=new HashSet<string>();
    string draftPeer;
    Button quoteBar;
    Popup note;
    DispatcherTimer noteTimer;
    string MuteKey(){using(var hash=System.Security.Cryptography.SHA256.Create())return "ChatMute-"+BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(url+"\n"+me)));}
    void ClearTools(){lastShake.Clear();drafts.Clear();quotes.Clear();muted.Clear();outbox.Clear();draftPeer=null;CloseNote();}
    void InitTools(){
        ClearTools();RestoreRecent();muted.UnionWith(Registry.GetValue(ServerKey,MuteKey(),null) as string[]??new string[0]);
        quoteBar=new Button{Visibility=Visibility.Collapsed,ToolTip="点击取消引用",HorizontalContentAlignment=HorizontalAlignment.Left};panel.Children.Add(quoteBar);
        quoteBar.Click+=delegate{if(draftPeer!=null)quotes.Remove(draftPeer);UpdateQuote();draft.Focus();};
        var actions=new ContextMenu();friends.ContextMenu=actions;AddRecentMenu(actions);var roomInfo=new MenuItem{Header="群资料与公告"};actions.Items.Add(roomInfo);actions.Opened+=delegate{var f=friends.SelectedItem as Friend;roomInfo.Visibility=f!=null&&f.members!=null?Visibility.Visible:Visibility.Collapsed;};roomInfo.Click+=async delegate{try{await RoomDialog(friends.SelectedItem as Friend);}catch(Exception ex){info.Text=ex.Message;}};
        var mute=new MenuItem();actions.Items.Add(mute);
        friends.PreviewMouseRightButtonDown+=(s,e)=>{var item=ItemsControl.ContainerFromElement(friends,e.OriginalSource as DependencyObject) as ListBoxItem;if(item!=null)item.IsSelected=true;};
        actions.Opened+=delegate{mute.IsEnabled=Selected()!=null;mute.Header=muted.Contains(Selected())?"关闭免打扰":"开启免打扰";};
        mute.Click+=delegate{var p=Selected();if(p==null)return;if(!muted.Remove(p))muted.Add(p);Registry.SetValue(ServerKey,MuteKey(),muted.ToArray(),RegistryValueKind.MultiString);RefreshUnread();};
    }
    void ChangePeer(){var next=Selected();if(draftPeer!=next){if(draftPeer!=null)drafts[draftPeer]=draft.Text;draftPeer=next;string saved;draft.Text=next!=null&&drafts.TryGetValue(next,out saved)?saved:"";draft.CaretIndex=draft.Text.Length;UpdateQuote();}GroupControls();ShowLog();RefreshUnread();}
    static string Summary(Msg m){var s=m.kind=="image"?"[图片]":m.kind=="shake"?"[抖一抖]":m.body??"";return s.Replace('\r',' ').Replace('\n',' ');}
    static string Snippet(Msg m){var s=Summary(m);return m.src+"："+(s.Length>44?s.Substring(0,44)+"…":s);}
    void UpdateQuote(){Msg q;bool show=draftPeer!=null&&quotes.ContainsKey(draftPeer);quoteBar.Visibility=show?Visibility.Visible:Visibility.Collapsed;if(show&&quotes.TryGetValue(draftPeer,out q))quoteBar.Content="引用 · "+Snippet(q)+"  ×";}
    async Task QueueSend(string kind,string peer,string body){
        if(kind=="shake"){long now=shakeClock.ElapsedMilliseconds,previous;if(lastShake.TryGetValue(peer,out previous)&&now-previous<2000){info.Text=ShakeTooFast;return;}lastShake[peer]=now;if(info.Text==ShakeTooFast)info.Text="";}
        Msg q;quotes.TryGetValue(peer,out q);quotes.Remove(peer);UpdateQuote();
        var m=new Msg{src=me,dst=peer,body=body,kind=kind,ts=(long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds,nonce=Guid.NewGuid().ToString("N"),reply_to=q==null?0:q.id};outbox.Add(m);await Deliver(m);
    }
    async Task Deliver(Msg m){if(m.busy||!outbox.Contains(m))return;var session=token;m.busy=true;m.failure=null;ShowLog();try{
        var r=await Api(m.kind,new{peer=m.dst,body=m.body,nonce=m.nonce,reply_to=m.reply_to});if(token!=session)return;
        m.id=r.id;if(r.id==0){outbox.Remove(m);info.Text="请重启新版聊天服务以启用引用和重试去重。";}
        if(m.kind=="shake"&&w.IsActive)ShakeWindow();await Sync();
    }catch(ShakeCooldownException){outbox.Remove(m);if(token==session)info.Text=ShakeTooFast;}catch(Exception ex){m.failure=ex.Message;}finally{m.busy=false;if(token==session)ShowLog();}}
    void Received(Msg m){outbox.RemoveAll(x=>x.src==m.src && (x.id==m.id || (m.nonce!=null&&x.nonce==m.nonce)));history.Add(m);}
    void Decorate(Msg m,StackPanel group,Border bubble){
        bubble.Tag=m;if(m.reply_to!=0){var q=history.FirstOrDefault(x=>x.id==m.reply_to);group.Children.Insert(1,new TextBlock{Text="↳ "+(q==null?"引用消息 #"+m.reply_to:Snippet(q)),Foreground=Brushes.DimGray,TextWrapping=TextWrapping.Wrap});}
        if(m.src==me&&m.id<=0&&m.failure==null)group.Children.Add(new TextBlock{Text="发送中…",FontSize=10,Foreground=Brushes.DimGray});
        if(m.id<=0)return;bubble.ContextMenu=new ContextMenu();var reply=new MenuItem{Header="引用回复"};bubble.ContextMenu.Items.Add(reply);reply.Click+=delegate{var p=Selected();if(p==null)return;quotes[p]=m;UpdateQuote();draft.Focus();};
    }
    Window ToolWindow(string title,object content,double width,double height){
        Window dialog;using(var xml=typeof(CatChat).Assembly.GetManifestResourceStream("ToolWindow.xaml"))dialog=(Window)System.Windows.Markup.XamlReader.Load(xml);
        dialog.Owner=w;dialog.Title=title;dialog.Width=width;dialog.Height=height;dialog.FontFamily=w.FontFamily;
        foreach(var type in new[]{typeof(Button),typeof(TextBox)})dialog.Resources[type]=w.FindResource(type);
        ((TextBlock)dialog.FindName("Heading")).Text=title;((ContentControl)dialog.FindName("Body")).Content=content;
        ((FrameworkElement)dialog.FindName("Handle")).MouseLeftButtonDown+=delegate{dialog.DragMove();};
        ((Button)dialog.FindName("Dismiss")).Click+=delegate{dialog.Close();};dialog.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;dialog.Close();}};return dialog;
    }
    void ViewImage(Msg m){try{
        var bytes=Convert.FromBase64String(m.body);BitmapSource bitmap;using(var stream=new MemoryStream(bytes)){bitmap=new PngBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];bitmap.Freeze();}
        var image=new Image{Source=bitmap,Stretch=Stretch.Fill};var scroll=new ScrollViewer{Content=image,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var dialog=ToolWindow("聊天图片 · 滚轮缩放 · 右键复制或另存",scroll,680,480);double zoom=Math.Min(1,Math.Min(630.0/bitmap.PixelWidth,420.0/bitmap.PixelHeight));Action resize=delegate{image.Width=bitmap.PixelWidth*zoom;image.Height=bitmap.PixelHeight*zoom;};resize();
        scroll.PreviewMouseWheel+=(s,e)=>{e.Handled=true;zoom=Math.Max(.1,Math.Min(8,zoom*(e.Delta>0?1.25:.8)));resize();};image.ContextMenu=new ContextMenu();var copy=new MenuItem{Header="复制图片"};var save=new MenuItem{Header="另存为 PNG…"};image.ContextMenu.Items.Add(copy);image.ContextMenu.Items.Add(save);
        copy.Click+=delegate{try{Clipboard.SetImage(bitmap);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};save.Click+=delegate{var picker=new SaveFileDialog{Filter="PNG 图片|*.png",FileName="聊天图片.png"};try{if(picker.ShowDialog(dialog)==true)File.WriteAllBytes(picker.FileName,bytes);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};dialog.ShowDialog();
    }catch(Exception ex){info.Text="无法打开图片："+ex.Message;}}
    Action refreshDrawer;
    void AddHistoryDrawer(StackPanel tools){
        var toggle=new Button{Content="聊天记录",Margin=new Thickness(0,3,5,3)};tools.Children.Add(toggle);
        Window drawer=null;var box=new DockPanel{Margin=new Thickness(10)};var title=new TextBlock{FontWeight=FontWeights.Bold,TextTrimming=TextTrimming.CharacterEllipsis};DockPanel.SetDock(title,Dock.Top);box.Children.Add(title);
        var query=new TextBox{ToolTip="按消息内容或发送者搜索",Padding=new Thickness(5),Margin=new Thickness(0,6,0,4)};System.Windows.Automation.AutomationProperties.SetName(query,"搜索聊天记录");DockPanel.SetDock(query,Dock.Top);box.Children.Add(query);
        var count=new TextBlock{FontSize=11,Foreground=Brushes.DimGray};DockPanel.SetDock(count,Dock.Top);box.Children.Add(count);
        var nav=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};DockPanel.SetDock(nav,Dock.Bottom);box.Children.Add(nav);var newer=new Button{Content="上一页"};var older=new Button{Content="下一页"};nav.Children.Add(newer);nav.Children.Add(older);
        var rows=new StackPanel();var scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};scroll.Resources[typeof(ScrollBar)]=w.FindResource("CatScroll");box.Children.Add(scroll);
        int page=0;const int size=25;string peer=null;Action render=delegate{if(drawer==null||!drawer.IsVisible)return;var selected=Selected();if(selected!=peer){peer=selected;page=0;if(query.Text.Length!=0){query.Clear();return;}}var f=friends.SelectedItem as Friend;title.Text=f==null?"":f.DisplayName;
            var term=query.Text.Trim();var matches=history.AsEnumerable().Reverse().Where(m=>Peer(m)==peer&&(term.Length==0||Summary(m).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||m.src.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
            int pages=Math.Max(1,(matches.Length+size-1)/size);page=Math.Min(page,pages-1);count.Text=matches.Length==0?"暂无匹配的记录":"共 "+matches.Length+" 条 · 第 "+(page+1)+" / "+pages+" 页";newer.IsEnabled=page>0;older.IsEnabled=page+1<pages;rows.Children.Clear();
            foreach(var m in matches.Skip(page*size).Take(size)){rows.Children.Add(new TextBlock{Text=m.src+" · "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(m.ts).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),FontSize=11,Foreground=Brushes.DimGray,Margin=new Thickness(0,8,0,2)});rows.Children.Add(MessageContent(m));}
        };refreshDrawer=render;
        query.TextChanged+=delegate{page=0;render();scroll.ScrollToTop();};newer.Click+=delegate{page--;render();scroll.ScrollToTop();};older.Click+=delegate{page++;render();scroll.ScrollToTop();};
        toggle.Click+=delegate{
            if(drawer!=null){drawer.Close();return;}if(Selected()==null){info.Text="请先选择会话。";return;}
            drawer=ToolWindow("聊天记录",box,280,w.ActualHeight);drawer.WindowStartupLocation=WindowStartupLocation.Manual;
            EventHandler align=delegate{if(w.WindowState!=WindowState.Minimized){drawer.Left=w.Left+w.ActualWidth;drawer.Top=w.Top;drawer.Height=w.ActualHeight;}};
            var handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;var screen=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;var transform=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice;
            var left=transform.Transform(new Point(screen.Left,screen.Top)).X;var end=transform.Transform(new Point(screen.Right,screen.Top)).X;
            if(w.Left+w.ActualWidth+drawer.Width>end)w.Left=Math.Max(left,end-w.ActualWidth-drawer.Width);
            SizeChangedEventHandler resized=delegate{align(null,EventArgs.Empty);};align(null,EventArgs.Empty);w.LocationChanged+=align;w.SizeChanged+=resized;
            drawer.Closed+=delegate{w.LocationChanged-=align;w.SizeChanged-=resized;((ContentControl)drawer.FindName("Body")).Content=null;drawer=null;};drawer.Show();render();query.Focus();
        };
        tools.IsVisibleChanged+=delegate{if(!tools.IsVisible&&drawer!=null)drawer.Close();};
    }
    FrameworkElement WithFailureIndicator(Msg m,Border bubble){
        if(m.failure==null||m.src!=me)return bubble;
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var retry=new Button{Content=new System.Windows.Shapes.Ellipse{Width=10,Height=10,Fill=Brushes.Crimson},Padding=new Thickness(5),Margin=new Thickness(0,0,4,0),VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Transparent,ToolTip="发送失败，点击重试："+m.failure};
        retry.Template=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};retry.MinWidth=20;retry.MinHeight=20;retry.HorizontalContentAlignment=HorizontalAlignment.Center;retry.VerticalContentAlignment=VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(retry,"发送失败，点击重试");retry.Click+=async delegate{await Deliver(m);};row.Children.Add(retry);row.Children.Add(bubble);return row;
    }
    void CloseNote(){if(noteTimer!=null)noteTimer.Stop();if(note!=null)note.IsOpen=false;note=null;}
    public event Action NoteStarting;
    public bool NoteVisible {get{return note!=null&&note.IsOpen;}}
    void NotifyCat(Msg m){var peer=Peer(m);if((muted.Contains(peer)&&!MentionsMe(m))||!owner.IsVisible||(w.IsVisible&&w.WindowState!=WindowState.Minimized))return;CloseNote();var f=friends.Items.Cast<Friend>().FirstOrDefault(x=>x.name==peer);var open=new Button{Content=(f==null?peer:f.DisplayName)+(MentionsMe(m)?" · "+m.src+" @了你":m.kind=="image"?" 发来一张图片":" 发来一条消息"),FontFamily=owner.FontFamily,ToolTip="打开此会话",Cursor=Cursors.Hand};
        open.Template=(ControlTemplate)Application.Current.FindResource("ThoughtBubble");open.SetResourceReference(UIElement.OpacityProperty,"DesktopBubbleOpacity");note=new Popup{PlacementTarget=cat,Placement=PlacementMode.Top,AllowsTransparency=true,Child=open};open.Click+=delegate{CloseNote();Open();jumpTo=peer;RefreshUnread();};if(NoteStarting!=null)NoteStarting();note.IsOpen=true;noteTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};noteTimer.Tick+=delegate{CloseNote();};noteTimer.Start();}
}
