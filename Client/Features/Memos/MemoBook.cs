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
    System.Windows.Controls.Calendar calendar;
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
        return new Button { Content=text,Background=color,Foreground=Ink,BorderBrush=Ink,Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,3,5,3),Cursor=Cursors.Hand };
    }
    Window Card(string title,double width,out StackPanel body) {
        var w=new Window { Title=title, FontFamily=owner.FontFamily, FontSize=14, Foreground=Ink, WindowStartupLocation=WindowStartupLocation.CenterScreen, Width=width, SizeToContent=SizeToContent.Height, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize, AllowsTransparency=true, Background=Brushes.Transparent };
        EventHandler closeCard=delegate{w.Close();};owner.Closed+=closeCard;w.Closed+=delegate{owner.Closed-=closeCard;};
        var frame=new StackPanel(); w.Content=new Border { Child=frame,Background=Brushes.FloralWhite,BorderBrush=Ink,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(15) };
        var header=new DockPanel(); var close=Button("×",Brushes.FloralWhite); close.ToolTip="关闭"; close.Click+=delegate {w.Close();}; DockPanel.SetDock(close,Dock.Right); header.Children.Add(close);
        var label=new TextBlock {Text=title,FontSize=18,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Transparent}; label.MouseLeftButtonDown+=delegate {w.DragMove();}; header.Children.Add(label);
        frame.Children.Add(new Border { Child=header,Padding=new Thickness(14,4,6,4),CornerRadius=new CornerRadius(13,13,0,0),Background=Peach });
        body=new StackPanel {Margin=new Thickness(14)}; frame.Children.Add(body); return w;
    }
    public string NextToday(DateTime now) {
        var note=notes.Where(n=>!n.Seen && n.Due.Date==now.Date).OrderBy(n=>n.Due).FirstOrDefault();
        if(note==null)return null;
        var minutes=Math.Ceiling((note.Due-now).TotalMinutes);
        return note.Due.ToString("HH:mm")+" · "+(minutes<=0?"已到点":"还有 "+minutes+" 分钟")+" · "+note.Text;
    }
    public void OpenToday() { Open(); calendar.SelectedDate=DateTime.Today; calendar.DisplayDate=DateTime.Today; }
    public void Open() {
        if(editor!=null) { editor.Activate(); return; }
        StackPanel body; editor=Card("秒秒喵 · 备忘录",470,out body);
        var day=new System.Windows.Controls.Calendar { SelectedDate=DateTime.Today,Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"),HorizontalAlignment=HorizontalAlignment.Left };
        calendar=day;
        var columns=new DockPanel(); body.Children.Add(columns); columns.Children.Add(day);
        var right=new StackPanel {Margin=new Thickness(10,0,0,0)}; columns.Children.Add(right);
        var heading=new TextBlock {FontWeight=FontWeights.Bold}; right.Children.Add(heading);
        var list=new ListBox {Height=127,Margin=new Thickness(0,5,0,0), Background=Brushes.Ivory,BorderBrush=Peach}; right.Children.Add(list);
        var del=Button("删除选中事项",Brushes.FloralWhite); right.Children.Add(del);
        refresh=delegate {
            var date=day.SelectedDate ?? DateTime.Today;
            var items=notes.Where(n=>n.Due.Date==date.Date).OrderBy(n=>n.Due).ToList();
            heading.Text=date.ToString("M月d日")+" · "+items.Count+" 件事";
            list.ItemsSource=items; del.IsEnabled=false;
        };
        list.SelectionChanged+=delegate {del.IsEnabled=list.SelectedItem!=null;};
        day.SelectedDatesChanged+=delegate {refresh();};
        del.Click+=delegate {var n=list.SelectedItem as Note; if(n==null)return; notes.Remove(n); if(!Save(editor)) notes.Add(n); refresh();};
        body.Children.Add(new TextBlock {Text="提醒时间（24 小时制）", Margin=new Thickness(0,8,0,3)});
        var when=DateTime.Now.AddMinutes(5);
        var picker=new StackPanel { Orientation=Orientation.Horizontal }; body.Children.Add(picker);
        var hour=TimePart(24,when.Hour,"小时"); var minute=TimePart(60,when.Minute,"分钟");
        picker.Children.Add(hour); picker.Children.Add(new TextBlock { Text=" 时  ", VerticalAlignment=VerticalAlignment.Center });
        picker.Children.Add(minute); picker.Children.Add(new TextBlock { Text=" 分", VerticalAlignment=VerticalAlignment.Center });
        body.Children.Add(new TextBlock {Text="事项内容",Margin=new Thickness(0,8,0,3)});
        var content=new TextBox {MaxLength=200,Padding=new Thickness(5)}; body.Children.Add(content);
        var add=Button("添加到所选日期",Mint); body.Children.Add(add);
        add.Click+=delegate {
            var text=content.Text.Trim();
            if(!day.SelectedDate.HasValue || text.Length==0) {MessageBox.Show(editor,"请选择日期并填写事项内容。");return;}
            var n=new Note {Due=day.SelectedDate.Value.Date.AddHours(hour.SelectedIndex).AddMinutes(minute.SelectedIndex),Text=text}; notes.Add(n);
            if(!Save(editor)) {notes.Remove(n);return;} content.Clear(); refresh();
        };
        refresh(); editor.Closed+=delegate {editor=null;calendar=null;refresh=null;}; editor.Show();
    }
    static ComboBox TimePart(int count,int current,string label) {
        var box=new ComboBox { Width=75, MaxDropDownHeight=210, Padding=new Thickness(5,3,5,3), Foreground=Ink, Background=Brushes.Ivory, BorderBrush=Peach };
        for(int i=0;i<count;i++) box.Items.Add(i.ToString("00"));
        box.SelectedIndex=current; System.Windows.Automation.AutomationProperties.SetName(box,label); return box;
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
