using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

sealed class CatExtras {
    readonly Window w; readonly Canvas scene,cat; readonly string key;
    readonly DispatcherTimer pulse=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer tuck=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(650) };
    readonly MenuItem focus=new MenuItem();
    readonly TextBlock countdown=new TextBlock{FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center};
    readonly Func<DateTime,double> progress; readonly Path fill=new Path();
    readonly FrameworkElement study; readonly ContextMenu menu;
    public event Action<bool> FocusChanged;
    readonly ScaleTransform pose=new ScaleTransform(1,1,60,71);readonly RotateTransform nod=new RotateTransform(0,60,70);FrameworkElement ears;bool radioPlaying;int beats;DateTime lastAlert;
    public void RadioPlaying(bool playing){radioPlaying=playing;beats=0;if(!playing)nod.BeginAnimation(RotateTransform.AngleProperty,null);}
    public void PrickEars(){if(Quiet||DateTime.UtcNow-lastAlert<TimeSpan.FromSeconds(2))return;lastAlert=DateTime.UtcNow;ears.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(620)){FillBehavior=FillBehavior.Stop});}
    public int FocusMinutes {get;private set;}
    public void SetFocusMinutes(int minutes){FocusMinutes=Math.Max(1,Math.Min(180,minutes));if(!studying)focus.ToolTip="开始 "+FocusMinutes+" 分钟专注";}
    DateTime until; bool studying,hidden,enabled,dragging; int side; Rect bounds;
    public bool Quiet {get{return studying || hidden;}}
    public int[] Outfit {get;private set;} public bool Dock {get{return enabled;}}
    public void Apply(int[] outfit,bool dock){
        Outfit=(int[])outfit.Clone();enabled=dock;Wardrobe.Render(w,Outfit);
        if(!dock && side!=0){ tuck.Stop();Reveal();side=0;scene.Background=null; }
    }
    public CatExtras(Window w,Canvas scene,Canvas cat,ContextMenu menu,string key,Func<DateTime,double> progress) {
        this.w=w;this.scene=scene;this.cat=cat;this.key=key;this.menu=menu;this.progress=progress;
        study=(FrameworkElement)w.FindName("Study");
        ears=(FrameworkElement)w.FindName("AlertEars");var transforms=new TransformGroup();transforms.Children.Add(pose);transforms.Children.Add(nod);((FrameworkElement)w.FindName("PetPose")).RenderTransform=transforms;
        FocusChanged+=delegate(bool active){nod.BeginAnimation(RotateTransform.AngleProperty,null);ears.BeginAnimation(UIElement.OpacityProperty,null);pose.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(active?.78:1,TimeSpan.FromMilliseconds(350)));};
        var clock=new Border{Child=countdown,Width=72,CornerRadius=new CornerRadius(10),Padding=new Thickness(4,2,4,2),BorderThickness=new Thickness(1),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        clock.SetResourceReference(Border.BackgroundProperty,"ThemeHeader");clock.SetResourceReference(Border.BorderBrushProperty,"ThemeBubbleInk");countdown.SetResourceReference(TextBlock.ForegroundProperty,"ThemeBubbleInk");
        Canvas.SetLeft(clock,(cat.Width-clock.Width)/2);Canvas.SetTop(clock,-26);cat.Children.Add(clock);
        FocusChanged+=delegate(bool active){clock.Visibility=active?Visibility.Visible:Visibility.Collapsed;};
        var fish=new Canvas {Width=92,Height=14,Background=Brushes.Transparent};
        var bones=Geometry.Parse("M 4,7 L 84,7 M 3,2 L 10,7 L 3,12 M 20,2 L 25,7 L 20,12 M 31,2 L 36,7 L 31,12 M 42,2 L 47,7 L 42,12 M 53,2 L 58,7 L 53,12 M 64,2 L 69,7 L 64,12 M 77,2 Q 89,2 91,7 Q 88,12 77,12 Z");
        fish.Children.Add(new Path { Data=bones,Stroke=Brushes.BurlyWood,StrokeThickness=2 });
        fill.Data=bones;fill.Stroke=Brushes.Teal;fill.StrokeThickness=2.5;fish.Children.Add(fill);
        Canvas.SetLeft(fish,112);Canvas.SetTop(fish,155);scene.Children.Add(fish);
        Apply(Wardrobe.Load(key,Read("Coat",0),Read("Scarf",0)==1),Read("Dock",1)==1);
        focus.Header="喵喵专注";SetFocusMinutes(Read("FocusMinutes",25));menu.Items.Add(focus);focus.Click+=delegate {if(studying)End(false);else {studying=true;until=DateTime.UtcNow.AddMinutes(FocusMinutes);study.Visibility=Visibility.Visible;if(FocusChanged!=null)FocusChanged(true);Tick();}};
        pulse.Tick+=delegate {Tick();fish.ToolTip="下班进度："+progress(DateTime.Now).ToString("P0");};
        w.Loaded+=delegate {Tick();pulse.Start();};w.Closed+=delegate {pulse.Stop();tuck.Stop();};
        w.MouseEnter+=delegate {tuck.Stop();if(hidden)Reveal();};w.MouseLeave+=delegate {Schedule();};menu.Closed+=delegate {Schedule();};
        tuck.Tick+=delegate {tuck.Stop();if(side!=0&&!dragging&&!w.IsMouseOver&&!menu.IsOpen)Hide();};
    }
    static Brush ColorBrush(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    int Read(string name,int fallback){var n=Registry.GetValue(key,name,fallback);return n is int?(int)n:fallback;}
    void Tick(){fill.Clip=new RectangleGeometry(new Rect(0,0,93*progress(DateTime.Now),14));if(!studying){if(radioPlaying&&!hidden&&++beats%7==0)nod.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,4,TimeSpan.FromMilliseconds(260)){AutoReverse=true,FillBehavior=FillBehavior.Stop});return;}
        var left=until-DateTime.UtcNow;if(left<=TimeSpan.Zero){End(true);return;}int seconds=(int)Math.Ceiling(left.TotalSeconds);countdown.Text=(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");focus.Header="结束专注";focus.ToolTip="点击提前结束";
    }
    void End(bool done){studying=false;study.Visibility=Visibility.Collapsed;focus.Header="喵喵专注";SetFocusMinutes(FocusMinutes);if(FocusChanged!=null)FocusChanged(false);if(!done)return;
        pose.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.78,1.15,TimeSpan.FromMilliseconds(550)){AutoReverse=true,FillBehavior=FillBehavior.Stop});System.Media.SystemSounds.Asterisk.Play();}
    void Schedule(){if(side!=0&&!hidden&&!dragging){tuck.Stop();tuck.Start();}}
    void Reveal(){if(side==0)return;hidden=false;scene.Clip=null;scene.Background=Brushes.Transparent;w.Left=side<0?bounds.Left:bounds.Right-w.Width;}
    void Hide(){hidden=true;scene.Background=null;double x=side<0?159:106;scene.Clip=new RectangleGeometry(new Rect(x,76,54,75));w.Left=(side<0?bounds.Left-x:bounds.Right-x-54)-scene.Margin.Left;}
    public void Drag(){dragging=true;tuck.Stop();scene.Background=null;scene.Clip=null;hidden=false;side=0;
        try{w.DragMove();}finally{dragging=false;}
        if(!enabled)return;
        var cursor=System.Windows.Forms.Cursor.Position;var screen=System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;
        var a=w.PointFromScreen(new Point(screen.Left,screen.Top));var b=w.PointFromScreen(new Point(screen.Right,screen.Bottom));bounds=new Rect(w.Left+a.X,w.Top+a.Y,b.X-a.X,b.Y-a.Y);
        double origin=w.Left+scene.Margin.Left;if(origin+110<=bounds.Left+28)side=-1;else if(origin+216>=bounds.Right-28)side=1;
        if(side!=0){w.Top=Math.Max(bounds.Top,Math.Min(w.Top,bounds.Bottom-w.Height));Hide();}
    }
}
