using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

static class Wardrobe {
    public static readonly string[] Slots={"主体花色","头饰","耳饰","面饰","颈饰","尾饰"};
    static readonly string[] Coats={"奶油橘","云朵灰","桃花粉","薄荷绿","香芋紫","可可棕","焦糖金","牛奶白","海盐蓝","蜜瓜青","杏仁米","莓果红"};
    static readonly string[] Fur={"#FFE0AA","#CFD9DF","#FFD1D7","#AEDECA","#CDBDE5","#B78978","#EEAE61","#FFF8EC","#A9CCE0","#D7E7A5","#E9CFB4","#EBA4AF"};
    static readonly string[] Colors={"#F6A29B","#79CBB2","#9AC8EE","#BD9BE0","#F9D46E"};
    static readonly string[] Flavors={"草莓","薄荷","海盐","香芋","蜂蜜"};
    static readonly string[][] Styles={new[]{"小皇冠","贝雷帽","魔法帽","双叶芽"},new[]{"蝴蝶结","月牙坠","花朵夹","星星夹"},new[]{"圆框眼镜","方框墨镜","独眼罩","爱心贴"},new[]{"围巾","领结","水手领","铃铛"},new[]{"缎带","叶片","小鱼挂件","流星坠"}};
    // Coordinates are in the mascot's own 124 x 80 drawing space.
    static readonly string[][] Art={
        new[]{"M37,12 L32,-5 44,1 53,-11 60,1 72,-5 68,12 Z","M32,9 C27,-1 43,-10 65,-6 Q83,-3 76,5 L67,10 37,13 Z M52,-7 L54,-12 58,-11 57,-6 Z","M32,12 L48,6 59,-18 64,-6 61,-7 70,6 80,10 Q56,17 32,12 Z","M55,15 Q56,6 46,-1 Q34,-12 34,-4 Q32,6 50,7 L55,15 M54,11 Q54,-8 72,-9 Q73,2 58,5 Z"},
        new[]{"M23,10 Q7,-4 10,13 Q10,19 23,13 Q37,22 35,8 Q35,1 23,10 Z","M18,13 Q18,22 14,23 C1,34 22,37 24,24 C15,30 12,24 18,21 Z","M21,8 C10,-4 9,10 15,11 C2,15 12,23 19,16 C24,29 32,19 25,14 C39,12 32,3 24,8 C27,-4 17,-4 21,8 Z","M20,0 L23,7 32,8 26,14 27,22 20,18 13,22 15,14 8,8 17,7 Z"},
        new[]{"M25,38 A11,10 0 1 0 47,38 A11,10 0 1 0 25,38 Z M65,38 A11,10 0 1 0 87,38 A11,10 0 1 0 65,38 Z M47,38 Q56,33 65,38","M23,32 L48,32 45,43 Q30,49 26,40 Z M63,32 L89,32 85,42 Q68,49 65,40 Z M48,34 L64,34","M16,26 L31,33 M28,32 Q39,27 50,33 L47,42 Q36,50 29,40 Z M49,33 L88,22","M73,47 C65,38 74,35 78,41 C83,32 92,40 86,46 L78,53 Z"},
        new[]{"M29,59 Q56,67 87,56 L86,63 Q71,70 57,69 L50,78 43,76 47,68 Q34,68 29,65 Z","M55,61 Q36,47 38,65 Q36,77 55,66 Q75,78 75,63 Q77,48 55,61 Z","M30,56 Q56,66 84,55 L72,67 61,64 55,74 48,64 39,67 Z","M33,57 Q54,70 78,56 M52,62 Q57,57 62,63 L65,69 51,69 Z M55,71 L60,71"},
        new[]{"M111,42 Q96,27 99,44 L109,46 101,55 108,52 112,46 Q126,50 124,35 Q120,32 111,42 Z","M109,45 Q96,20 121,23 Q127,38 109,45 Z M110,41 L118,28","M110,38 L113,29 Q119,21 126,29 Q121,38 114,33 L108,35 109,29 113,29","M112,39 L118,31 116,25 121,27 126,23 125,30 130,33 123,34 120,40 118,34 Z"}
    };
    public static string[] Names(int slot){return slot==0?Coats:new[]{"不佩戴"}.Concat(Styles[slot-1].SelectMany(s=>Flavors.Select(f=>f+s))).ToArray();}
    public static int[] Load(string key,int coat,bool scarf){var set=new[]{Math.Max(0,Math.Min(Coats.Length-1,coat)),0,0,0,scarf?1:0,0};var raw=Registry.GetValue(key,"Wardrobe1",null) as string;if(raw!=null){var v=raw.Split(',');for(int i=0;i<Math.Min(v.Length,set.Length);i++){int n;if(int.TryParse(v[i],out n)&&n>=0&&n<Names(i).Length)set[i]=n;}}return set;}
    public static void Render(Window w,int[] set){var color=(Color)ColorConverter.ConvertFromString(Fur[set[0]]);((Path)w.FindName("Coat")).Fill=new SolidColorBrush(color);((Path)w.FindName("Tail")).Stroke=new SolidColorBrush(Color.FromRgb((byte)(color.R*.92),(byte)(color.G*.85),(byte)(color.B*.82)));((Path)w.FindName("Scarf")).Visibility=Visibility.Collapsed;var layer=(Canvas)w.FindName("Accessories");layer.Children.Clear();for(int i=1;i<set.Length;i++){if(set[i]==0)continue;int style=(set[i]-1)/5,tint=(set[i]-1)%5;var paint=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Colors[tint]));bool rims=i==3&&style==0;layer.Children.Add(new Path{Data=Geometry.Parse(Art[i-1][style]),Fill=rims?Brushes.Transparent:paint,Stroke=rims?paint:Brushes.SaddleBrown,StrokeThickness=rims?2.8:1.6,StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round});}}
    public static int[] Editor(StackPanel panel,int[] current,Window dialog){var draft=(int[])current.Clone();Window model;using(var s=typeof(Wardrobe).Assembly.GetManifestResourceStream("Cat.xaml"))model=(Window)System.Windows.Markup.XamlReader.Load(s);dialog.Closed+=delegate{model.Close();};var visual=(Canvas)model.FindName("Cat");((Canvas)model.FindName("Scene")).Children.Remove(visual);Canvas.SetLeft(visual,5);Canvas.SetTop(visual,19);var picture=new Canvas{Width=140,Height=101};picture.Children.Add(visual);var preview=new Viewbox{Height=98,Child=picture,IsHitTestVisible=false};panel.Children.Add(preview);
        var shelf=new Grid();shelf.ColumnDefinitions.Add(new ColumnDefinition());shelf.ColumnDefinitions.Add(new ColumnDefinition());panel.Children.Add(shelf);for(int i=0;i<Slots.Length;i++){int slot=i;if(i%2==0)shelf.RowDefinitions.Add(new RowDefinition());var row=new DockPanel{Margin=new Thickness(1,2,4,2)};Grid.SetRow(row,i/2);Grid.SetColumn(row,i%2);shelf.Children.Add(row);row.Children.Add(new TextBlock{Text=slot==0?"主体":Slots[i],VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0)});var pick=new ComboBox{ItemsSource=Names(i),SelectedIndex=draft[i],MaxDropDownHeight=210};row.Children.Add(pick);pick.SelectionChanged+=delegate{if(pick.SelectedIndex>=0){draft[slot]=pick.SelectedIndex;Render(model,draft);}};}Render(model,draft);return draft;}
}
