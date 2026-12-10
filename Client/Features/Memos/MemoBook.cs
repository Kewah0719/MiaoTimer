using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

sealed class MemoBook {
    sealed class Note {
        public DateTime Due;
        public string Text;
        public bool Seen;
        public override string ToString() { return Due.ToString("HH:mm") + (Seen ? "  ✓  " : "  ·  ") + Text; }
    }
    readonly string key;
    readonly Window owner;
    readonly List<Note> notes = new List<Note>();
    readonly DispatcherTimer timer = new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
    Window editor;
    DateTime selectedDay;
    Action refresh;
    bool notifying;
    static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(113,74,66));
    static readonly Brush Peach = new SolidColorBrush(Color.FromRgb(255,224,170));
    static readonly Brush Mint = new SolidColorBrush(Color.FromRgb(171,222,202));

    public MemoBook(Window owner,string key) {
        this.owner=owner; this.key=key;
        var rows=Registry.GetValue(key,"Memos",null) as string[];
        foreach (var row in rows ?? new string[0]) {
            var v=row.Split(new[]{'|'},3); DateTime due;
            if (v.Length==3 && DateTime.TryParseExact(v[0],new[]{"yyyyMMddHHmm","yyyyMMddHHmmss"},CultureInfo.InvariantCulture,DateTimeStyles.None,out due))
                notes.Add(new Note { Due=due, Seen=v[1]=="1", Text=v[2] });
        }
        timer.Tick+=delegate { CheckDue(); };
        owner.Loaded+=delegate { timer.Start(); }; owner.Closed+=delegate { timer.Stop(); };
    }
    bool Save(Window parent) {
        try {
            Registry.SetValue(key,"Memos",notes.Select(n=>n.Due.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+"|"+(n.Seen?"1":"0")+"|"+n.Text).ToArray(),RegistryValueKind.MultiString);
            return true;
        } catch(Exception ex) { MessageBox.Show(parent,"备忘录未能写入："+ex.Message,"秒秒喵"); return false; }
    }
    static Button Button(string text,Brush color) {
        var button=new Button { Content=text,Foreground=Ink,Padding=new Thickness(10,4,10,4),Margin=new Thickness(2),Cursor=Cursors.Hand };
        button.SetResourceReference(Control.BackgroundProperty,color==Mint?"ThemeAccent":"ThemeHeader");return button;
    }
    Window Card(string title,double width,out StackPanel body) {
        Window w;using(var xml=typeof(MemoBook).Assembly.GetManifestResourceStream("ToolWindow.xaml"))w=(Window)System.Windows.Markup.XamlReader.Load(xml);
        w.Title=title;w.FontFamily=owner.FontFamily;w.Width=Math.Min(width,SystemParameters.WorkArea.Width-16);w.MaxHeight=SystemParameters.WorkArea.Height-16;w.SizeToContent=SizeToContent.Height;w.ShowInTaskbar=true;w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        EventHandler closeCard=delegate{w.Close();};owner.Closed+=closeCard;w.Closed+=delegate{owner.Closed-=closeCard;};
        ((TextBlock)w.FindName("Heading")).Text=title;((Button)w.FindName("Dismiss")).Click+=delegate{w.Close();};((FrameworkElement)w.FindName("Handle")).MouseLeftButtonDown+=delegate{w.DragMove();};w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)w.Close();};
        body=new StackPanel {Margin=new Thickness(14)};((ContentControl)w.FindName("Body")).Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};return w;
    }
    public string NextToday(DateTime now) {
        var note=notes.Where(n=>!n.Seen && n.Due.Date==now.Date).OrderBy(n=>n.Due).FirstOrDefault();
        if(note==null)return null;
        var minutes=Math.Ceiling((note.Due-now).TotalMinutes);
        return note.Due.ToString("HH:mm")+" · "+(minutes<=0?"已到点":"还有 "+minutes+" 分钟")+" · "+note.Text;
    }
    public void OpenToday() { Open();selectedDay=DateTime.Today;refresh(); }
    static Border Sheet(UIElement child){return new Border{Child=child,CornerRadius=new CornerRadius(13),Padding=new Thickness(10),BorderThickness=new Thickness(1),BorderBrush=Brushes.Tan,Background=Brushes.WhiteSmoke};}
    static TextBox Entry(string value,int limit){var box=new TextBox{Text=value,MaxLength=limit,Padding=new Thickness(8,5,8,5),Background=Brushes.White,Foreground=Ink};box.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='TextBox'><Border Name='Shell' CornerRadius='9' Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}' BorderBrush='Tan' BorderThickness='1'><ScrollViewer Name='PART_ContentHost'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Shell' Property='BorderBrush' Value='Teal'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");return box;}
    public void Open() {
        if(editor!=null) { editor.Activate(); return; }
        StackPanel body; editor=Card("秒秒喵 · 备忘录",590,out body);selectedDay=DateTime.Today;
        var columns=new DockPanel(); body.Children.Add(columns);var month=new StackPanel();var monthCard=Sheet(month);monthCard.Width=258;monthCard.Margin=new Thickness(0,0,10,0);columns.Children.Add(monthCard);
        var nav=new DockPanel();month.Children.Add(nav);var prev=Button("‹",Peach);var next=Button("›",Peach);prev.ToolTip="上个月";next.ToolTip="下个月";nav.Children.Add(prev);DockPanel.SetDock(next,Dock.Right);nav.Children.Add(next);var caption=new TextBlock{FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};nav.Children.Add(caption);
        var dates=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Margin=new Thickness(0,6,0,0)};month.Children.Add(dates);
        var right=new StackPanel();columns.Children.Add(Sheet(right));
        var heading=new TextBlock {FontWeight=FontWeights.Bold}; right.Children.Add(heading);
        var list=new ListBox {Height=145,Margin=new Thickness(0,5,0,0),Background=Brushes.Transparent,BorderThickness=new Thickness(0)};ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);var itemsArea=new Grid();right.Children.Add(itemsArea);itemsArea.Children.Add(list);var empty=new TextBlock{Text="这一天还没有备忘",Foreground=Brushes.DimGray,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};itemsArea.Children.Add(empty);
        var del=Button("删除选中事项",Brushes.FloralWhite); right.Children.Add(del);
        refresh=delegate {
            var date=selectedDay;var first=new DateTime(date.Year,date.Month,1);caption.Text=first.ToString("yyyy 年 M 月");dates.Children.Clear();foreach(char c in "一二三四五六日")dates.Children.Add(new TextBlock{Text=c.ToString(),TextAlignment=TextAlignment.Center,Foreground=Brushes.DimGray});for(int j=0;j<((int)first.DayOfWeek+6)%7;j++)dates.Children.Add(new Border());
            for(int j=1;j<=DateTime.DaysInMonth(date.Year,date.Month);j++){var target=first.AddDays(j-1);var b=Button(j.ToString(),Mint);b.Padding=new Thickness(0);b.Height=25;b.Margin=new Thickness(1);if(target!=date)b.Background=Brushes.Transparent;if(target==DateTime.Today||notes.Any(n=>n.Due.Date==target))b.FontWeight=FontWeights.Bold;b.ToolTip=target.ToString("yyyy-MM-dd");b.Click+=delegate{selectedDay=target;refresh();};dates.Children.Add(b);}
            var items=notes.Where(n=>n.Due.Date==date.Date).OrderBy(n=>n.Due).ToList();
            heading.Text=date.ToString("M月d日")+" · "+items.Count+" 件事";
            list.ItemsSource=items;empty.Visibility=items.Count==0?Visibility.Visible:Visibility.Collapsed;del.IsEnabled=false;
        };
        list.SelectionChanged+=delegate {del.IsEnabled=list.SelectedItem!=null;};
        prev.Click+=delegate{if(selectedDay.Year>1||selectedDay.Month>1)selectedDay=selectedDay.AddMonths(-1);refresh();};next.Click+=delegate{if(selectedDay.Year<9999||selectedDay.Month<12)selectedDay=selectedDay.AddMonths(1);refresh();};
        del.Click+=delegate {var n=list.SelectedItem as Note; if(n==null)return; notes.Remove(n); if(!Save(editor)) notes.Add(n); refresh();};
        var form=new StackPanel();var formCard=Sheet(form);formCard.Margin=new Thickness(0,10,0,0);body.Children.Add(formCard);
        var picker=new StackPanel{Orientation=Orientation.Horizontal};form.Children.Add(picker);picker.Children.Add(new TextBlock{Text="提醒时间",FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});var clock=Entry(DateTime.Now.AddMinutes(5).ToString("HH:mm"),5);clock.Width=72;clock.ToolTip="24 小时制，例如 09:45";picker.Children.Add(clock);
        form.Children.Add(new TextBlock {Text="事项内容",Margin=new Thickness(0,8,0,3)});var content=Entry("",200);form.Children.Add(content);
        var footer=new DockPanel{Margin=new Thickness(0,6,0,0)};form.Children.Add(footer);var add=Button("添加到所选日期",Mint);DockPanel.SetDock(add,Dock.Right);footer.Children.Add(add);var tip=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Foreground=Ink};footer.Children.Add(tip);
        add.Click+=delegate {
            var text=content.Text.Trim();
            DateTime t;if(!DateTime.TryParseExact(clock.Text.Trim(),new[]{"HH:mm","H:mm"},CultureInfo.InvariantCulture,DateTimeStyles.None,out t)){tip.Text="请输入有效时间，例如 09:45";clock.Focus();return;}if(text.Length==0){tip.Text="请先填写事项内容";content.Focus();return;}
            var n=new Note {Due=selectedDay.Date.Add(t.TimeOfDay),Text=text}; notes.Add(n);
            if(!Save(editor)) {notes.Remove(n);return;} content.Clear();tip.Text="已添加提醒";refresh();
        };
        refresh(); editor.Closed+=delegate {editor=null;refresh=null;}; editor.Show();
    }
    void CheckDue() {
        if(notifying) return;
        var due=notes.Where(n=>!n.Seen && n.Due<=DateTime.Now).OrderBy(n=>n.Due).ToArray(); if(due.Length==0)return;
        notifying=true;
        StackPanel body; var alert=Card("喵，该办这件事啦！",336,out body);
        var lines=new StackPanel(); body.Children.Add(new ScrollViewer { Content=lines,MaxHeight=260,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        var remaining=new List<Note>(due);
        foreach(var item in due) {
            var n=item;
            var row=new StackPanel(); lines.Children.Add(row);
            row.Children.Add(new TextBlock {Text=n.Due.ToString("MM月dd日 HH:mm"),FontWeight=FontWeights.Bold});
            row.Children.Add(new TextBlock {Text=n.Text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,4)});
            var later=Button("10 分钟后再提醒",Peach); row.Children.Add(later);
            later.Click+=delegate {
                var old=n.Due; n.Due=DateTime.Now.AddMinutes(10);
                if(!Save(alert)) {n.Due=old;return;}
                remaining.Remove(n); lines.Children.Remove(row); if(refresh!=null)refresh();
                if(remaining.Count==0)alert.Close();
            };
        }
        var ok=Button("知道啦",Mint); ok.Click+=delegate {alert.Close();}; body.Children.Add(ok);
        alert.Closed+=delegate{foreach(var n in remaining)n.Seen=true;
            if(remaining.Count>0 && !Save(owner)) foreach(var n in remaining)n.Seen=false;
            if(refresh!=null)refresh(); notifying=false;};
        System.Media.SystemSounds.Asterisk.Play(); alert.Show();
    }
}
