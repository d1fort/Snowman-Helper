using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

sealed partial class Dashboard {
    static bool Adjacent(int m){
        for(int i=0;i<30;i++)if((m&(1<<i))!=0&&(m&Solver.Around[i])!=0)return true;
        return false;
    }
    // Double the smaller inclusive binomial tail. Sum from the observed value
    // away from the mean, starting in log space to handle long histories.
    internal static double Tail(int n,int k,double p){
        if(n==0)return 1;
        if(k<n*p){k=n-k;p=1-p;}
        double log=k*Math.Log(p)+(n-k)*Math.Log(1-p);
        for(int j=1;j<=Math.Min(k,n-k);j++)log+=Math.Log((n-j+1.0)/j);
        double mass=Math.Exp(log),sum=mass;
        for(int j=k;j<n&&mass>0;j++){mass*=(n-j)*p/((j+1)*(1-p));sum+=mass;}
        return Math.Min(1,2*sum);
    }
    internal static string Patterns(Round[] a){
        int n=a.Length;if(n==0)return "Пока нет завершённых карточек.";
        var masks=a.Select(Mask).ToArray();
        var cells=Enumerable.Range(0,30).Select(i=>new{Id=i,K=masks.Count(m=>(m&(1<<i))!=0)}).OrderByDescending(x=>x.K).ToArray();
        var high=cells.First();var low=cells.Last();
        int near=masks.Count(Adjacent);
        double expected=Solver.Layouts.Count(Adjacent)/27405.0;
        var flags=cells.Where(x=>Tail(n,x.K,4.0/30)*31<.05).Select(x=>Solver.Name(x.Id)).ToList();
        if(Tail(n,near,expected)*31<.05)flags.Add("соседство");
        var top=masks.GroupBy(m=>m).OrderByDescending(g=>g.Count()).First();
        string repeat=top.Count()<2?"Без повторений":string.Join("  ",Enumerable.Range(0,30).Where(i=>(top.Key&(1<<i))!=0).Select(Solver.Name))+"   × "+top.Count();
        return string.Format("Чаще всего    {0}   ·   {1}/{2}   ({3:P1})        Реже всего    {4}   ·   {5}/{2}   ({6:P1})\n\nСоседние кейсы    {7:P1}    /    по модели {8:P1}       Повторов    {9}\nСамая частая повторная раскладка    {10}\n\n{11}\n\nПроверены 30 клеток и соседство. Двусторонний биномиальный тест, поправка Бонферрони, общий порог 5%. Модель предполагает независимые равновероятные поля. Неполный журнал и ошибки распознавания могут исказить результат. Прошлые партии не меняют подсказки.",
            Solver.Name(high.Id),high.K,n,(double)high.K/n,Solver.Name(low.Id),low.K,(double)low.K/n,(double)near/n,expected,n-masks.Distinct().Count(),repeat,
            flags.Count==0?"Значимых отклонений не обнаружено.":"Есть отклонения от модели у "+string.Join(", ",flags));
    }
    internal static int Streak(Round[] a,Func<int,bool> match){
        int best=0,run=0;foreach(var r in a){run=match(r.Moves)?run+1:0;best=Math.Max(best,run);}return best;
    }
    static string Records(Round[] a){
        if(a.Length==0)return "Заверши карточку Турбовика для первого отчёта.";
        var best=a.OrderBy(r=>r.Moves).First();
        var times=a.Where(r=>r.Steps.Count==r.Moves&&r.Steps.All(f=>f.Seen!=DateTime.MinValue))
            .Select(r=>r.Steps.Skip(1).Select((f,i)=>(f.Seen-r.Steps[i].Seen).TotalSeconds).ToArray())
            .Where(x=>x.Length>0&&x.All(d=>d>=0&&d<=120)).Select(x=>x.Sum()).ToArray();
        string time=times.Length==0?"нет полных записей":times.Average().ToString("F1")+" с    ·    рекорд "+times.Min().ToString("F1")+" с    ·    карт "+times.Length;
        var fastest=a.Where(r=>r.Steps.Count==r.Moves).Select(r=>r.Steps.FindIndex(f=>f.Cells.Any(x=>x>=3))+1).Where(i=>i>0).ToArray();
        return "Лучшая карточка    "+best.Moves*10+" уг.    ·    "+best.Time.ToString("dd.MM.yyyy HH:mm")+"    ·    "+best.Strategy+
            "\nСамая дорогая    "+a.Max(r=>r.Moves)*10+" уг.        Идеальных за 4 хода    "+a.Count(r=>r.Moves==4)+
            "\n\nСерия до 10 ходов включительно    "+Streak(a,x=>x<=10)+"      /      Серия от 15 ходов    "+Streak(a,x=>x>=15)+
            "\nПервый кейс в среднем на ходу    "+(fastest.Length==0?"—":fastest.Average().ToString("F2"))+
            "\n\nОт первого до последнего хода    "+time+
            "\nДля времени нужны все ходы и интервалы до двух минут."+
            "\n\n"+Follow(a)+"\nСерии считаются по закрытым картам выбранного периода.";
    }
    void Report(){ShowReport(false);}
    void ShowReport(bool test){
        var a=sample.ToArray();if(a.Length==0)throw new Exception("Нет закрытых карточек за выбранный период.");
        var plans=library.All().Select(t=>t.Copy()).ToArray();
        using(var f=new Form{Text="Турбовик   /   "+days.Text,BackColor=bg,ForeColor=ForeColor,Font=Font,ClientSize=new Size(712,475),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,MaximizeBox=false})
        using(var cts=new CancellationTokenSource()){
            var token=cts.Token;
            L(f,"Карточек   "+a.Length+"      /      Средний расход   "+a.Average(r=>r.Moves*10).ToString("F2")+" уг.      /      "+days.Text,18,17,675,28).ForeColor=mint;
            var body=L(f,Records(a),18,107,676,343);body.Padding=new Padding(15);body.BackColor=panel;
            var list=Add(f,new ListBox(),18,107,676,245);list.BorderStyle=BorderStyle.None;list.Visible=false;
            var note=L(f,"",18,363,676,99);note.Visible=false;
            Action<bool> table=v=>{body.Visible=!v;list.Visible=note.Visible=v;};
            B(f,"Рекорды",18,54,195,()=>{table(false);body.Text=Records(a);});
            var patterns=B(f,"Закономерности",221,54,199,()=>{table(false);body.Text=Patterns(a);});
            bool started=false;
            B(f,"Тактики на моих полях",428,54,266,async delegate{
                table(true);if(started)return;started=true;
                var masks=a.Select(Mask).ToArray();
                var data=new List<Tuple<string,double,double>>();
                try{
                    foreach(var t in plans){
                        note.Text="Проверяю «"+t.Title+"»   ·   "+(data.Count+1)+" / "+plans.Length+"     Закрытие окна остановит расчёт.";
                        var item=await Task.Run(()=>{
                            var costs=new Dictionary<int,int>();
                            var hist=Simulation.Run(t,27405,token,null,costs);
                            return Tuple.Create(t.Title,masks.Average(m=>10.0*costs[m]),10*Distribution.Mean(hist));
                        },token);
                        if(token.IsCancellationRequested||f.IsDisposed)return;
                        data.Add(item);
                        list.Items.Clear();
                        foreach(var row in data.OrderBy(x=>x.Item2))list.Items.Add(string.Format("  {0,-26}     Свои поля  {1:F2} уг.      /      Все поля  {2:F2} уг.",row.Item1,row.Item2,row.Item3));
                    }
                    var best=data.OrderBy(x=>x.Item2).First();
                    note.Text="Минимум на записанных полях    "+best.Item1+"   ·   "+best.Item2.ToString("F2")+" уг.\nТвой фактический расход    "+a.Average(x=>10*x.Moves).ToString("F2")+" уг. за карту.\nСравнение с первого хода, включая повторы. На других полях лидер может измениться. Выбор тактики остаётся за тобой.";
                }catch(OperationCanceledException){}catch(Exception ex){if(!f.IsDisposed){note.Text=ex.Message;started=false;}}
            });
            f.FormClosing+=delegate{cts.Cancel();};
            if(test){
                f.ShowInTaskbar=false;f.Opacity=0;
                f.Shown+=delegate{
                    foreach(string name in new[]{"records","patterns"}){
                        if(name=="patterns")patterns.PerformClick();
                        using(var pic=new Bitmap(712,475)){
                            using(var g=Graphics.FromImage(pic)){
                                g.Clear(bg);
                                foreach(Control c in f.Controls)if(c.Visible)using(var img=new Bitmap(c.Width,c.Height)){
                                    c.DrawToBitmap(img,c.ClientRectangle);g.DrawImageUnscaled(img,c.Location);
                                }
                            }
                            pic.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    f.Close();
                };
            }
            f.ShowDialog(this);
        }
    }
}
