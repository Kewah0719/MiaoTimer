using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

sealed class GoBoard : Canvas {
    const double Side=428, Inset=24, End=Side-Inset;
    const string Columns="ABCDEFGHJKLMNOPQRST";
    static readonly Brush GridInk=Ink(0x775333), BlackFill=Ink(0x292620), BlackEdge=Ink(0x141210),
        WhiteFill=Ink(0xFFFDF5), WhiteEdge=Ink(0x73634F), FocusInk=Ink(0x16504C);

    readonly Canvas grid=new Canvas{IsHitTestVisible=false};
    readonly Canvas stones=new Canvas{IsHitTestVisible=false};
    readonly Ellipse ghost=new Ellipse{Opacity=.58,IsHitTestVisible=false};
    readonly Ellipse focusEdge=new Ellipse{Stroke=Brushes.White,StrokeThickness=3.5,IsHitTestVisible=false};
    readonly Ellipse focusRing=new Ellipse{Stroke=FocusInk,StrokeThickness=1.5,IsHitTestVisible=false};
    IGoBoardPosition game;
    bool canAct;
    int hover=-1, selected;
    double Step { get { return (End-Inset)/(game.Size-1); } }

    public event Action<int> PointChosen;
    public event Action<int> PointFocused;

    public GoBoard(){
        Width=Height=Side;Background=Brushes.Transparent;Focusable=true;
        AutomationProperties.SetHelpText(this,"方向键选择交叉点，Enter 或空格落子；数子时标记死子。");
        Children.Add(grid);Children.Add(stones);Children.Add(ghost);Children.Add(focusEdge);Children.Add(focusRing);
        MouseMove+=(s,e)=>{int point=HitPoint(e.GetPosition(this));if(hover!=point){hover=point;UpdateGuide();}};
        MouseLeave+=delegate{hover=-1;UpdateGuide();};
        IsKeyboardFocusedChanged+=delegate{UpdateGuide();};
        MouseLeftButtonDown+=(s,e)=>{
            int point=HitPoint(e.GetPosition(this));
            if(point<0)return;
            e.Handled=true;
            if(e.ClickCount>1)return;
            selected=point;Focus();UpdateGuide();Choose();
        };
    }

    protected override void OnKeyDown(KeyEventArgs e){
        base.OnKeyDown(e);
        if(game==null||e.Handled)return;
        int x=selected%game.Size,y=selected/game.Size;
        switch(e.Key){
            case Key.Left: x=Math.Max(0,x-1);break;
            case Key.Right: x=Math.Min(game.Size-1,x+1);break;
            case Key.Up: y=Math.Max(0,y-1);break;
            case Key.Down: y=Math.Min(game.Size-1,y+1);break;
            case Key.Enter: case Key.Space:
                e.Handled=true;if(!e.IsRepeat)Choose();return;
            default: return;
        }
        e.Handled=true;hover=-1;selected=y*game.Size+x;UpdateGuide();
        if(PointFocused!=null)PointFocused(selected);
    }

    protected override AutomationPeer OnCreateAutomationPeer(){return new BoardPeer(this);}
    sealed class BoardPeer : FrameworkElementAutomationPeer {
        public BoardPeer(GoBoard board):base(board){}
        protected override string GetClassNameCore(){return "GoBoard";}
        // The board's drawing is decorative. Announce the focused intersection via the room's status line.
        protected override List<AutomationPeer> GetChildrenCore(){return null;}
    }

    void Choose(){if(PointChosen!=null)PointChosen(selected);}
    public string Coordinate(int point){return Columns[point%game.Size].ToString()+(game.Size-point/game.Size);}

    public void Draw(IGoBoardPosition match,GoScore score,bool allowAction,bool resetSelection){
        bool resize=game==null||game.Size!=match.Size;
        game=match;canAct=allowAction;
        if(resize||resetSelection){selected=(game.Size/2)*(game.Size+1);hover=-1;}
        if(resize){
            AutomationProperties.SetName(this,game.Size+" 路围棋棋盘");
            DrawGrid();
        }
        stones.Children.Clear();
        for(int p=0;p<game.Size*game.Size;p++){
            int stone=game.StoneAt(p);
            if(stone==GoGame.Empty){
                if(score!=null && score.Territory[p]!=GoGame.Empty){
                    var mark=new Rectangle{Fill=StoneFill(score.Territory[p]),Stroke=GridInk,StrokeThickness=1};
                    Add(stones,mark,p,Step*.26);
                }
                continue;
            }
            bool dead=game.IsDead(p);
            Add(stones,new Ellipse{Fill=StoneFill(stone),Stroke=StoneEdge(stone),Opacity=dead?.36:1},p,Step*.86);
            if(dead){
                double x=X(p),y=Y(p),d=Step*.18;
                AddLine(stones,x-d,y-d,x+d,y+d,2,BlackFill);
                AddLine(stones,x-d,y+d,x+d,y-d,2,BlackFill);
            }else if(score==null && p==game.LastPoint){
                Add(stones,new Ellipse{Stroke=StoneFill(stone==GoGame.Black?GoGame.White:GoGame.Black),StrokeThickness=1.7},p,Step*.31);
            }
        }
        UpdateGuide();
    }

