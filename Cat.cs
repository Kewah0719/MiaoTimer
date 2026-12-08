using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

class CatApp {
    static readonly FontFamily CartoonFont = new FontFamily("Comic Sans MS, YouYuan, Microsoft YaHei UI");
    const string AccountKey = @"HKEY_CURRENT_USER\Software\MiaoTimer";
    static decimal pay, days = 22, hours = 8;
    static TimeSpan endTime = TimeSpan.FromHours(18);
    static bool Valid(decimal p, decimal d, decimal h) {
        return p >= .01m && p <= 1000000000m && d >= .01m && d <= 31 && h >= .01m && h <= 24;
    }
    static void LoadIncome() {
        var raw = Microsoft.Win32.Registry.GetValue(AccountKey,"Income",null) as string;
        if (raw == null) return;
        var v = raw.Split('|');
        decimal p,d,h;
        var style = System.Globalization.NumberStyles.Number;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if ((v.Length == 3 || v.Length == 4) && decimal.TryParse(v[0],style,culture,out p) && decimal.TryParse(v[1],style,culture,out d) && decimal.TryParse(v[2],style,culture,out h) && Valid(p==0?1:p,d,h)) {
            pay=p; days=d; hours=h;
            TimeSpan end;
            if (v.Length == 4 && TimeSpan.TryParseExact(v[3],@"hh\:mm",culture,out end)) endTime=end;
        }
    }
    static TextBox Field(StackPanel panel, string title, string value) {
        panel.Children.Add(new TextBlock { Text=title, Margin=new Thickness(0,10,0,3) });
        var box=new TextBox { Text=value, Padding=new Thickness(5) }; panel.Children.Add(box); return box;
    }
    static readonly int[] BubbleMs={500,1000,2000,3000,5000,10000,30000,60000};
    static bool showTime,showIncome;
    static void Settings(Window owner,CatExtras extras,DispatcherTimer timer) {
        var ink=new SolidColorBrush(Color.FromRgb(113,74,66));
        var peach=new SolidColorBrush(Color.FromRgb(255,224,170));
        var mint=new SolidColorBrush(Color.FromRgb(155,215,194));
        var dialog=new Window { Title="秒秒喵 · 设置", Owner=owner, WindowStartupLocation=WindowStartupLocation.CenterScreen, Width=360, SizeToContent=SizeToContent.Height, WindowStyle=WindowStyle.None, AllowsTransparency=true, ResizeMode=ResizeMode.NoResize, Topmost=true, Background=Brushes.Transparent, Foreground=ink };
        dialog.FontFamily=CartoonFont;dialog.Width=446;
        var frame=new StackPanel();
        dialog.Content=new Border { Child=frame, Background=Brushes.FloralWhite, BorderBrush=ink, BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(18) };
        var bar=new DockPanel();
        frame.Children.Add(new Border { Child=bar, Background=peach, CornerRadius=new CornerRadius(16,16,0,0), Padding=new Thickness(12,4,12,4), BorderBrush=ink, BorderThickness=new Thickness(0,0,0,2) });
        var close=new Button { Width=30, Height=30, Content="×", FontSize=19, Foreground=ink, Background=Brushes.FloralWhite, ToolTip="关闭设置", Cursor=Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(close,"关闭设置");
        close.Template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border CornerRadius='15' BorderBrush='#714A42' BorderThickness='2' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#FFB4AA'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter Property='Background' Value='#F6A29B'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        DockPanel.SetDock(close,Dock.Right); bar.Children.Add(close);
        close.Click+=delegate { dialog.Close(); };
        var heading=new StackPanel { Orientation=Orientation.Horizontal, Background=Brushes.Transparent };
        heading.MouseLeftButtonDown+=delegate { dialog.DragMove(); };
        heading.Children.Add(new System.Windows.Shapes.Rectangle { Width=74, Height=52, Fill=new VisualBrush((Visual)owner.FindName("Cat")) { Stretch=Stretch.Uniform } });
        heading.Children.Add(new TextBlock { Text="秒秒喵 · 设置", FontSize=21, FontWeight=FontWeights.Bold, Margin=new Thickness(10,0,0,0), VerticalAlignment=VerticalAlignment.Center });
        bar.Children.Add(heading);
        var panel=new StackPanel { Margin=new Thickness(16,0,16,16) }; frame.Children.Add(panel);
        var tabs=new TabControl { Margin=new Thickness(0,12,0,0), Padding=new Thickness(12), Background=Brushes.Ivory, BorderBrush=ink, BorderThickness=new Thickness(2), Height=285 };
        panel.Children.Add(tabs);
        var money=new StackPanel(); var schedule=new StackPanel();
        tabs.Items.Add(new TabItem { Header="金币收入", Content=money, Background=peach, Foreground=ink, Padding=new Thickness(14,6,14,6) });
        tabs.Items.Add(new TabItem { Header="工作时间", Content=schedule, Background=mint, Foreground=ink, Padding=new Thickness(14,6,14,6) });
        var dress=new StackPanel(); var behavior=new StackPanel();
        tabs.Items.Add(new TabItem { Header="喵咪装扮",Content=dress,Background=peach,Foreground=ink,Padding=new Thickness(14,6,14,6) });
        tabs.Items.Add(new TabItem { Header="桌面行为",Content=behavior,Background=mint,Foreground=ink,Padding=new Thickness(14,6,14,6) });
        var outfit=Wardrobe.Editor(dress,extras.Outfit,dialog);
        var timeBubble=new CheckBox {Content="显示计时气泡",IsChecked=showTime}; behavior.Children.Add(timeBubble);
        var incomeBubble=new CheckBox {Content="显示收入气泡",IsChecked=showIncome,Margin=new Thickness(0,6,0,0)}; behavior.Children.Add(incomeBubble);
        behavior.Children.Add(new TextBlock {Text="气泡间隔",Margin=new Thickness(0,12,0,3)});
        var interval=new ComboBox(); foreach(int ms in BubbleMs)interval.Items.Add((ms/1000.0)+" 秒"); interval.SelectedIndex=Array.IndexOf(BubbleMs,(int)timer.Interval.TotalMilliseconds); behavior.Children.Add(interval);
        var dock=new CheckBox {Content="拖到屏幕边缘时自动收纳",IsChecked=extras.Dock,Margin=new Thickness(0,14,0,0)}; behavior.Children.Add(dock);
        money.Children.Add(new TextBlock { Text="每赚 1 元，小喵就记下 1 枚金币。", Foreground=ink });
        var salary=Field(money,"月工资（元）",pay==0 ? "" : pay.ToString());
        var workdays=Field(schedule,"每月上班天数",days.ToString());
        var workhours=Field(schedule,"每天工作小时数",hours.ToString());
        var finish=Field(schedule,"下班时间（24 小时制，如 18:00）",endTime.ToString(@"hh\:mm"));
        var save=new Button { Content="保存设置", Foreground=ink, FontWeight=FontWeights.Bold, Background=mint, BorderBrush=ink, BorderThickness=new Thickness(2), Margin=new Thickness(0,12,0,0), Padding=new Thickness(7), IsDefault=true }; panel.Children.Add(save);
        save.Click += delegate {
            decimal p,d,h;
            bool noSalary=string.IsNullOrWhiteSpace(salary.Text);
            if (!decimal.TryParse(noSalary?"0":salary.Text,out p) || !decimal.TryParse(workdays.Text,out d) || !decimal.TryParse(workhours.Text,out h) || !Valid(noSalary?1:p,d,h)) {
                tabs.SelectedIndex=!noSalary && (!decimal.TryParse(salary.Text,out p) || p<.01m || p>1000000000m) ? 0 : 1;
                MessageBox.Show(dialog,"请输入有效数字：月工资 0.01～10 亿，天数 0.01～31，每日工时 0.01～24。","检查设置"); return;
            }
            TimeSpan end;
            if (!TimeSpan.TryParseExact(finish.Text.Trim(),@"hh\:mm",System.Globalization.CultureInfo.InvariantCulture,out end)) { tabs.SelectedIndex=1; MessageBox.Show(dialog,"请输入 00:00 到 23:59 之间的下班时间。"); return; }
            int ms=BubbleMs[interval.SelectedIndex];
            try { Microsoft.Win32.Registry.SetValue(AccountKey,"Income",string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0}|{1}|{2}|{3}",p,d,h,end.ToString(@"hh\:mm")));
                Microsoft.Win32.Registry.SetValue(AccountKey,"Wardrobe1",string.Join(",",outfit));Microsoft.Win32.Registry.SetValue(AccountKey,"Dock",dock.IsChecked==true?1:0);
                Microsoft.Win32.Registry.SetValue(AccountKey,"BubbleMs",ms);Microsoft.Win32.Registry.SetValue(AccountKey,"TimeBubble",timeBubble.IsChecked==true?1:0);Microsoft.Win32.Registry.SetValue(AccountKey,"IncomeBubble",incomeBubble.IsChecked==true?1:0); }
            catch (UnauthorizedAccessException) { MessageBox.Show(dialog,"无法保存到当前用户设置。"); return; }
            showTime=timeBubble.IsChecked==true; showIncome=incomeBubble.IsChecked==true;
            extras.Apply(outfit,dock.IsChecked==true); timer.Interval=TimeSpan.FromMilliseconds(ms); timer.IsEnabled=showTime||showIncome;
            pay=p; days=d; hours=h; endTime=end; dialog.DialogResult=true;
        };
        dialog.ShowDialog();
    }
    [STAThread] static void Main() {
        var app = new Application();
        using (var xml = Assembly.GetExecutingAssembly().GetManifestResourceStream("MenuTheme.xaml"))
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(xml));
        Window window;
        using (var xml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cat.xaml"))
            window = (Window)XamlReader.Load(xml);
        window.FontFamily=CartoonFont;
        var scene = (Canvas)window.FindName("Scene");
        var cat = (Canvas)window.FindName("Cat");
        LoadIncome();
        window.Width = 254;
        window.Height = 260;
        Canvas.SetLeft(cat,100);
        var area = SystemParameters.WorkArea;
        window.Left = area.Right - window.Width - 30;
        window.Top = area.Bottom - window.Height - 20;
        var book=new MemoBook(window,AccountKey);
        var savedMs=Microsoft.Win32.Registry.GetValue(AccountKey,"BubbleMs",1000);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(savedMs is int && Array.IndexOf(BubbleMs,(int)savedMs)>=0?(int)savedMs:1000) };
        var menu = new ContextMenu { FontFamily=CartoonFont };
        var chat=new CatChat(window,cat,menu);
        new CatMusic(window,menu);
        new CatNovels(window,menu);
        new CatGames(window,chat,menu);
        chat.ShakeStarting+=delegate {for(int i=scene.Children.Count-1;i>=0;i--){var element=scene.Children[i] as FrameworkElement;if(element!=null && object.Equals(element.Tag,"FloatingBubble"))scene.Children.RemoveAt(i);}};
        var extras=new CatExtras(window,scene,cat,menu,AccountKey,WorkProgress);
        AttachSummary(window,scene,cat,book,extras);
        timer.Tick += delegate { if(!extras.Quiet && !chat.ShakeVisible && IsWorking(DateTime.Now)) Bubble(scene,timer.Interval); };
        var memos=new MenuItem { Header="喵喵备忘" }; memos.Click+=delegate { book.Open(); }; menu.Items.Add(memos);
        var income = new MenuItem { Header = "喵喵设置" };
        income.Click += delegate { Settings(window,extras,timer); };
        menu.Items.Add(income);
        var exit = new MenuItem { Header = "退出喵喵" };
        exit.Click += delegate { window.Close(); };
        menu.Items.Add(exit);
        cat.ContextMenu = menu;
        var previous=Microsoft.Win32.Registry.GetValue(AccountKey,"Bubbles",1);
        showTime=!object.Equals(Microsoft.Win32.Registry.GetValue(AccountKey,"TimeBubble",previous),0);
        showIncome=!object.Equals(Microsoft.Win32.Registry.GetValue(AccountKey,"IncomeBubble",previous),0);
        window.Loaded += delegate { timer.IsEnabled=showTime||showIncome; };
        window.Closed += delegate { timer.Stop(); };
        app.Run(window);
    }

