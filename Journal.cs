using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

public sealed class Frame {
    public int[] Cells {get;set;}
    public string Plan {get;set;}
    public bool Displayed {get;set;}
    public string SessionId {get;set;}
    public int Paid {get;set;}
    public int Advice {get;set;}
    public int Move {get;set;}
    public DateTime Seen {get;set;}
}
public sealed class Round {
    public Tactic Rules {get;set;}
    public string Id {get;set;}
    public DateTime Time {get;set;}
    public List<Frame> Steps {get;set;}
    public bool Complete {get;set;}
    public bool Estimated {get;set;}
    public Round(){Steps=new List<Frame>();Id=Guid.NewGuid().ToString("N");}
    internal int[] Last {get{return Steps.Last().Cells;}}
    internal int Moves {get{return Last.Count(x=>x!=0);}}
    internal string Strategy {get{
        var a=Steps.Select(x=>x.Plan).Distinct().ToArray();return a.Length==1?a[0]:"Разные тактики";
    }}
    public override string ToString(){return Time.ToString("dd.MM HH:mm")+"   "+Moves+" ход.   "+(Complete?"✓":Estimated?"проверить":"фрагмент");}
}
sealed class Journal {
    internal List<Round> Items=new List<Round>();
    internal Round Current;
    readonly string path;
    internal Sessions Runs;
    internal string Error="";
    internal Journal(string folder){
        path=folder;Runs=new Sessions(folder==null?null:folder+"Sessions");
        if(path==null)return;
        try{
            if(Directory.Exists(path))foreach(string file in Directory.GetFiles(path,"*.json")){
                try{
                    var r=Library.Read<Round>(file);
                    if(r.Id!=Path.GetFileNameWithoutExtension(file)||r.Steps.Count==0||r.Steps.Any(f=>f.Cells==null||f.Cells.Length!=30))throw new Exception();
                    Items.Add(r);
                }catch{Error="Ошибка чтения истории";}
            }
            Items=Items.OrderByDescending(x=>x.Time).ToList();
            if(Items.Count>0)Current=Items[0];
        }catch{Error="История недоступна";}
    }
    internal void Archive(){
        string suffix="-archive-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        if(path!=null&&Directory.Exists(path))Directory.Move(path,path+suffix);
        try{Runs.Archive(suffix);}catch{if(path!=null&&Directory.Exists(path+suffix))Directory.Move(path+suffix,path);throw;}
        Items.Clear();Current=null;Error="";
    }
    internal void Store(Round r){
        if(path==null)return;
        try{Library.Write(Path.Combine(path,r.Id+".json"),r);}
        catch{Error="Ошибка записи истории";}
    }
    internal void Observe(int[] b,int mode,Tactic t,int advice,bool displayed=false){
        if(mode==1){Current=null;return;}
        int opened=b.Count(x=>x!=0),found=b.Count(x=>x>=3);
        if(opened==0){Current=null;return;}
        if(Current!=null&&Current.Last.SequenceEqual(b))return;
        if(mode==0&&(Current==null||opened<28))return;
        bool flood=opened==30;
        if(Current!=null&&(Current.Complete||Current.Estimated)&&flood)return;
        if(Current!=null&&Current.Last.Where((v,i)=>v!=0&&v!=b[i]).Any()){
            if(flood)return;
            Current=null;
        }
        if(flood&&Current==null)return;
        if(Current==null){
            if(mode!=2||found>=4)return;
            Current=new Round{Rules=t.Copy()};Items.Insert(0,Current);
        }
        var r=Current;
        if(r.Complete||r.Estimated)return;
        var before=r.Steps.Count==0?new int[30]:r.Last;
        var changed=Enumerable.Range(0,30).Where(i=>before[i]==0&&b[i]!=0).ToList();
        if(changed.Count==0)return;
        if(found==4&&changed.Count>1){
            if(before.Count(x=>x>=3)!=3)return;
            int k=changed.First(i=>b[i]>=3);
            int value=b[k];b=(int[])before.Clone();b[k]=value;
            changed=new List<int>{k};r.Estimated=true;
        }
        r.Complete=found==4&&!r.Estimated;
        r.Time=DateTime.Now;
        if(r.Rules!=null&&new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(t)!=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(r.Rules))r.Rules=null;
        r.Steps.Add(new Frame{SessionId=Runs.ActiveId,Paid=changed.Count*10,Displayed=displayed&&changed.Count==1&&!r.Estimated&&advice>=0,Seen=r.Time,Cells=(int[])b.Clone(),Plan=t.Title,Move=changed.Count==1?changed[0]:-1,
            Advice=changed.Count==1&&(r.Steps.Count>0||opened==1)?advice:-1});
        Store(r);
    }
}

// Evaluate each candidate on the same complete set. Keep the user's schemes unchanged.
static class SearchPlans {
    internal static List<Standing> Run(List<Tactic> plans,int extra,CancellationToken token,Action<int> progress){
        var rand=new Random(1741);
        for(int k=0;k<extra;k++){
            var t=new Tactic{Title="Поиск "+(k+1),Deep=true,Weight=new[]{18,30,45,65,80,100,120,150}[k%8],Immediate=false};
            if(k>=8){
                t.Immediate=k%2==0;if(k>=24)t.Policy=1+(k%3);
                int used=0;
                foreach(int i in Enumerable.Range(0,30).OrderBy(i=>rand.Next())){
                    int zone=Solver.Around[i]|1<<i;
                    if((zone&used)!=0)continue;
                    t.Stages[0].Add(i);used|=zone;
                    if(t.Stages[0].Count==1+k%6)break;
                }
            }
            string stem=t.Title;int suffix=1;
            while(plans.Any(p=>p.Title.Equals(t.Title,StringComparison.OrdinalIgnoreCase)))t.Title=stem+"-"+(++suffix);
            plans.Add(t);
        }
        return Standing.Calculate(plans,Solver.Layouts.Count,token,progress);
    }
}