    void DrawGrid(){
        grid.Children.Clear();
        for(int i=0;i<game.Size;i++){
            double n=Inset+i*Step;
            double stroke=i==0||i==game.Size-1?1.25:.9;
            AddLine(grid,n,Inset,n,End,stroke,GridInk);
            AddLine(grid,Inset,n,End,n,stroke,GridInk);
            AddLabel(Columns[i].ToString(),n,11);AddLabel(Columns[i].ToString(),n,Side-11);
            AddLabel((game.Size-i).ToString(),11,n);AddLabel((game.Size-i).ToString(),Side-11,n);
        }
        int low=game.Size==9?2:3,high=game.Size-1-low,mid=game.Size/2;
        foreach(int y in new[]{low,mid,high})foreach(int x in new[]{low,mid,high}){
            if(game.Size!=19 && (x==mid)!=(y==mid))continue;
            Add(grid,new Ellipse{Fill=GridInk},y*game.Size+x,game.Size==19?3.8:4.8);
        }
    }

    void UpdateGuide(){
        bool active=canAct&&game!=null&&hover>=0;
        bool empty=active&&game.StoneAt(hover)==GoGame.Empty;
        bool preview=empty&&game.Phase==GoPhase.Playing;
        Cursor=active&&(game.Phase==GoPhase.Playing||(!empty&&game.Phase==GoPhase.Counting))?Cursors.Hand:Cursors.Arrow;
        ghost.Visibility=preview?Visibility.Visible:Visibility.Collapsed;
        if(preview){ghost.Fill=StoneFill(game.Player);ghost.Stroke=StoneEdge(game.Player);Place(ghost,hover,Step*.86);}
        bool focus=game!=null&&IsKeyboardFocused;
        focusEdge.Visibility=focusRing.Visibility=focus?Visibility.Visible:Visibility.Collapsed;
        if(focus){Place(focusEdge,selected,Step*.96);Place(focusRing,selected,Step*.96);}
    }

    int HitPoint(Point point){
        if(game==null)return -1;
        double margin=Math.Min(10,Step/2);
        if(point.X<Inset-margin||point.X>End+margin||point.Y<Inset-margin||point.Y>End+margin)return -1;
        int x=(int)Math.Round((point.X-Inset)/Step),y=(int)Math.Round((point.Y-Inset)/Step);
        return x>=0&&x<game.Size&&y>=0&&y<game.Size?y*game.Size+x:-1;
    }

    double X(int p){return Inset+(p%game.Size)*Step;}
    double Y(int p){return Inset+(p/game.Size)*Step;}
    void Place(FrameworkElement shape,int point,double size){shape.Width=shape.Height=size;SetLeft(shape,X(point)-size/2);SetTop(shape,Y(point)-size/2);}
    void Add(Canvas layer,FrameworkElement shape,int point,double size){Place(shape,point,size);layer.Children.Add(shape);}
    void AddLabel(string text,double x,double y){
        var label=new TextBlock{Text=text,Width=20,FontSize=11,Foreground=GridInk,TextAlignment=TextAlignment.Center};
        SetLeft(label,x-10);SetTop(label,y-7);grid.Children.Add(label);
    }
    static void AddLine(Canvas layer,double x1,double y1,double x2,double y2,double width,Brush ink){
        layer.Children.Add(new Line{X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=ink,StrokeThickness=width});
    }
    static Brush StoneFill(int stone){return stone==GoGame.Black?BlackFill:WhiteFill;}
    static Brush StoneEdge(int stone){return stone==GoGame.Black?BlackEdge:WhiteEdge;}
    static Brush Ink(int rgb){var brush=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));brush.Freeze();return brush;}
}