    static bool IsWorking(DateTime now) {
        var end=now.Date+endTime;
        if(now>=end) end=end.AddDays(1);
        return now>=end-TimeSpan.FromHours((double)hours);
    }
    static double WorkProgress(DateTime now) {
        var shift=TimeSpan.FromHours((double)hours); var end=now.Date+endTime;
        if(now>=end.AddDays(1)-shift) end=end.AddDays(1);
        return Math.Max(0,Math.Min(1,1-(end-now).TotalSeconds/shift.TotalSeconds));
    }
    static void AttachSummary(Window window, Canvas scene, Canvas cat, MemoBook book, CatExtras extras) {
        var total=new TextBlock { FontWeight=FontWeights.Bold, Foreground=Brushes.SaddleBrown };
        var clock=new TextBlock { Foreground=Brushes.DarkSlateGray };
        var stack=new StackPanel(); stack.Children.Add(total); stack.Children.Add(clock);
        var next=new TextBlock { MaxWidth=222, TextTrimming=TextTrimming.CharacterEllipsis, Margin=new Thickness(0,3,0,0), Foreground=Brushes.Teal, Cursor=Cursors.Hand };
        next.MouseLeftButtonUp+=delegate {book.OpenToday();}; stack.Children.Add(next);
        var card=new Border { Child=stack, Background=Brushes.Cornsilk, BorderBrush=Brushes.Sienna, BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(12), Padding=new Thickness(10,5,10,5), Visibility=Visibility.Collapsed };
        scene.Children.Add(card); Canvas.SetTop(card,176);
        Action refresh=delegate {
            DateTime now=DateTime.Now, midnight=now.Date, end=midnight+endTime;
            TimeSpan shift=TimeSpan.FromHours((double)hours);
            double seconds=0;
            // A night shift can contribute both early morning and late evening hours today.
            for (int i=0;i<=1;i++) {
                DateTime stop=end.AddDays(i), start=stop-shift;
                seconds+=Math.Max(0,((now<stop?now:stop)-(start>midnight?start:midnight)).TotalSeconds);
            }
            total.Text=pay==0 ? "今日收入：请右键设置工资" : "今日收入：¥"+(pay/days*(decimal)seconds/(hours*3600m)).ToString("N2");
            if (now>=end && now>=end.AddDays(1)-shift) end=end.AddDays(1);
            clock.Text=now>=end ? "已下班啦！" : "下班倒计时："+TimeSpan.FromSeconds(Math.Ceiling((end-now).TotalSeconds)).ToString(@"hh\:mm\:ss");
            var pendingNote=book.NextToday(now);
            next.Text=pendingNote; next.ToolTip=pendingNote; next.Visibility=pendingNote==null?Visibility.Collapsed:Visibility.Visible;
            card.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Canvas.SetLeft(card,Math.Max(0,Math.Min(window.Width-card.DesiredSize.Width,162-card.DesiredSize.Width/2)));
        };
        var ticker=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        ticker.Tick+=delegate { refresh(); }; window.Closed+=delegate { ticker.Stop(); };
        Point down=new Point(); bool pending=false;
        cat.ToolTip="单击查看今日收入和下班倒计时 · 拖动移动 · 右键设置";
        cat.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) { down=e.GetPosition(window); pending=cat.CaptureMouse(); };
        cat.LostMouseCapture+=delegate { pending=false; };
        cat.MouseMove+=delegate(object s,MouseEventArgs e) {
            if (!pending || e.LeftButton!=MouseButtonState.Pressed) return;
            Vector delta=e.GetPosition(window)-down;
            if (Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance) return;
            pending=false; cat.ReleaseMouseCapture(); extras.Drag();
        };
        cat.MouseLeftButtonUp+=delegate {
            if (!pending) return;
            pending=false; cat.ReleaseMouseCapture();
            if (card.Visibility==Visibility.Visible) { card.Visibility=Visibility.Collapsed; ticker.Stop(); }
            else { card.Visibility=Visibility.Visible; refresh(); ticker.Start(); }
        };
    }

    static void Bubble(Canvas scene, TimeSpan interval) {
        var ink = new SolidColorBrush(Color.FromRgb(113,74,66));
        if(showTime) TimeBubble(scene,interval,ink);
        if(!showIncome || pay==0)return;
        IncomeBubble(scene,interval,ink);
    }
    static void TimeBubble(Canvas scene,TimeSpan interval,Brush ink) {
        var bubble = new Canvas { Width = 59, Height = 36, IsHitTestVisible = false };
        bubble.Children.Add(new System.Windows.Shapes.Path {
            Data = Geometry.Parse("M 14,2 H 45 Q 56,2 56,14 Q 56,26 45,26 H 24 L 15,33 L 16,26 H 14 Q 3,26 3,14 Q 3,2 14,2 Z"),
            Fill = new SolidColorBrush(Color.FromRgb(255,249,222)), Stroke = ink, StrokeThickness = 2.5,
            StrokeLineJoin = PenLineJoin.Round });
        var text = new TextBlock { Text = "-" + interval.TotalSeconds.ToString("0.#") + "s", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = ink, Width = 59, TextAlignment = TextAlignment.Center };
        Canvas.SetTop(text, 2); bubble.Children.Add(text);
        Float(scene,bubble,184,interval);
    }
    static void IncomeBubble(Canvas scene,TimeSpan interval,Brush ink) {
        decimal earned = pay / (days * hours * 3600m) * (decimal)interval.TotalSeconds;
        string amount = earned.ToString("0.####");
        if (amount == "0") amount = earned.ToString("G3");
        var row = new StackPanel { Orientation=Orientation.Horizontal };
        var coin = new Border { Width=21, Height=21, CornerRadius=new CornerRadius(11), Background=Brushes.Gold, BorderBrush=Brushes.DarkGoldenrod, BorderThickness=new Thickness(2), Child=new TextBlock { Text="★", Foreground=Brushes.DarkGoldenrod, HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center } };
        row.Children.Add(new TextBlock { Text="+"+amount, FontSize=15, FontWeight=FontWeights.Bold, Foreground=ink, Margin=new Thickness(0,0,3,0), VerticalAlignment=VerticalAlignment.Center });
        row.Children.Add(coin);
        var badge=new Border { Child=row, Background=Brushes.LemonChiffon, BorderBrush=ink, BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(13), Padding=new Thickness(5,2,6,2), IsHitTestVisible=false };
        badge.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        Float(scene,badge,Math.Max(2,178-badge.DesiredSize.Width),interval);
    }
    static void Float(Canvas scene, FrameworkElement bubble, double left, TimeSpan interval) {
        bubble.Tag="FloatingBubble"; Canvas.SetLeft(bubble,left); Canvas.SetTop(bubble,53); scene.Children.Add(bubble);
        double ms=Math.Min(940,interval.TotalMilliseconds*.94);
        var scale = new ScaleTransform(.65,.65,18,32);
        bubble.RenderTransform = scale;
        var pop = new DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(220)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,pop); scale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
        bubble.BeginAnimation(Canvas.TopProperty,new DoubleAnimation(53,5,TimeSpan.FromMilliseconds(ms)));
        var fade = new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(ms*.34)) { BeginTime = TimeSpan.FromMilliseconds(ms*.66) };
        fade.Completed += delegate { scene.Children.Remove(bubble); };
        bubble.BeginAnimation(UIElement.OpacityProperty,fade);
    }
}
