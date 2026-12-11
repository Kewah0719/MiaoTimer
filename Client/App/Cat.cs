using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

partial class CatApp {
    static readonly FontFamily CartoonFont = new FontFamily("Comic Sans MS, YouYuan, Microsoft YaHei UI");
    const string AccountKey = @"HKEY_CURRENT_USER\Software\MiaoTimer";
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    static void MaintainPetLayer(Window pet){
        var check=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        Action restore=delegate{if(!pet.IsVisible||pet.WindowState==WindowState.Minimized)return;var h=new WindowInteropHelper(pet).Handle;
            if(h!=IntPtr.Zero&&(GetWindowStyle(h,-20)&8)==0)SetWindowPos(h,new IntPtr(-1),0,0,0,0,0x13); // TOPMOST, no move/resize/activation
        };check.Tick+=delegate{restore();};pet.Loaded+=delegate{restore();check.Start();};pet.Closed+=delegate{check.Stop();};
    }
    [STAThread] static void Main(string[] args) {
        if(args.Length>0&&args[0]=="--apply-update"){Environment.ExitCode=ClientUpdate.Apply(args);return;}
        if(args.Length==1 && args[0]=="--fm-player"){Environment.ExitCode=FmPlayer.Run();return;}
        var app = new Application();
        var savedOpacity=Microsoft.Win32.Registry.GetValue(AccountKey,"BubbleOpacity",100);
        app.Resources["DesktopBubbleOpacity"]=savedOpacity is int?Math.Max(0,Math.Min(100,(int)savedOpacity))/100.0:1.0;
        var savedTheme=Microsoft.Win32.Registry.GetValue(AccountKey,"InterfaceTheme",0);
        ApplyTheme(savedTheme is int?(int)savedTheme:0);
        using (var xml = Assembly.GetExecutingAssembly().GetManifestResourceStream("MenuTheme.xaml"))
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(xml));
        Window window;
        using (var xml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cat.xaml"))
            window = (Window)XamlReader.Load(xml);
        window.FontFamily=CartoonFont;
        MaintainPetLayer(window);
        var scene = (Canvas)window.FindName("Scene");
        var cat = (Canvas)window.FindName("Cat");
        LoadIncome();
        const int newsSpace=60;
        scene.Margin=new Thickness(newsSpace,0,0,0);
        window.Width = 254+newsSpace;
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
        var radio=new CatMusic(window,menu);
        new CatNovels(window,menu);
        new CatGames(window,chat,menu);
        // 暂停水族馆，待玩法调整后恢复入口。
        // new CatAquarium(window,cat,menu,AccountKey);
        Action clearFloating=delegate {for(int i=scene.Children.Count-1;i>=0;i--){var element=scene.Children[i] as FrameworkElement;if(element!=null && object.Equals(element.Tag,"FloatingBubble"))scene.Children.RemoveAt(i);}};
        chat.ShakeStarting+=clearFloating;chat.NoteStarting+=clearFloating;
        var weather=new CatWeather(window,scene,AccountKey);
        var news=new CatNews(window,scene,menu,AccountKey);
        var memos=new MenuItem { Header="喵喵备忘" }; memos.Click+=delegate { book.Open(); }; menu.Items.Add(memos);
        var extras=new CatExtras(window,scene,cat,menu,AccountKey,WorkProgress);
        radio.PlaybackChanged+=extras.RadioPlaying;chat.MessageArrived+=extras.PrickEars;
        AttachSummary(window,scene,cat,book,extras);
        // Group the persistent desktop cards without changing their individual visibility settings.
        var cards=new Canvas();foreach(var card in System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<Border>(scene.Children))){scene.Children.Remove(card);cards.Children.Add(card);}scene.Children.Add(cards);
        extras.FocusChanged+=delegate(bool active){cards.Visibility=active?Visibility.Collapsed:Visibility.Visible;if(active)clearFloating();chat.SetFocusMode(active);};
        timer.Tick += delegate { if(!extras.Quiet && !chat.ShakeVisible && !chat.NoteVisible && IsWorking(DateTime.Now)) Bubble(scene,timer.Interval); };
        var income = new MenuItem { Header = "喵喵设置" };
        income.Click += delegate { Settings(window,extras,timer,weather,news); };
        menu.Items.Add(income);
        new ClientUpdate(window,menu);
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

}
