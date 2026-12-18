using System;
using System.Collections.Generic;

enum GoPhase { Playing, Counting, Finished }
enum GoMove { Played, Occupied, Suicide, Repetition, Unavailable }

interface IGoBoardPosition {
    int Size { get; }
    int Player { get; }
    int LastPoint { get; }
    GoPhase Phase { get; }
    bool IsDead(int point);
    int StoneAt(int point);
}

sealed class GoScore {
    public readonly int BlackStones, WhiteStones, BlackTerritory, WhiteTerritory;
    public readonly int[] Territory;
    public readonly double Komi;
    public int Black { get { return BlackStones + BlackTerritory; } }
    public double White { get { return WhiteStones + WhiteTerritory + Komi; } }

    public GoScore(int blackStones,int whiteStones,int blackTerritory,int whiteTerritory,int[] territory,double komi=GoGame.Komi){
        BlackStones=blackStones;WhiteStones=whiteStones;
        BlackTerritory=blackTerritory;WhiteTerritory=whiteTerritory;Territory=territory;Komi=komi;
    }
}

sealed class GoGame : IGoBoardPosition {
    public const int Empty=0, Black=1, White=2;
    public const double Komi=7.5;

    sealed class Position {
        public int[] Board;
        public int Player, Passes, LastPoint, BlackCaptures, WhiteCaptures;
        public string Key; // Passes do not add a position to the repetition set.
    }

    readonly List<Position> history=new List<Position>();
    readonly HashSet<string> seen=new HashSet<string>(StringComparer.Ordinal);
    readonly bool[] dead;
    Position Current { get { return history[history.Count-1]; } }

    public int Size { get; private set; }
    public GoPhase Phase { get; private set; }
    public int Player { get { return Current.Player; } }
    public int LastPoint { get { return Current.LastPoint; } }
    public int MoveNumber { get { return history.Count-1; } }
    public int BlackCaptures { get { return Current.BlackCaptures; } }
    public int WhiteCaptures { get { return Current.WhiteCaptures; } }

    public GoGame(int size){
        if(size!=9 && size!=13 && size!=19)throw new ArgumentOutOfRangeException("size");
        Size=size;dead=new bool[size*size];
        var board=new int[dead.Length];
        history.Add(new Position{Board=board,Player=Black,LastPoint=-1});
        seen.Add(BoardKey(board));
    }

    public int StoneAt(int point){return Current.Board[point];}
    public bool IsDead(int point){return dead[point];}
    static int Opponent(int player){return Black+White-player;}

    public GoMove Play(int point){
        if(Phase!=GoPhase.Playing || point<0 || point>=dead.Length)return GoMove.Unavailable;
        if(StoneAt(point)!=Empty)return GoMove.Occupied;

        var board=(int[])Current.Board.Clone();
        int player=Player,opponent=Opponent(player),captured=0;
        board[point]=player;
        var visited=new bool[board.Length];
        var group=new List<int>();
        foreach(int neighbor in Neighbors(point)){
            if(board[neighbor]!=opponent || visited[neighbor])continue;
            if((Flood(board,neighbor,visited,group)&(1<<Empty))!=0)continue;
            foreach(int prisoner in group)board[prisoner]=Empty;
            captured+=group.Count;
        }
        if((Flood(board,point,new bool[board.Length],group)&(1<<Empty))==0)return GoMove.Suicide;

        string key=BoardKey(board);
        if(!seen.Add(key))return GoMove.Repetition;
        history.Add(new Position{
            Board=board, Key=key, Player=opponent, LastPoint=point,
            BlackCaptures=BlackCaptures+(player==Black?captured:0),
            WhiteCaptures=WhiteCaptures+(player==White?captured:0)
        });
        return GoMove.Played;
    }

    public void Pass(){
        if(Phase!=GoPhase.Playing)return;
        var previous=Current;
        history.Add(new Position{
            Board=previous.Board, Player=Opponent(previous.Player), Passes=previous.Passes+1,
            LastPoint=-1, BlackCaptures=previous.BlackCaptures, WhiteCaptures=previous.WhiteCaptures
        });
        if(Current.Passes==2)Phase=GoPhase.Counting;
    }

    public void Undo(){
        if(Phase!=GoPhase.Playing || MoveNumber==0)return;
        if(Current.Key!=null)seen.Remove(Current.Key);
        history.RemoveAt(MoveNumber);
    }

    public void Resume(){
        if(Phase!=GoPhase.Counting)return;
        // Discard only the two passes; the position and the next player are unchanged.
        history.RemoveRange(history.Count-2,2);
        Array.Clear(dead,0,dead.Length);
        Phase=GoPhase.Playing;
    }

    public bool ToggleDead(int point){
        if(Phase!=GoPhase.Counting || point<0 || point>=dead.Length || StoneAt(point)==Empty)return false;
        var group=new List<int>();
        Flood(Current.Board,point,new bool[dead.Length],group);
        bool mark=!dead[point];
        foreach(int member in group)dead[member]=mark;
        return true;
    }

    public void Finish(){if(Phase==GoPhase.Counting)Phase=GoPhase.Finished;}

    public GoScore Score(){
        var board=(int[])Current.Board.Clone();
        var visited=new bool[board.Length];
        var territory=new int[board.Length];
        var region=new List<int>();
        int black=0,white=0,blackTerritory=0,whiteTerritory=0;
        for(int p=0;p<board.Length;p++)if(dead[p])board[p]=Empty;
        for(int p=0;p<board.Length;p++){
            if(board[p]==Black){black++;continue;}
            if(board[p]==White){white++;continue;}
            if(visited[p])continue;
            int borders=Flood(board,p,visited,region);
            int owner=borders==(1<<Black)?Black:borders==(1<<White)?White:Empty;
            if(owner==Black)blackTerritory+=region.Count;
            if(owner==White)whiteTerritory+=region.Count;
            foreach(int point in region)territory[point]=owner;
        }
        return new GoScore(black,white,blackTerritory,whiteTerritory,territory);
    }

    IEnumerable<int> Neighbors(int point){
        int x=point%Size,y=point/Size;
        if(x>0)yield return point-1;
        if(x+1<Size)yield return point+1;
        if(y>0)yield return point-Size;
        if(y+1<Size)yield return point+Size;
    }

    // Same flood fill for stone groups and empty regions. The bit mask reports adjacent colors.
    int Flood(int[] board,int start,bool[] visited,List<int> group){
        group.Clear();group.Add(start);visited[start]=true;
        int color=board[start],borders=0;
        for(int i=0;i<group.Count;i++)foreach(int neighbor in Neighbors(group[i])){
            if(board[neighbor]!=color)borders|=1<<board[neighbor];
            else if(!visited[neighbor]){visited[neighbor]=true;group.Add(neighbor);}
        }
        return borders;
    }

    static string BoardKey(int[] board){
        var key=new char[board.Length];
        for(int i=0;i<board.Length;i++)key[i]=(char)('0'+board[i]);
        return new string(key);
    }
}
