using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading;

public sealed class Tactic {
    public string Title {get;set;}
    public List<List<int>> Stages {get;set;}
    public bool Immediate {get;set;}
    public bool Sure {get;set;}
    public bool Skip {get;set;}
    public bool Deep {get;set;}
    public int Weight {get;set;}
    public string Folder {get;set;}
    public string Author {get;set;}
    public string Notes {get;set;}
    public bool Favorite {get;set;}
    public int Policy {get;set;}
    public int Threshold {get;set;}
    public int JumpCases {get;set;}
    public int JumpStage {get;set;}
    public bool Probability {get;set;}
    public Tactic(){
        Stages=new List<List<int>>{new List<int>()};
        Immediate=Sure=Skip=true;
    }
    internal Tactic Copy(){
        var t=(Tactic)MemberwiseClone();
        t.Stages=Stages.Select(s=>s.ToList()).ToList();
        return t;
    }
    internal void Validate(){
        if(Policy<0||Policy>5||Threshold<0||Threshold>100||JumpCases<0||JumpCases>3||JumpStage<0||JumpStage>30||
           (Folder??"").Length>25||(Author??"").Length>32||(Notes??"").Length>240)
            throw new Exception("Проверь правила и описание.");
        if(Weight<0||Weight>150||string.IsNullOrWhiteSpace(Title)||Title.Length>24||Title.Any(char.IsControl)
          || Stages==null||Stages.Count<1||Stages.Count>30||Stages.Any(s=>s==null||s.Count>30))
            throw new Exception("Проверь название (1–24 символа) и этапы.");
        var a=Stages.SelectMany(s=>s).ToArray();
        if(a.Any(i=>i<0||i>=30)||a.Distinct().Count()!=a.Length)
            throw new Exception("Клетки вне поля или повторяются.");
    }
    public override string ToString(){return (Favorite?"★ ":"")+(string.IsNullOrWhiteSpace(Folder)?"":Folder+" / ")+Title;}
}
public sealed class Library {
    public List<Tactic> Custom {get;set;}
    public string Active {get;set;}
    static readonly string PathName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SnowmanHelper","tactics.json");
    internal static Tactic[] Defaults(){
        var classic=new Tactic{Title="Схема · A3 → B1"};
        classic.Stages[0].AddRange(new[]{12,1,9,17,20,28});
        var strict=classic.Copy();strict.Title="Сначала 6 точек";strict.Sure=strict.Immediate=strict.Skip=false;
        return new[]{classic,strict,new Tactic{Title="Умная",Immediate=false},new Tactic{Title="По вероятности",Immediate=false,Probability=true},new Tactic{Title="Умная 2.0",Immediate=false,Deep=true,Weight=145},
            new Tactic{Title="Экономная",Immediate=false,Policy=1,Weight=150,Deep=true},
            new Tactic{Title="Агрессивная",Immediate=false,Policy=2,Weight=12},
            new Tactic{Title="Сбалансированная",Immediate=false,Policy=3,Weight=100,Deep=true},
            new Tactic{Title="Умная 3.0",Immediate=false,Policy=4,Deep=true},
            new Tactic{Title="Адаптивная",Immediate=false,Policy=5,Deep=true}};
    }
    public Library(){Custom=new List<Tactic>();Active=Defaults()[0].Title;}
    internal List<Tactic> All(){return Defaults().Concat(Custom).ToList();}
    internal Tactic Current(){return All().FirstOrDefault(t=>t.Title==Active)??Defaults()[0];}
    internal static T Read<T>(string file){
        if(new FileInfo(file).Length>512000)throw new Exception("Слишком большой JSON.");
        return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(file));
    }
    internal static void Write(string path,object value){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid()+".tmp";
        File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(value));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
    internal static Library Load(){
        if(!File.Exists(PathName))return new Library();
        var lib=Read<Library>(PathName);
        foreach(var t in lib.Custom){
            if(!Defaults().Any(d=>string.Equals(d.Title,t.Title,StringComparison.OrdinalIgnoreCase)))continue;
            string old=t.Title;int k=0;
            do{t.Title=old.Substring(0,Math.Min(old.Length,18))+" "+(++k);}while(lib.Custom.Any(d=>d!=t&&string.Equals(d.Title,t.Title,StringComparison.OrdinalIgnoreCase)));
            if(lib.Active==old)lib.Active=t.Title;
        }
        foreach(var t in lib.Custom)t.Validate();
        if(lib.All().Select(t=>t.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=lib.All().Count)
            throw new Exception("Совпадают имена тактик.");
        return lib;
    }
    internal void Save(){Write(PathName,this);}
}

// Each node groups games with exactly the same observed moves.
// Only compatible layouts are passed to the solver, never the sampled answer.
static class Simulation {
    internal static int[] Run(Tactic tactic,int n,CancellationToken token,int[] first=null,Dictionary<int,int> costs=null){
        var rng=new Random(39);
        var games=n==Solver.Layouts.Count?Solver.Layouts:Enumerable.Range(0,n).Select(i=>Solver.Layouts[rng.Next(Solver.Layouts.Count)]).ToList();
        var hist=new int[31];
        Play(tactic,new int[30],games,Solver.Layouts,0,hist,token,first,costs);
        return hist;
    }
    internal static int[] Forecast(int[] board,Tactic t,CancellationToken token){
        var pool=Solver.Layouts.FindAll(m=>{
            for(int i=0;i<30;i++)if(board[i]!=0&&Read(m,i)!=board[i])return false;
            return true;
        });
        var hist=new int[31];
        if(pool.Count>0)Play(t,(int[])board.Clone(),pool,pool,0,hist,token,null,null);
        return hist;
    }
    static int Read(int mask,int i){
        return 1+2*((mask>>i)&1)+((mask&Solver.Around[i])!=0?1:0);
    }
    static void Play(Tactic t,int[] b,List<int> games,List<int> possible,int depth,int[] hist,CancellationToken token,int[] first,Dictionary<int,int> costs){
        token.ThrowIfCancellationRequested();
        if(b.Count(x=>x>=3)==4){hist[depth]+=games.Count;if(costs!=null)foreach(int m in games)costs[m]=depth;return;}
        var s=new Solver(b,t,possible);
        int k=s.Best;
        if(k<0||b[k]!=0)throw new Exception("Нет допустимого хода.");
        foreach(var group in games.GroupBy(m=>Read(m,k))){
            b[k]=group.Key;
            if(first!=null&&group.Key>=3){first[depth+1]+=group.Count();}
            Play(t,b,group.ToList(),possible.FindAll(m=>Read(m,k)==group.Key),depth+1,hist,token,group.Key>=3?null:first,costs);
            b[k]=0;
        }
    }
}





