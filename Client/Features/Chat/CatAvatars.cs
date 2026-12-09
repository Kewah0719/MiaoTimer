using System;
using System.Windows;
using System.Windows.Media;

// Shared vector artwork: the same face stays sharp in the picker, header and friend list.
static class CatAvatars {
    public static readonly string[] Names={"奶糖橘","薄荷狸","星夜猫","桃心喵","云朵猫","布丁三花"};
    static readonly string[] Back={"#FFE8BA","#CBEDE0","#DCD9FA","#FFD7E1","#D7ECFA","#FFE5CC"};
    static readonly string[] Fur={"#FFBF73","#ADBCB1","#626580","#FFF2E2","#FAF8F5","#FFF0CE"};
    static readonly ImageSource[] Art=Array.ConvertAll(new[]{0,1,2,3,4,5},Draw);
    public static ImageSource Get(int id){return Art[Math.Max(0,Math.Min(Art.Length-1,id))];}
    static Brush Ink(string hex){return new BrushConverter().ConvertFromString(hex) as Brush;}
    static void Shape(DrawingContext d,string path,Brush fill,Pen line=null){d.DrawGeometry(fill,line,Geometry.Parse(path));}
    static ImageSource Draw(int id){
        var g=new DrawingGroup();var ink=Ink("#513C42");var pen=new Pen(ink,1.9){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        using(var d=g.Open()){
            d.DrawRoundedRectangle(Ink(Back[id]),null,new Rect(0,0,64,64),17,17);
            d.DrawEllipse(Ink("#22513C42"),null,new Point(32,53),20,3.5);
            Shape(d,"M 10,32 Q 8,20 12,10 Q 14,6 25,19 Q 32,16 40,19 Q 50,7 53,11 Q 56,18 54,31 C 63,53 44,56 32,55 C 16,56 3,49 10,32 Z",Ink(Fur[id]),pen);
            Shape(d,"M 13,24 L 14,14 Q 19,17 21,21 Z M 44,21 Q 48,15 51,14 L 51,24 Z",Ink("#F4A59D"));
            if(id==0||id==1)Shape(d,"M 24,20 Q 26,33 29,20 M 31,19 Q 34,32 36,19",Ink(id==0?"#CE8051":"#738B80"));
            if(id==5){Shape(d,"M 15,27 Q 13,19 22,21 Q 33,23 24,34 Q 19,39 14,34 Z",Ink("#E99D59"));Shape(d,"M 38,19 Q 45,18 48,26 Q 50,31 44,30 Q 37,28 38,19 Z",Ink("#716876"));}
            if(id==2)Shape(d,"M 32,20 L 33,23 37,24 34,26 34,30 31,28 28,30 29,26 26,24 30,23 Z",Brushes.LemonChiffon);
            for(int i=0;i<2;i++){double x=i==0?22:42;d.PushTransform(new TranslateTransform(x,35));
                if(id==3)Shape(d,"M 0,4 C -10,-2 -4,-8 0,-4 C 4,-8 10,-2 0,4 Z",Ink("#DE6783"));
                else if(id==4||id==1&&i==1)Shape(d,"M -4,1 Q 0,-4 4,1",null,pen);
                else{d.DrawEllipse(ink,null,new Point(0,0),3.2,4);d.DrawEllipse(Brushes.White,null,new Point(-.8,-1.4),1.1,1.3);}d.Pop();}
            var cheeks=Ink("#EFA3A0");d.DrawEllipse(cheeks,null,new Point(15,42),4,2.2);d.DrawEllipse(cheeks,null,new Point(49,42),4,2.2);
            Shape(d,"M 29,40 Q 32,38 35,40 L 32,43 Z",ink);Shape(d,"M 32,42 Q 31,48 27,44 M 32,42 Q 33,48 37,44",null,pen);
        }var image=new DrawingImage(g);image.Freeze();return image;
    }
}
