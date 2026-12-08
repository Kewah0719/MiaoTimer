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
    readonly MenuItem focus=new MenuItem(); readonly TextBlock status=new TextBlock { FontWeight=FontWeights.Bold, Foreground=Brushes.SaddleBrown };
    readonly Func<DateTime,double> progress; readonly Path fill=new Path();
    readonly FrameworkElement study; readonly Border badge; readonly ContextMenu menu;
    DateTime until; bool studying,hidden,enabled,dragging; int side; Rect bounds;
    public bool Quiet {get{return studying || hidden;}}
    public int Coat {get;private set;} public bool Scarf {get;private set;} public bool Dock {get{return enabled;}}
    public static readonly string[] Coats={"奶油橘","云朵灰","桃花粉"};
    public void Apply(int coat,bool scarf,bool dock){
        string[] fur={"#FFE0AA","#CFD9DF","#FFD1D7"},tails={"#FFBE82","#A0ADB6","#EFA6AE"};
        Coat=coat;Scarf=scarf;enabled=dock;
        ((Path)w.FindName("Coat")).Fill=ColorBrush(fur[coat]);((Path)w.FindName("Tail")).Stroke=ColorBrush(tails[coat]);
        ((Path)w.FindName("Scarf")).Visibility=scarf?Visibility.Visible:Visibility.Collapsed;
        if(!dock && side!=0){ tuck.Stop();Reveal();side=0;scene.Background=null; }
    }
    public CatExtras(Window w,Canvas scene,Canvas cat,ContextMenu menu,string key,Func<DateTime,double> progress) {
        this.w=w;this.scene=scene;this.cat=cat;this.key=key;this.menu=menu;this.progress=progress;
        study=(FrameworkElement)w.FindName("Study");
        var fish=new Canvas {Width=92,Height=14,Background=Brushes.Transparent};
        var bones=Geometry.Parse("M 4,7 L 84,7 M 3,2 L 10,7 L 3,12 M 20,2 L 25,7 L 20,12 M 31,2 L 36,7 L 31,12 M 42,2 L 47,7 L 42,12 M 53,2 L 58,7 L 53,12 M 64,2 L 69,7 L 64,12 M 77,2 Q 89,2 91,7 Q 88,12 77,12 Z");
        fish.Children.Add(new Path { Data=bones,Stroke=Brushes.BurlyWood,StrokeThickness=2 });
        fill.Data=bones;fill.Stroke=Brushes.Teal;fill.StrokeThickness=2.5;fish.Children.Add(fill);
        Canvas.SetLeft(fish,112);Canvas.SetTop(fish,155);scene.Children.Add(fish);
        badge=new Border {Child=status,Padding=new Thickness(8,3,8,3),CornerRadius=new CornerRadius(9),Background=Brushes.LemonChiffon,Visibility=Visibility.Collapsed};
        Canvas.SetLeft(badge,105);Canvas.SetTop(badge,43);scene.Children.Add(badge);
        Apply(Math.Max(0,Math.Min(2,Read("Coat",0))),Read("Scarf",0)==1,Read("Dock",1)==1);
        focus.Header="开始专注 · 25 分钟";menu.Items.Add(focus);focus.Click+=delegate {if(studying)End(false);else {studying=true;until=DateTime.UtcNow.AddMinutes(25);study.Visibility=badge.Visibility=Visibility.Visible;Tick();}};
        pulse.Tick+=delegate {Tick();fish.ToolTip="下班进度："+progress(DateTime.Now).ToString("P0");};
        w.Loaded+=delegate {Tick();pulse.Start();};w.Closed+=delegate {pulse.Stop();tuck.Stop();};
        w.MouseEnter+=delegate {tuck.Stop();if(hidden)Reveal();};w.MouseLeave+=delegate {Schedule();};menu.Closed+=delegate {Schedule();};
        tuck.Tick+=delegate {tuck.Stop();if(side!=0&&!dragging&&!w.IsMouseOver&&!menu.IsOpen)Hide();};
    }
    static Brush ColorBrush(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    int Read(string name,int fallback){var n=Registry.GetValue(key,name,fallback);return n is int?(int)n:fallback;}
    void Tick(){fill.Clip=new RectangleGeometry(new Rect(0,0,93*progress(DateTime.Now),14));if(!studying)return;
        var left=until-DateTime.UtcNow;if(left<=TimeSpan.Zero){End(true);return;} status.Text="专注 "+TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds)).ToString(@"mm\:ss");focus.Header="结束专注 · "+status.Text.Substring(3);
    }
    void End(bool done){studying=false;study.Visibility=badge.Visibility=Visibility.Collapsed;focus.Header="开始专注 · 25 分钟";if(!done)return;
        var stretch=new ScaleTransform(1,1,60,70);cat.RenderTransform=stretch;stretch.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,1.15,TimeSpan.FromMilliseconds(550)){AutoReverse=true});System.Media.SystemSounds.Asterisk.Play();}
    void Schedule(){if(side!=0&&!hidden&&!dragging){tuck.Stop();tuck.Start();}}
    void Reveal(){if(side==0)return;hidden=false;scene.Clip=null;scene.Background=Brushes.Transparent;w.Left=side<0?bounds.Left:bounds.Right-w.Width;}
    void Hide(){hidden=true;scene.Background=null;double x=side<0?159:106;scene.Clip=new RectangleGeometry(new Rect(x,76,54,75));w.Left=side<0?bounds.Left-x:bounds.Right-x-54;}
    public void Drag(){dragging=true;tuck.Stop();scene.Background=null;scene.Clip=null;hidden=false;side=0;
        try{w.DragMove();}finally{dragging=false;}
        if(!enabled)return;
        var cursor=System.Windows.Forms.Cursor.Position;var screen=System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;
        var a=w.PointFromScreen(new Point(screen.Left,screen.Top));var b=w.PointFromScreen(new Point(screen.Right,screen.Bottom));bounds=new Rect(w.Left+a.X,w.Top+a.Y,b.X-a.X,b.Y-a.Y);
        if(w.Left+110<=bounds.Left+28)side=-1;else if(w.Left+216>=bounds.Right-28)side=1;
        if(side!=0){w.Top=Math.Max(bounds.Top,Math.Min(w.Top,bounds.Bottom-w.Height));Hide();}
    }
}
