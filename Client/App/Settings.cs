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
    // Name, window background, title bar, secondary accent.
    static readonly string[,] Themes={
        {"奶油杏","#FFFAEF","#FFE0AA","#9BD7C2"},
        {"薄荷绿","#F2FBF6","#BCE8D2","#AADACB"},
        {"晴空蓝","#F3F9FF","#C2E1FC","#A8D4EB"},
        {"樱花粉","#FFF6F8","#F8CCDB","#ECC0D5"},
        {"薰衣草紫","#FAF7FF","#DFCEF6","#CCC1EB"}
    };
    static int currentTheme;
    static SolidColorBrush ThemeBrush(int index,int column){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(Themes[index,column]));}
    static void ApplyTheme(int index){
        currentTheme=index>=0 && index<Themes.GetLength(0)?index:0;
        var r=Application.Current.Resources;
        r["ThemeSurface"]=ThemeBrush(currentTheme,1);r["ThemeHeader"]=ThemeBrush(currentTheme,2);r["ThemeAccent"]=ThemeBrush(currentTheme,3);
        r["ThemeBubbleInk"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(new[]{"#654439","#244D40","#254866","#633748","#493861"}[currentTheme]));
    }
    static decimal pay, days = 22, hours = 8;
    static TimeSpan endTime = TimeSpan.FromHours(18);
    static TimeSpan startTime=TimeSpan.FromHours(9), lunchTime=TimeSpan.FromHours(12);
    static int lunchMinutes=60;
    static bool Clock(string s,out TimeSpan t){return TimeSpan.TryParseExact(s.Trim(),@"hh\:mm",System.Globalization.CultureInfo.InvariantCulture,out t);}
    static TimeSpan Offset(TimeSpan from,TimeSpan to){return TimeSpan.FromTicks((to-from+TimeSpan.FromDays(1)).Ticks%TimeSpan.TicksPerDay);}
    static TimeSpan Span(TimeSpan start,TimeSpan end){return start==end?TimeSpan.FromDays(1):Offset(start,end);}
    static bool NetHours(TimeSpan start,TimeSpan end,TimeSpan lunch,int minutes,out decimal h){var span=Span(start,end);h=(decimal)(span.TotalMinutes-minutes)/60m;return minutes>=0 && h>0 && (minutes==0 || Offset(start,lunch).TotalMinutes+minutes<=span.TotalMinutes);}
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
            // Legacy settings used only a duration and finish time, with no lunch break.
            startTime=Offset(TimeSpan.FromMinutes(Math.Round((double)hours*60)),endTime);lunchMinutes=0;
            var saved=Microsoft.Win32.Registry.GetValue(AccountKey,"WorkSchedule",null) as string;
            var parts=(saved??"").Split('|');TimeSpan st,et,lt;int mins;decimal net;
            if(parts.Length==4&&Clock(parts[0],out st)&&Clock(parts[1],out et)&&Clock(parts[2],out lt)&&int.TryParse(parts[3],out mins)&&NetHours(st,et,lt,mins,out net)){startTime=st;endTime=et;lunchTime=lt;lunchMinutes=mins;hours=net;}
        }
    }
    static TextBox Field(StackPanel panel, string title, string value) {
        panel.Children.Add(new TextBlock { Text=title, Margin=new Thickness(0,10,0,3) });
        var box=new TextBox { Text=value, Padding=new Thickness(5) }; panel.Children.Add(box); return box;
    }
    static readonly int[] BubbleMs={500,1000,2000,3000,5000,10000,30000,60000};
    static bool showTime,showIncome;
    static Window settingsWindow;
    static void Settings(Window owner,CatExtras extras,DispatcherTimer timer,CatWeather weather,CatNews news) {
        if(settingsWindow!=null){settingsWindow.Activate();return;}
        var ink=new SolidColorBrush(Color.FromRgb(113,74,66));
        var peach=ThemeBrush(currentTheme,2);
        var mint=ThemeBrush(currentTheme,3);
        var dialog=new Window { Title="秒秒喵 · 设置", WindowStartupLocation=WindowStartupLocation.CenterScreen, Width=360, SizeToContent=SizeToContent.Height, WindowStyle=WindowStyle.None, AllowsTransparency=true, ResizeMode=ResizeMode.NoResize, Background=Brushes.Transparent, Foreground=ink };
        dialog.FontFamily=CartoonFont;dialog.Width=500;
        var frame=new StackPanel();
        dialog.Content=new Border { Child=frame, Background=ThemeBrush(currentTheme,1), BorderBrush=ink, BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(18) };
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
        var tabs=new TabControl { Margin=new Thickness(0,12,0,0), Padding=new Thickness(12), BorderBrush=ink, BorderThickness=new Thickness(2), Height=285 };
        tabs.SetResourceReference(Control.BackgroundProperty,"ThemeSurface");
        panel.Children.Add(tabs);
        var money=new StackPanel(); var schedule=new StackPanel();
        tabs.Items.Add(new TabItem { Header="金币收入", Content=money, Background=peach, Foreground=ink, Padding=new Thickness(14,6,14,6) });
        tabs.Items.Add(new TabItem { Header="工作时间", Content=schedule, Background=mint, Foreground=ink, Padding=new Thickness(14,6,14,6) });
        var dress=new StackPanel(); var behavior=new StackPanel();
        tabs.Items.Add(new TabItem { Header="喵咪装扮",Content=dress,Background=peach,Foreground=ink,Padding=new Thickness(14,6,14,6) });
        tabs.Items.Add(new TabItem { Header="桌面行为",Content=new ScrollViewer{Content=behavior,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Background=mint,Foreground=ink,Padding=new Thickness(14,6,14,6) });
        var outfit=Wardrobe.Editor(dress,extras.Outfit,dialog);
        var sky=new StackPanel();var weatherTab=new TabItem{Header="天气与新闻",Content=new ScrollViewer{Content=sky,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Background=peach,Padding=new Thickness(8,6,8,6)};tabs.Items.Add(weatherTab);
        var skyOn=new CheckBox{Content="显示天气气泡",IsChecked=weather.Enabled};sky.Children.Add(skyOn);
        var autoCity=new CheckBox{Content="自动定位城市（按网络 IP）",IsChecked=weather.AutoCity,Margin=new Thickness(0,5,0,0)};sky.Children.Add(autoCity);
        var province=Field(sky,"省份（自动定位失败时备用）",weather.Province);var city=Field(sky,"城市（自动定位失败时备用）",weather.City);
        sky.Children.Add(new TextBlock{Text="腾讯天气 · 每 10 分钟更新",Margin=new Thickness(0,8,0,0),Foreground=ink});
        var newsOn=new CheckBox{Content="显示新闻快讯（每 10 秒轮播）",IsChecked=news.Enabled,Margin=new Thickness(0,8,0,0)};sky.Children.Add(newsOn);
        Action<string> section=delegate(string text){var headingBar=new Border{CornerRadius=new CornerRadius(7),Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,6,4,5),Child=new TextBlock{Text=text,FontWeight=FontWeights.Bold}};headingBar.SetResourceReference(Border.BackgroundProperty,"ThemeHeader");behavior.Children.Add(headingBar);};
        section("桌面气泡");var switches=new WrapPanel();behavior.Children.Add(switches);
        var timeBubble=new CheckBox {Content="显示计时气泡",IsChecked=showTime,Margin=new Thickness(0,0,16,0)}; switches.Children.Add(timeBubble);
        var incomeBubble=new CheckBox {Content="显示收入气泡",IsChecked=showIncome}; switches.Children.Add(incomeBubble);
        var opacity=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,Value=(double)Application.Current.Resources["DesktopBubbleOpacity"]*100};
        var opacityLabel=new TextBlock{Margin=new Thickness(0,8,0,3)};behavior.Children.Add(opacityLabel);behavior.Children.Add(opacity);
        Action opacityPreview=delegate{opacityLabel.Text="气泡不透明度："+Math.Round(opacity.Value)+"%";Application.Current.Resources["DesktopBubbleOpacity"]=opacity.Value/100.0;};opacityPreview();opacity.ValueChanged+=delegate{opacityPreview();};
        System.Windows.Automation.AutomationProperties.SetName(opacity,"桌面气泡不透明度");
        behavior.Children.Add(new TextBlock {Text="气泡间隔",Margin=new Thickness(0,12,0,3)});
        var interval=new ComboBox(); foreach(int ms in BubbleMs)interval.Items.Add((ms/1000.0)+" 秒"); interval.SelectedIndex=Array.IndexOf(BubbleMs,(int)timer.Interval.TotalMilliseconds); behavior.Children.Add(interval);
        section("外观与停靠");var dock=new CheckBox {Content="拖到屏幕边缘时自动收纳",IsChecked=extras.Dock}; behavior.Children.Add(dock);
        behavior.Children.Add(new TextBlock{Text="界面主题颜色",Margin=new Thickness(0,8,0,3)});
        var themes=new ComboBox{ToolTip="选择颜色后点击保存设置"};behavior.Children.Add(themes);
        for(int i=0;i<Themes.GetLength(0);i++){
            var choice=new StackPanel{Orientation=Orientation.Horizontal};
            choice.Children.Add(new Border{Width=20,Height=14,CornerRadius=new CornerRadius(4),Background=ThemeBrush(i,2),Margin=new Thickness(0,0,6,0)});
            choice.Children.Add(new TextBlock{Text=Themes[i,0]});themes.Items.Add(choice);
        }
        themes.SelectedIndex=currentTheme;
        section("喵喵专注");var focusRow=new WrapPanel();behavior.Children.Add(focusRow);
        focusRow.Children.Add(new TextBlock{Text="每次时长",VerticalAlignment=VerticalAlignment.Center});var focusMinutes=new TextBox{Text=extras.FocusMinutes.ToString(),Width=58,MaxLength=3,TextAlignment=TextAlignment.Center,Padding=new Thickness(4),Margin=new Thickness(8,0,5,0)};focusRow.Children.Add(focusMinutes);System.Windows.Automation.AutomationProperties.SetName(focusMinutes,"专注时长（分钟）");focusRow.Children.Add(new TextBlock{Text="分钟",VerticalAlignment=VerticalAlignment.Center});
        behavior.Children.Add(new TextBlock{Text="可设 1–180 分钟，保存后从下次专注开始生效。",FontSize=12,Foreground=Brushes.DimGray,Margin=new Thickness(0,4,0,2)});
        money.Children.Add(new TextBlock { Text="每赚 1 元，小喵就记下 1 枚金币。", Foreground=ink });
        var salary=Field(money,"月工资（元）",pay==0 ? "" : pay.ToString());
        var workdays=Field(schedule,"每月上班天数",days.ToString());
        var times=new Grid();times.ColumnDefinitions.Add(new ColumnDefinition());times.ColumnDefinitions.Add(new ColumnDefinition());schedule.Children.Add(times);
        var left=new StackPanel{Margin=new Thickness(0,0,6,0)};var right=new StackPanel{Margin=new Thickness(6,0,0,0)};times.Children.Add(left);Grid.SetColumn(right,1);times.Children.Add(right);
        var begin=Field(left,"上班时间（HH:mm）",startTime.ToString(@"hh\:mm"));var finish=Field(right,"下班时间（HH:mm）",endTime.ToString(@"hh\:mm"));
        var lunch=Field(left,"午休开始（HH:mm）",lunchTime.ToString(@"hh\:mm"));var duration=Field(right,"午休时长（分钟，0 为不休）",lunchMinutes.ToString());
        var save=new Button { Content="保存设置", Foreground=ink, FontWeight=FontWeights.Bold, Background=mint, BorderBrush=ink, BorderThickness=new Thickness(2), Margin=new Thickness(0,12,0,0), Padding=new Thickness(7), IsDefault=true }; panel.Children.Add(save);
        ((Border)dialog.Content).SetResourceReference(Border.BackgroundProperty,"ThemeSurface");
        ((Border)bar.Parent).SetResourceReference(Border.BackgroundProperty,"ThemeHeader");
        foreach(TabItem tab in tabs.Items)tab.SetResourceReference(Control.BackgroundProperty,tab.Background==mint?"ThemeAccent":"ThemeHeader");
        save.SetResourceReference(Control.BackgroundProperty,"ThemeAccent");
        var feedback=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        feedback.Tick+=delegate{feedback.Stop();save.Content="保存设置";};
        save.Click += delegate {
            feedback.Stop();save.Content="保存设置";
            decimal p,d,h;
            bool noSalary=string.IsNullOrWhiteSpace(salary.Text);
            if (!decimal.TryParse(noSalary?"0":salary.Text,out p) || !decimal.TryParse(workdays.Text,out d) || !Valid(noSalary?1:p,d,1)) {
                tabs.SelectedIndex=!noSalary && (!decimal.TryParse(salary.Text,out p) || p<.01m || p>1000000000m) ? 0 : 1;
                MessageBox.Show(dialog,"请输入有效数字：月工资 0.01～10 亿，天数 0.01～31。","检查设置"); return;
            }
            TimeSpan start,end,rest;int minutes;
            if(!Clock(begin.Text,out start)||!Clock(finish.Text,out end)||!Clock(lunch.Text,out rest)||!int.TryParse(duration.Text,out minutes)||!NetHours(start,end,rest,minutes,out h)){tabs.SelectedIndex=1;MessageBox.Show(dialog,"时间格式为 HH:mm。午休时长须为非负整数，午休须在班次内且不能占满整个班次。");return;}
            int ms=BubbleMs[interval.SelectedIndex];
            int minutesFocus;if(!int.TryParse(focusMinutes.Text.Trim(),out minutesFocus)||minutesFocus<1||minutesFocus>180){tabs.SelectedIndex=3;focusMinutes.Focus();MessageBox.Show(dialog,"专注时长请输入 1–180 之间的整数。");return;}
            string prov=province.Text.Trim(),town=city.Text.Trim();bool showWeather=skyOn.IsChecked==true;if(showWeather&&(prov.Length==0||town.Length==0)){tabs.SelectedItem=weatherTab;MessageBox.Show(dialog,"请填写省份和城市。");return;}
            try { Microsoft.Win32.Registry.SetValue(AccountKey,"Income",string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0}|{1}|{2}|{3}",p,d,h,end.ToString(@"hh\:mm")));
                Microsoft.Win32.Registry.SetValue(AccountKey,"InterfaceTheme",themes.SelectedIndex);
                Microsoft.Win32.Registry.SetValue(AccountKey,"FocusMinutes",minutesFocus);
                Microsoft.Win32.Registry.SetValue(AccountKey,"BubbleOpacity",(int)Math.Round(opacity.Value));
                Microsoft.Win32.Registry.SetValue(AccountKey,"Wardrobe1",string.Join(",",outfit));Microsoft.Win32.Registry.SetValue(AccountKey,"Dock",dock.IsChecked==true?1:0);
                Microsoft.Win32.Registry.SetValue(AccountKey,"WeatherEnabled",showWeather?1:0);Microsoft.Win32.Registry.SetValue(AccountKey,"WeatherProvince",prov);Microsoft.Win32.Registry.SetValue(AccountKey,"WeatherCity",town);
                Microsoft.Win32.Registry.SetValue(AccountKey,"WeatherAutoCity",autoCity.IsChecked==true?1:0);
                Microsoft.Win32.Registry.SetValue(AccountKey,"WorkSchedule",string.Join("|",start.ToString(@"hh\:mm"),end.ToString(@"hh\:mm"),rest.ToString(@"hh\:mm"),minutes.ToString()));
                Microsoft.Win32.Registry.SetValue(AccountKey,"NewsEnabled",newsOn.IsChecked==true?1:0);
                Microsoft.Win32.Registry.SetValue(AccountKey,"BubbleMs",ms);Microsoft.Win32.Registry.SetValue(AccountKey,"TimeBubble",timeBubble.IsChecked==true?1:0);Microsoft.Win32.Registry.SetValue(AccountKey,"IncomeBubble",incomeBubble.IsChecked==true?1:0); }
            catch (UnauthorizedAccessException) { MessageBox.Show(dialog,"无法保存到当前用户设置。"); return; }
            showTime=timeBubble.IsChecked==true; showIncome=incomeBubble.IsChecked==true;
            ApplyTheme(themes.SelectedIndex);
            extras.SetFocusMinutes(minutesFocus);
            weather.Apply(showWeather,prov,town,autoCity.IsChecked==true);
            news.Apply(newsOn.IsChecked==true);
            extras.Apply(outfit,dock.IsChecked==true); timer.Interval=TimeSpan.FromMilliseconds(ms); timer.IsEnabled=showTime||showIncome;
            pay=p; days=d; hours=h; startTime=start;endTime=end;lunchTime=rest;lunchMinutes=minutes;
            save.Content="设置已保存 ✓";feedback.Start();
        };
        settingsWindow=dialog;EventHandler closeSettings=delegate{dialog.Close();};owner.Closed+=closeSettings;
        dialog.Closed+=delegate{owner.Closed-=closeSettings;feedback.Stop();settingsWindow=null;};dialog.Show();
    }
}
