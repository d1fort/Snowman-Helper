using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

sealed class Distribution:Form {
    internal readonly Action<Graphics> Render;
    internal static double Mean(int[] h){return h.Select((v,i)=>(double)v*i).Sum()/h.Sum();}
    internal Distribution(string title,int[] h,int[] first=null,int price=10){
        Text=title;BackColor=Color.FromArgb(16,26,43);ForeColor=Color.AliceBlue;
        FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
        MaximizeBox=MinimizeBox=false;ClientSize=new Size(610,386);DoubleBuffered=true;
        double n=h.Sum(),mean=Mean(h);
        int lo=Array.FindIndex(h,v=>v>0),hi=Array.FindLastIndex(h,v=>v>0);
        int median=Enumerable.Range(0,31).First(i=>h.Take(i+1).Sum()*2>=n);
        double sd=Math.Sqrt(h.Select((v,i)=>v*(i-mean)*(i-mean)).Sum()/n);
        Paint+=(o,e)=>Render(e.Graphics);
        Render=g=>{
            g.Clear(BackColor);var mint=Color.FromArgb(96,225,202);
            Action<string,int,int> line=(s,y,size)=>Helper.LabelAt(g,s,18,y,580,28,size,ForeColor);
            Helper.LabelAt(g,first==null?"До закрытия карточки":title,18,12,574,33,20,mint,true);
            line(string.Format("Среднее   {0:F2} хода     ·     {1:F1} уголька     ·     медиана   {2}",mean,mean*price,median),49,16);
            line("Диапазон   "+lo+"–"+hi+"     ·     разброс (σ)   "+sd.ToString("F2")+(first==null?"":"     ·     первый кейс в среднем на ходу "+Mean(first).ToString("F2")),78,14);
            int step=Math.Min(53,570/(hi-lo+1)),max=h.Max();
            for(int i=lo;i<=hi;i++){
                int x=18+(i-lo)*step,y=244-(h[i]>0?Math.Max(1,108*h[i]/max):0);
                using(var brush=new SolidBrush(i==median?mint:Color.SteelBlue))g.FillRectangle(brush,x+2,y,step-4,244-y);
                Helper.LabelAt(g,i.ToString(),x,246,step,21,12,ForeColor,false,true);
                if(h[i]>0)Helper.LabelAt(g,100*h[i]/n<1?"<1":(100*h[i]/n).ToString("F0"),x,y-23,step,22,11,mint,true,true);
            }
            line("Шанс закончить за   "+string.Join("      ",new[]{6,8,10,12}.Select(i=>i+"  ·  "+(h.Take(i+1).Sum()/n).ToString("P1"))),274,14);
            line("Больше 15 ходов   "+(h.Skip(16).Sum()/n).ToString("P2")+"     /     "+n+" раскладок     /     "+price+" уг. за ход",306,14);
            line("Внизу — ходы, над столбцами — доля в %. Все подходящие поля равновероятны.",342,13);
        };
    }
}
sealed partial class Helper {
    string finishText="Жду следующую карточку";
    Round rated;
    async void RateCard(){
        var r=journal.Current;
        if(r==null||!r.Complete||r.Rules==null||r.Estimated){rated=null;finishText=r!=null&&r.Estimated?"Подтверди итог в повторах":"Жду следующую карточку";return;}
        if(rated==r)return;
        rated=r;
        finishText="Сравниваю с симуляцией…";
        var h=await Task.Run(()=>Simulation.Run(r.Rules,27405,CancellationToken.None));
        if(IsDisposed||rated!=r)return;
        finishText=r.Moves*10+" уг.  ·  дешевле "+(h.Skip(r.Moves+1).Sum()/27405.0).ToString("P1")+" партий модели";
        Invalidate();
    }
    readonly List<int> picks=new List<int>();
    int[] forecast;
    CancellationTokenSource calcStop;
    static string Tip(Tactic t){
        int i=Array.FindIndex(Library.Defaults(),p=>p.Title==t.Title);
        return i<0?string.IsNullOrEmpty(t.Notes)?"Своя схема":t.Notes.Substring(0,Math.Min(45,t.Notes.Length)):
            new[]{"Сразу проверяет соседей рамки · быстрый первый кейс","Сначала все шесть точек","Учитывает шанс и пользу рамки","Ищет самый вероятный кейс","Просчитывает концовку","Оценивает полезность рамки","Приоритет шансу кейса","Учитывает худший исход","Рекомендуем · 112,85 уг. в среднем","Меняет расчёт по ситуации"}[i];
    }
    async void Predict(){
        if(calcStop!=null)calcStop.Cancel();
        picks.Clear();forecast=null;
        if(result==null||result.Best<0)return;
        var s=result;var b=board;var t=active.Copy();
        int excluded=0;
        for(int i=0;i<3&&s.Best>=0;i++){
            picks.Add(s.Best);excluded|=1<<s.Best;
            if(i<2)s=new Solver(b,t,null,excluded);
        }
        if(!opt.Expanded)return;
        var source=calcStop=new CancellationTokenSource();var token=source.Token;
        try{
            var hist=await Task.Run(()=>Simulation.Forecast(b,t,token),token);
            if(!IsDisposed&&!token.IsCancellationRequested&&b==board){forecast=hist;Invalidate();}
        }catch(OperationCanceledException){}finally{if(calcStop==source)calcStop=null;source.Dispose();}
    }
    void DrawExtra(Graphics g){
        bool ok=result!=null&&result.Best>=0;
        Tile(g,panel,15,551,296,32);
        string title=opt.Expanded?"Свернуть   ▲":"Почему сюда?   ▾";
        LabelAt(g,title,22,551,147,32,13,mint,true);
        LabelAt(g,corrections.Any(v=>v>=0)?"Сбросить правки":SessionButton(),171,551,131,32,13,amber,true,true);
        if(!opt.Expanded)return;
        int y=590;
        if(opt.PanelHints){
            for(int j=0;j<3;j++){
                int x=15+100*j;Tile(g,panel,x,y,96,34);
                string text=ok&&j<picks.Count?Solver.Name(picks[j])+"   "+result.Chance(picks[j]):"—";
                LabelAt(g,text,x,y,96,34,14,j==0?mint:ink,true,true);
            }
            y+=40;
        }
        if(ok){
            int k=result.Best;
            LabelAt(g,Solver.Name(k)+"  ·  кейс в "+result.Hits[k]+" из "+result.Total+" раскладок",17,y,295,24,14,ink,true);
            string why=result.Reason.StartsWith("Этап")?"Очередная точка выбранной схемы":result.Hits[k]==result.Total?"Кейс при любом расположении":result.Reason.StartsWith("Поиск")?"Рамке ещё нужен соседний кейс":result.Reason=="Расчёт до конца"?"Минимум промахов в среднем":result.Reason=="На два хода вперёд"?"Сравнили до пяти ходов и их продолжения":active.Probability||active.Policy==2?"Наибольший шанс найти кейс":"Учитываем шанс и сведения от рамки";
            LabelAt(g,why,17,y+23,295,23,13,soft);
            string cost=forecast==null?"Считаю прогноз…":"Ещё ≈ "+Distribution.Mean(forecast).ToString("F1")+" хода"+(mode==0?"":"  ·  "+(Distribution.Mean(forecast)*(mode==2?10:1)).ToString("F1")+" уг.")+"   ›";
            LabelAt(g,cost,17,y+49,295,26,15,mint,true);
        }else LabelAt(g,status,17,y+10,295,34,14,soft);
        LabelAt(g,RunLine(),17,y+78,295,25,13,amber,true);
    }
    bool ExtraClick(int x,int y){
        if(y>=548&&y<587&&x>=165){
            if(corrections.Any(v=>v>=0)){ResetFix();pending=null;Clear("Проверяю поле");}
            else CenterPanel(true);
            return true;
        }
        if(y>=548&&y<587||y>=50&&y<120){
            opt.Expanded=!opt.Expanded;SetSize();SavePrefs();Predict();Invalidate();return true;
        }
        if(y>=587){
            if(forecast!=null&&board!=null&&mode!=0)using(var chart=new Distribution("Прогноз   /   "+active.Title,forecast,null,mode==2?10:1))chart.ShowDialog(this);
            return true;
        }
        return false;
    }
}
sealed partial class Dashboard {
    static string Follow(IEnumerable<Round> source){
        var frames=source.SelectMany(r=>r.Steps).Where(f=>f.Displayed&&f.Move>=0&&f.Advice>=0).ToArray();
        if(frames.Length==0)return "Нет подтверждённых подсказок";
        int same=frames.Count(f=>f.Move==f.Advice);
        return "По совету   "+same+" из "+frames.Length+"   ("+((double)same/frames.Length).ToString("P0")+")";
    }
    async void Review(){
        var r=Selected;if(r==null||!r.Complete)return;
        var t=r.Rules??library.All().FirstOrDefault(x=>x.Title==r.Strategy);
        if(t==null){MessageBox.Show(this,Follow(new[]{r})+"\nДля сравнения нужна одна доступная тактика.");return;}
        int mask=Enumerable.Range(0,30).Where(i=>r.Last[i]>=3).Sum(i=>1<<i);
        review.Enabled=false;
        try{
            var h=await Task.Run(()=>Simulation.Run(t,27405,CancellationToken.None));
            if(IsDisposed)return;
            int replay=Coal.Replay(mask,t)*10;
            MessageBox.Show(this,Follow(new[]{r})+"\n"+(r.Rules==null?"Текущие правила тактики":"Правила из записи")+"   ·   "+t.Title+
                "\n\nПотрачено   "+r.Moves*10+" уг.\nПо тактике с начала на этом поле   "+replay+" уг."+
                "\n\nТвой расход ниже, чем в "+(h.Skip(r.Moves+1).Sum()/27405.0).ToString("P1")+" раскладок.\nТакой же расход в "+(h[r.Moves]/27405.0).ToString("P1")+
                " раскладок.\nПо модели из 27 405 равновероятных полей.\nНа результат влияют и раскладка, и твои решения.","Разбор карточки");
        }finally{if(!IsDisposed)review.Enabled=true;}
    }
}
