using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

sealed class CatAquarium {
    const int W=560,H=235;
    static readonly string[] Species={"金鱼","蓝灯鱼","小丑鱼","孔雀鱼","神仙鱼","斑马鱼","红白锦鲤","紫罗兰斗鱼"};
    static readonly Brush[] ColorsFish={Brushes.SandyBrown,Brushes.DeepSkyBlue,Brushes.Coral,Brushes.Turquoise,Brushes.LemonChiffon,Brushes.LightSteelBlue,Brushes.Ivory,Brushes.MediumOrchid};
    static readonly string[] Baits={"缓沉颗粒","螺旋藻片","冻干红虫","沉底虾丸"};
    static readonly double[] Sink={.35,.17,.26,.82};
    sealed class Pellet {public Point pos;public int kind;public double age,phase;}
    sealed class Fish {public int kind;public double x,y,dx,speed,phase;}
    readonly Window owner;readonly Canvas cat;readonly string key;
    readonly Random random=new Random();readonly List<Fish> fish=new List<Fish>();readonly List<int> plants=new List<int>();readonly List<Pellet> food=new List<Pellet>();
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
    Window window;Tank tank;TextBlock hint,stock;double time,tap;
    public CatAquarium(Window owner,Canvas cat,ContextMenu menu,string key){this.owner=owner;this.cat=cat;this.key=key;
        var item=new MenuItem{Header="喵喵水族馆"};menu.Items.Add(item);item.Click+=delegate{Open();};owner.Closed+=delegate{if(window!=null)window.Close();};timer.Tick+=delegate{Step();};
        foreach(int n in Load("AquariumFish",new[]{0,1,2,4,6},Species.Length-1,12))AddFish(n);
        for(int i=0;i<7;i++)plants.Add(16+i*77+random.Next(38));
    }
    IEnumerable<int> Load(string name,int[] defaults,int max,int count){var values=Registry.GetValue(key,name,null) as string[];if(values==null)return defaults;return values.Select(s=>{int n;return int.TryParse(s,out n)?n:-1;}).Where(n=>n>=0&&n<=max).Take(count);}
    void Save(string name,IEnumerable<int> values){try{Registry.SetValue(key,name,values.Select(n=>n.ToString()).ToArray(),RegistryValueKind.MultiString);}catch(UnauthorizedAccessException){hint.Text="当前布置未能保存。";}}
    void UpdateStock(){stock.Text=fish.Select(f=>f.kind).Distinct().Count()+" 种  ·  "+fish.Count+" / 12 尾";}
    void SaveFish(){UpdateStock();Save("AquariumFish",fish.Select(f=>f.kind));}
    void AddFish(int kind){fish.Add(new Fish{kind=kind,x=35+random.Next(W-70),y=34+random.Next(H-80),dx=random.Next(2)==0?-1:1,speed=1+random.NextDouble(),phase=random.NextDouble()*7});}
    Button ActionButton(Panel panel,string label,Action action){var b=new Button{Content=label,Margin=new Thickness(2),Padding=new Thickness(8,4,8,4),Cursor=Cursors.Hand};b.SetResourceReference(Control.BackgroundProperty,"ThemeHeader");panel.Children.Add(b);b.Click+=delegate{action();};return b;}
    void Open(){if(window!=null){if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();return;}
        using(var xml=typeof(CatAquarium).Assembly.GetManifestResourceStream("ToolWindow.xaml"))window=(Window)XamlReader.Load(xml);
        window.Title="喵喵水族馆";window.Width=Math.Min(650,SystemParameters.WorkArea.Width-18);window.SizeToContent=SizeToContent.Height;window.FontFamily=owner.FontFamily;window.ShowInTaskbar=true;window.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        ((TextBlock)window.FindName("Heading")).Text="喵喵水族馆";((FrameworkElement)window.FindName("Handle")).MouseLeftButtonDown+=delegate{window.DragMove();};((Button)window.FindName("Dismiss")).Click+=delegate{window.Close();};window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)window.Close();};
        var root=new StackPanel{Margin=new Thickness(16)};((ContentControl)window.FindName("Body")).Content=root;
        var head=new DockPanel{Margin=new Thickness(0,0,0,8)};root.Children.Add(head);stock=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.DarkSlateGray};DockPanel.SetDock(stock,Dock.Right);head.Children.Add(stock);UpdateStock();head.Children.Add(new TextBlock{Text="潮汐观景舱  /  LAGOON",FontSize=17,FontWeight=FontWeights.Bold});
        tank=new Tank(this,new VisualBrush(cat){Stretch=Stretch.Uniform});root.Children.Add(new Border{CornerRadius=new CornerRadius(18),Padding=new Thickness(4),Background=Brushes.DarkSlateGray,Child=new Viewbox{Child=tank}});
        var tools=new WrapPanel{Margin=new Thickness(0,12,0,0)};root.Children.Add(tools);var controls=Card(tools,"01   游鱼馆藏");var species=new ComboBox{ItemsSource=Species,SelectedIndex=0,MinWidth=90,VerticalAlignment=VerticalAlignment.Center};controls.Children.Add(species);
        ActionButton(controls,"放入鱼",delegate{if(fish.Count==12){hint.Text="鱼缸已满（12 条）。";return;}AddFish(species.SelectedIndex);hint.Text="放入一条"+Species[species.SelectedIndex]+"。";SaveFish();});ActionButton(controls,"移出鱼",delegate{var f=fish.LastOrDefault(x=>x.kind==species.SelectedIndex);if(f==null){hint.Text="鱼缸里没有这种鱼。";return;}fish.Remove(f);hint.Text="已移出一条"+Species[f.kind]+"。";SaveFish();});
        var feeding=Card(tools,"02   投喂台");var bait=new ComboBox{ItemsSource=Baits,SelectedIndex=0,MinWidth=108};feeding.Children.Add(bait);feeding.Children.Add(new TextBlock{Text="点水面投喂",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)});
        tank.MouseLeftButtonDown+=(s,e)=>{if(food.Count>=12){hint.Text="鱼粮还没吃完，稍等一下。";return;}var pos=e.GetPosition(tank);food.Add(new Pellet{kind=bait.SelectedIndex,pos=new Point(Math.Max(14,Math.Min(W-14,pos.X)),Math.Max(14,Math.Min(pos.Y,H-24))),phase=random.NextDouble()*6});hint.Text="已投喂"+Baits[bait.SelectedIndex]+"。";};
        hint=new TextBlock{Text="点击鱼缸投喂，看看哪条鱼先游过来。",Margin=new Thickness(2,4,2,2)};root.Children.Add(hint);
        window.StateChanged+=delegate{timer.IsEnabled=window.WindowState!=WindowState.Minimized;};window.Closed+=delegate{timer.Stop();food.Clear();window=null;tank=null;};window.Show();timer.Start();
    }
    static Panel Card(Panel parent,string label){var layout=new StackPanel();var shell=new Border{Child=layout,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),BorderBrush=Brushes.Tan,Padding=new Thickness(12,8,12,9),Margin=new Thickness(0,0,8,5)};parent.Children.Add(shell);layout.Children.Add(new TextBlock{Text=label,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,5)});var row=new StackPanel{Orientation=Orientation.Horizontal};layout.Children.Add(row);return row;}
    void Step(){time+=.05;tap=Math.Max(0,tap-.05);for(int i=food.Count-1;i>=0;i--){var p=food[i];p.age+=.05;p.pos.Y=Math.Min(H-17,p.pos.Y+Sink[p.kind]);if(p.kind==1||p.kind==2)p.pos.X=Math.Max(14,Math.Min(W-14,p.pos.X+.48*Math.Sin(p.phase+p.age*(p.kind==1?2:7))));if(p.age>18)food.RemoveAt(i);}
        foreach(var f in fish){if(food.Count>0){var target=food.OrderBy(p=>(p.pos-new Point(f.x,f.y)).LengthSquared).First();var v=target.pos-new Point(f.x,f.y);if(v.Length<9)food.Remove(target);else{v.Normalize();f.x+=v.X*2.7;f.y+=v.Y*2.7;if(Math.Abs(v.X)>.1)f.dx=Math.Sign(v.X);}}
            else{f.x+=f.dx*f.speed;f.y+=Math.Sin(time*1.5+f.phase)*.46;if(f.x>W-24||f.x<24)f.dx=f.x>W-24?-1:1;}
            f.x=Math.Max(13,Math.Min(W-13,f.x));f.y=Math.Max(13,Math.Min(H-17,f.y));if(f.x>W-75&&f.y<95&&tap<=0&&random.Next(28)==0)tap=.8;
        }tank.InvalidateVisual();}
    sealed class Tank:FrameworkElement {
        readonly CatAquarium a;readonly Brush catBrush;readonly Brush water=new LinearGradientBrush(Color.FromRgb(93,205,195),Color.FromRgb(12,48,78),82);readonly Pen rim=new Pen(Brushes.CadetBlue,1),stem=new Pen(Brushes.SeaGreen,3);
        static readonly Geometry Tail=Geometry.Parse("M -7,0 L -21,-8 Q -17,0 -21,8 Z");
        static readonly Geometry Fan=Geometry.Parse("M -9,0 Q -19,-12 -27,-12 Q -32,-1 -26,13 Q -17,8 -9,0 Z");
        static readonly Geometry Sail=Geometry.Parse("M -10,2 L -7,-21 Q 1,-9 9,-3 L 7,4 Q 2,11 -5,20 Z");
        static readonly Geometry Shaft=Geometry.Parse("M 0,0 L 24,0  -35,220 -108,220 Z");
        static readonly Brush Light=new LinearGradientBrush(Color.FromArgb(52,244,255,234),Color.FromArgb(0,221,255,251),90);
        static readonly Pen BlueLine=new Pen(Brushes.LightCyan,2),Stripe=new Pen(Brushes.SlateBlue,1.4),Worm=new Pen(Brushes.LightCoral,2.4);
        public Tank(CatAquarium app,Brush cat){a=app;catBrush=cat;Width=W;Height=H;Cursor=Cursors.Hand;Clip=new RectangleGeometry(new Rect(0,0,W,H),14,14);}
        protected override void OnRender(DrawingContext d){d.DrawRoundedRectangle(water,rim,new Rect(1,1,W-2,H-2),14,14);
            for(int i=0;i<4;i++){d.PushTransform(new TranslateTransform(55+i*139+Math.Sin(a.time*.3+i)*5,0));d.DrawGeometry(Light,null,Shaft);d.Pop();}
            for(int i=0;i<14;i++)d.DrawEllipse(Brushes.DarkSlateGray,null,new Point(i*47,H),32,10+i*13%24);
            d.DrawEllipse(Brushes.BurlyWood,null,new Point(W*.5,H+8),W*.75,23);foreach(int x in a.plants){double h=25+x%32,sway=Math.Sin(a.time+x)*4;for(int i=-1;i<=1;i++){var top=new Point(x+i*8+sway,H-9-h+Math.Abs(i)*9);d.DrawLine(stem,new Point(x,H-8),top);d.DrawEllipse(Brushes.MediumSeaGreen,null,top,3,8);}}
            for(int i=0;i<10;i++){double y=H-(a.time*(9+i)+i*23)%H;d.DrawEllipse(null,rim,new Point(12+i*46+Math.Sin(a.time+i)*3,y),2+i%3,2+i%3);}
            foreach(var f in a.fish){d.PushTransform(new TranslateTransform(f.x,f.y));d.PushTransform(new ScaleTransform(f.dx*(f.kind==6?1.3:1),f.kind==1||f.kind==5?.72:1));var color=ColorsFish[f.kind];bool fan=f.kind==3||f.kind==7;
                d.PushTransform(new ScaleTransform(1,.88+.14*Math.Sin(a.time*6+f.phase)));d.DrawGeometry(f.kind==3?Brushes.OrangeRed:color,null,fan?Fan:Tail);d.Pop();if(f.kind==4||f.kind==7)d.DrawGeometry(f.kind==7?Brushes.Plum:color,null,Sail);
                d.DrawEllipse(color,null,new Point(0,0),15,9);if(f.kind==2){d.DrawEllipse(Brushes.Ivory,null,new Point(-4,0),2,8);d.DrawEllipse(Brushes.Ivory,null,new Point(4,0),1.5,7);}if(f.kind==1)d.DrawLine(BlueLine,new Point(-10,1),new Point(6,1));if(f.kind==5)for(int j=-1;j<=1;j++)d.DrawLine(Stripe,new Point(-11,j*3),new Point(7,j*3-1));if(f.kind==6){d.DrawEllipse(Brushes.Tomato,null,new Point(-6,-2),5,3);d.DrawEllipse(Brushes.Coral,null,new Point(5,1),3,5);}d.DrawEllipse(Brushes.DarkSlateGray,null,new Point(9,-2),1.8,1.8);d.Pop();d.Pop();}
            foreach(var pellet in a.food){var p=pellet.pos;switch(pellet.kind){case 1:d.DrawEllipse(Brushes.YellowGreen,null,p,5,1.8);break;case 2:var bend=new Point(p.X,p.Y+2*Math.Sin(a.time*8+pellet.phase));d.DrawLine(Worm,new Point(p.X-4,p.Y),bend);d.DrawLine(Worm,bend,new Point(p.X+4,p.Y-1));break;default:d.DrawEllipse(pellet.kind==3?Brushes.LightSalmon:Brushes.Goldenrod,null,p,pellet.kind==3?3.8:2.4,pellet.kind==3?3.8:2.4);break;}}
            double reach=Math.Sin(a.tap/.8*Math.PI);d.DrawRectangle(catBrush,null,new Rect(W-75,-12+reach*6,70,54));if(a.tap>0)d.DrawEllipse(Brushes.Bisque,rim,new Point(W-47,35+reach*11),6,9);
        }
    }
}
