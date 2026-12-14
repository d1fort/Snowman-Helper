using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

public sealed class RunInfo {
    public string Id=Guid.NewGuid().ToString("N");
    public DateTime Start=DateTime.Now;
    public bool Paused,Ended;
    public int Limit,Goal;
    public int? Initial;
    internal int Spent,Cards,Pending,ClosedCost;
    internal void Count(Journal journal){
        Spent=Cards=Pending=ClosedCost=0;
        foreach(var r in journal.Items){
            foreach(var f in r.Steps)if(f.SessionId==Id){
                if(r.Estimated&&f==r.Steps.Last()){Pending++;continue;}
                Spent+=f.Paid;
                if(r.Complete&&f==r.Steps.Last()){Cards++;ClosedCost+=10*r.Moves;}
            }
        }
    }
    public override string ToString(){return Start.ToString("dd.MM.yy HH:mm")+"     ·     "+Cards+" / "+Goal+" карт     ·     "+Spent+" уг.     "+(Ended?"Завершена":Paused?"Пауза":"Активна");}
}
sealed class Sessions {
    readonly string path;
    internal List<RunInfo> List=new List<RunInfo>();
    internal RunInfo Current {get{return List.FirstOrDefault(x=>!x.Ended);}}
    internal string ActiveId {get{return Current==null||Current.Paused?null:Current.Id;}}
    internal Sessions(string folder){
        path=folder;if(path==null||!Directory.Exists(path))return;
        foreach(var file in Directory.GetFiles(path,"*.json")){
            try{var x=Library.Read<RunInfo>(file);if(x.Id==Path.GetFileNameWithoutExtension(file))List.Add(x);}catch{}
        }
        List=List.OrderByDescending(x=>x.Start).ToList();
    }
    internal void Archive(string suffix){
        if(path!=null&&Directory.Exists(path))Directory.Move(path,path+suffix);
        List.Clear();
    }
    internal void Save(RunInfo x){
        if(path!=null)Library.Write(Path.Combine(path,x.Id+".json"),x);
        if(!List.Contains(x))List.Insert(0,x);
    }
}
sealed partial class Helper {
    int[] shown;
    int shownMove=-1;
    void ForgetHint(){shown=null;shownMove=-1;}
    void RememberHint(){
        if(board==null||mode!=2||result==null||result.Best<0||corrections.Any(v=>v>=0)||!Visible||WindowState==FormWindowState.Minimized)return;
        shown=board;shownMove=result.Best;
    }
    void Record(int[] data){
        var r=journal.Current;
        bool valid=shown!=null&&Visible&&WindowState!=FormWindowState.Minimized&&
            (shown.All(x=>x==0)||r!=null&&!r.Complete&&!r.Estimated&&shown.SequenceEqual(r.Last))&&
            shown.Where((v,i)=>v!=data[i]).Count()==1;
        journal.Observe(data,mode,active,valid?shownMove:-1,valid);
        ForgetHint();
        if(journal.Runs.Current!=null)journal.Runs.Current.Count(journal);
    }
    string SessionButton(){
        var r=journal==null?null:journal.Runs.Current;
        if(r==null)return "Сессия   ›";
        if(r.Paused)return "Сессия  ·  пауза";
        if(r.Limit>0&&r.Spent>=r.Limit)return "Лимит достигнут";
        if(r.Cards>=r.Goal)return "Цель достигнута";
        return r.Cards+"/"+r.Goal+"  ·  "+r.Spent+" уг.";
    }
    string RunLine(){
        var r=journal==null?null:journal.Runs.Current;
        if(r==null)return balance.HasValue?(balance<10?"На ход нужно ещё "+(10-balance.Value)+" уг.":"Баланс   "+balance+" уг."):"Сессия не начата";
        if(r.Paused)return "Сессия на паузе";
        return (r.Limit>0&&r.Spent>=r.Limit?"Лимит  ·  ":r.Cards>=r.Goal?"Цель  ·  ":"")+r.Cards+"/"+r.Goal+" карт    ·    "+r.Spent+(r.Limit>0?" / "+r.Limit:"")+" уг.";
    }
}
sealed partial class Dashboard {
    readonly Panel session=new Panel();
    readonly int? balance;
    internal void OpenSession(){Highlight(6);BuildSession();session.BringToFront();}
    void BuildSession(){
        foreach(Control c in session.Controls.Cast<Control>().ToArray())c.Dispose();
        var runs=journal.Runs;foreach(var x in runs.List)x.Count(journal);
        var r=runs.Current;
        L(session,"Турбовик    /    "+(balance.HasValue?"На экране   "+balance+" уг.":"Баланс не виден")+"      ·      10 угольков за ход",0,3,705,28).ForeColor=mint;
        L(session,"Цель, карт",0,44,118,25);
        L(session,"Лимит уг. (0 — без)",131,44,169,25);
        var goal=Num(session,0,72,115,1,300,r==null?10:r.Goal);
        var limit=Num(session,131,72,161,0,1000000,r==null?balance??0:r.Limit);
        if(r==null){
            B(session,"Начать сессию",311,68,190,()=>{runs.Save(new RunInfo{Goal=(int)goal.Value,Limit=(int)limit.Value,Initial=balance});BuildSession();});
        }else{
            B(session,"Применить",307,68,119,()=>{r.Goal=(int)goal.Value;r.Limit=(int)limit.Value;runs.Save(r);BuildSession();});
            B(session,r.Paused?"Продолжить":"Пауза",436,68,131,()=>{r.Paused=!r.Paused;runs.Save(r);BuildSession();});
            B(session,"Завершить",577,68,130,()=>{r.Ended=true;runs.Save(r);BuildSession();});
        }
        var label=L(session,"Начни сессию перед новой карточкой. Баланс подставляется в лимит автоматически.",0,121,706,52);
        var odds=L(session,"",188,186,515,49);
        B(session,"Прогноз цели",0,181,171,async delegate{
            int target=Math.Max(0,(int)goal.Value-(r==null?0:r.Cards));
            int cap=(int)limit.Value==0?balance??0:Math.Max(0,(int)limit.Value-(r==null?0:r.Spent));
            if(balance.HasValue)cap=Math.Min(cap,balance.Value);
            if(target==0){odds.Text="Цель достигнута";return;}
            if(cap==0){odds.Text="Нет запаса для расчёта. Проверь баланс или лимит.";return;}
            var t=library.Current();odds.Text="Расчёт по тактике «"+t.Title+"»…";
            var a=await Task.Run(()=>Coal.Estimate(Simulation.Run(t,27405,CancellationToken.None),cap,10,target));
            if(!odds.IsDisposed)odds.Text=string.Format("На {0} уг. ≈ {1:F1} новых карт   ·   шанс цели {2:P1}\nС начала следующей карты   /   {3}",cap,a[0],a[3],t.Title);
        });
        var list=Add(session,new ListBox(),0,245,707,111);
        list.BorderStyle=BorderStyle.None;
        foreach(var x in runs.List)list.Items.Add(x);
        list.SelectedIndexChanged+=delegate{
            var x=list.SelectedItem as RunInfo;if(x==null)return;
            label.Text="Карточки   "+x.Cards+" / "+x.Goal+"      ·      Потрачено   "+x.Spent+" уг.      ·      Среднее   "+(x.Cards==0?"—":(x.ClosedCost/(double)x.Cards).ToString("F1"))+
                "      ·      Ждут проверки   "+x.Pending+"\nСтартовый баланс   "+(x.Initial.HasValue?x.Initial.ToString():"—")+"     ·     Лимит   "+(x.Limit==0?"нет":x.Limit.ToString())+(x.Limit>0&&x.Spent>=x.Limit?" достигнут":"")+(x.Cards>=x.Goal?"     ·     Цель достигнута":"");
        };
        if(list.Items.Count>0)list.SelectedIndex=0;
        L(session,"Среднее по закрытым картам. Расход включает незавершённые. Лимит только предупреждает. На паузе сессии подсказки остаются. Закрой центр, чтобы продолжить сканирование.",0,367,710,62);
    }
}
