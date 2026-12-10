using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

partial class CatApp {
    static bool IsWorking(DateTime now) {
        var elapsed=Offset(startTime,now.TimeOfDay);var pause=Offset(startTime,lunchTime);
        return elapsed<Span(startTime,endTime)&&(elapsed<pause||elapsed>=pause+TimeSpan.FromMinutes(lunchMinutes));
    }
    static double Worked(DateTime date,DateTime from,DateTime to){
        var start=date+startTime;var end=start+Span(startTime,endTime);var pause=start+Offset(startTime,lunchTime);
        return Overlap(start,end,from,to)-Overlap(pause,pause.AddMinutes(lunchMinutes),from,to);
    }
    static double Overlap(DateTime a,DateTime b,DateTime from,DateTime to){return Math.Max(0,((b<to?b:to)-(a>from?a:from)).TotalSeconds);}
    static DateTime ShiftDate(DateTime now){return now.TimeOfDay<startTime && now<now.Date.AddDays(-1)+startTime+Span(startTime,endTime)?now.Date.AddDays(-1):now.Date;}
    static double WorkProgress(DateTime now) {
        var date=ShiftDate(now);return Math.Min(1,Worked(date,date,now)/((double)hours*3600));
    }
    static void AttachSummary(Window window, Canvas scene, Canvas cat, MemoBook book, CatExtras extras) {
        var total=new TextBlock { FontWeight=FontWeights.Bold, Foreground=Brushes.SaddleBrown };
        var clock=new TextBlock { Foreground=Brushes.DarkSlateGray };
        var stack=new StackPanel(); stack.Children.Add(total); stack.Children.Add(clock);
        var next=new TextBlock { MaxWidth=222, TextTrimming=TextTrimming.CharacterEllipsis, Margin=new Thickness(0,3,0,0), Foreground=Brushes.Teal, Cursor=Cursors.Hand };
        next.MouseLeftButtonUp+=delegate {book.OpenToday();}; stack.Children.Add(next);
        var card=new Border { Child=stack, Background=Brushes.Cornsilk, BorderBrush=Brushes.Sienna, BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(12), Padding=new Thickness(10,5,10,5), Visibility=Visibility.Collapsed };
        card.SetResourceReference(Border.BackgroundProperty,"ThemeSurface");card.SetResourceReference(Border.BorderBrushProperty,"ThemeBubbleInk");card.SetResourceReference(UIElement.OpacityProperty,"DesktopBubbleOpacity");scene.Children.Add(card); Canvas.SetTop(card,176);
        Action refresh=delegate {
            DateTime now=DateTime.Now, midnight=now.Date, end=ShiftDate(now)+startTime+Span(startTime,endTime);
            double seconds=Worked(midnight.AddDays(-1),midnight,now)+Worked(midnight,midnight,now);
            total.Text=pay==0 ? "今日收入：请右键设置工资" : "今日收入：¥"+(pay/days*(decimal)seconds/(hours*3600m)).ToString("N2");
            clock.Text=now>=end ? "已下班啦！" : "下班倒计时："+TimeSpan.FromSeconds(Math.Ceiling((end-now).TotalSeconds)).ToString(@"hh\:mm\:ss");
            var pendingNote=book.NextToday(now);
            next.Text=pendingNote; next.ToolTip=pendingNote; next.Visibility=pendingNote==null?Visibility.Collapsed:Visibility.Visible;
            card.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Canvas.SetLeft(card,Math.Max(0,Math.Min(window.Width-card.DesiredSize.Width,162-card.DesiredSize.Width/2)));
        };
        var ticker=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        ticker.Tick+=delegate { refresh(); }; window.Closed+=delegate { ticker.Stop(); };
        Point down=new Point(); bool pending=false;
        //cat.ToolTip="单击查看今日收入和下班倒计时 · 拖动移动 · 右键设置";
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
        var shape=(System.Windows.Shapes.Path)bubble.Children[0];shape.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"ThemeSurface");shape.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"ThemeBubbleInk");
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
        badge.SetResourceReference(Border.BackgroundProperty,"ThemeHeader");badge.SetResourceReference(Border.BorderBrushProperty,"ThemeBubbleInk");
        Float(scene,badge,Math.Max(2,178-badge.DesiredSize.Width),interval);
    }
    static void Float(Canvas scene, FrameworkElement bubble, double left, TimeSpan interval) {
        bubble.SetResourceReference(UIElement.OpacityProperty,"DesktopBubbleOpacity");
        var layer=new Border{Child=bubble,Tag="FloatingBubble",IsHitTestVisible=false};Canvas.SetLeft(layer,left); Canvas.SetTop(layer,53); scene.Children.Add(layer);
        double ms=Math.Min(940,interval.TotalMilliseconds*.94);
        var scale = new ScaleTransform(.65,.65,18,32);
        bubble.RenderTransform = scale;
        var pop = new DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(220)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,pop); scale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
        layer.BeginAnimation(Canvas.TopProperty,new DoubleAnimation(53,5,TimeSpan.FromMilliseconds(ms)));
        var fade = new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(ms*.34)) { BeginTime = TimeSpan.FromMilliseconds(ms*.66) };
        fade.Completed += delegate { scene.Children.Remove(layer); };
        layer.BeginAnimation(UIElement.OpacityProperty,fade);
    }
}
