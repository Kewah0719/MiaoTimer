using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

enum GoLink { Checking, Ready, Offline, Unsupported }

sealed class OnlineGoScore {
    public int black_stones {get;set;}
    public int white_stones {get;set;}
    public int black_territory {get;set;}
    public int white_territory {get;set;}
    public int[] territory {get;set;}
    public double komi {get;set;}
    public int winner {get;set;}

    public GoScore ToScore(){return new GoScore(black_stones,white_stones,black_territory,white_territory,territory,komi);}
}

sealed class OnlineGoState : IGoBoardPosition {
    public int id {get;set;}
    public int rev {get;set;}
    public int size {get;set;}
    public string black {get;set;}
    public string white {get;set;}
    public string state {get;set;}
    public int turn {get;set;}
    public int passes {get;set;}
    public int last_point {get;set;}
    public int black_captures {get;set;}
    public int white_captures {get;set;}
    public int[] board {get;set;}
    public int[] dead {get;set;}
    public bool black_confirmed {get;set;}
    public bool white_confirmed {get;set;}
    public OnlineGoScore score {get;set;}

    int IGoBoardPosition.Size {get{return size;}}
    public int LastPoint {get{return last_point;}}
    public int Player {get{return turn;}}
    public GoPhase Phase {get{return state=="playing"?GoPhase.Playing:state=="counting"?GoPhase.Counting:GoPhase.Finished;}}
    public bool IsDead(int point){return Array.BinarySearch(dead,point)>=0;}
    public int StoneAt(int point){return board[point];}
    public bool Active {get{return state=="playing"||state=="counting";}}
    public bool HasResult {get{return state=="scored"||state=="black_resigned"||state=="white_resigned";}}
    public string PlayerName(int color){return color==GoGame.Black?black:white;}
    public bool Confirmed(int color){return color==GoGame.Black?black_confirmed:white_confirmed;}
}

sealed class GoOnline {
    readonly CatChat chat;
    string syncedAccount;
    int accountRevision;
    public string Account {get{return chat.PlayerName;}}
    public OnlineGoState Game {get;private set;}
    public string[] Peers {get;private set;}
    public GoLink Link {get;private set;}
    public bool Busy {get;private set;}
    public string Error {get;private set;}
    public bool Available {get{return Account!=null&&Link==GoLink.Ready&&!Busy;}}
    public bool Incoming {get{return Game!=null&&Game.state=="invite"&&Game.white==Account;}}
    public int MyColor {get{return Game==null||Account==null?GoGame.Empty:Account==Game.black?GoGame.Black:Account==Game.white?GoGame.White:GoGame.Empty;}}
    public event Action Changed;

    public GoOnline(CatChat chat){this.chat=chat;Peers=new string[0];chat.GoSync+=Sync;}
    public void Login(){chat.OpenLogin();}

    void Notify(){if(Changed!=null)Changed();}
    bool Apply(OnlineGoState match){
        if(match==null||(Game!=null&&(match.id<Game.id||(match.id==Game.id&&match.rev<=Game.rev))))return false;
        Game=match;Error=null;return true;
    }

    void Sync(bool? supported,OnlineGoState match,string[] peers){
        bool changed=syncedAccount!=Account;
        if(changed){syncedAccount=Account;accountRevision++;Game=null;Error=null;Peers=new string[0];}
        GoLink next=Account==null?GoLink.Checking:!supported.HasValue?GoLink.Offline:supported.Value?GoLink.Ready:GoLink.Unsupported;
        if(Link!=next){Link=next;changed=true;}
        if(peers!=null&&!peers.SequenceEqual(Peers)){Peers=peers;changed=true;}
        if(Apply(match))changed=true;
        if(changed)Notify();
    }

    public async Task<bool> Send(string op,object body){
        if(!Available)return false;
        int revision=accountRevision;Busy=true;Error=null;Notify();
        try{
            var match=await chat.GoAction(op,body);
            if(revision!=accountRevision)return false;
            Link=GoLink.Ready;Apply(match);return true;
        }catch(HttpRequestException){ConnectionLost(revision);}
        catch(TaskCanceledException){ConnectionLost(revision);}
        catch(Exception ex){if(revision==accountRevision)Error=ex.Message;}
        finally{Busy=false;Notify();}
        return false;
    }

    void ConnectionLost(int revision){if(revision==accountRevision)Link=GoLink.Offline;}
}
