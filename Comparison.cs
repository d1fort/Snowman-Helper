using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class Standing {
    internal string Name;
    internal int[] Hist,First;
    internal int Moves, Rank, Min, Max;
    internal double Normal, Turbo;
    internal static List<Standing> Calculate(List<Tactic> plans,int n,CancellationToken token,Action<int> progress){
        var results=new List<Standing>();
        foreach(var plan in plans){
            token.ThrowIfCancellationRequested();
            var first=new int[31];int[] hist=Simulation.Run(plan,n,token,first);
            int moves=hist.Select((freq,i)=>freq*i).Sum();
            results.Add(new Standing{Hist=hist,First=first,Name=plan.Title,Moves=moves,Normal=moves/(double)n,Turbo=10.0*moves/n,
                Min=Array.FindIndex(hist,x=>x>0),Max=Array.FindLastIndex(hist,x=>x>0)});
            if(progress!=null)progress(results.Count);
        }
        var sorted=results.OrderBy(r=>r.Moves).ToList();
        for(int i=0;i<sorted.Count;i++)
            sorted[i].Rank=i>0&&sorted[i].Moves==sorted[i-1].Moves?sorted[i-1].Rank:i+1;
        return sorted;
    }
}

sealed class Comparison:Form {
    readonly List<Tactic> plans;
    readonly int n;
    readonly VScrollBar bar=new VScrollBar();
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly Color ink=Color.AliceBlue,mint=Color.FromArgb(96,225,202),
        muted=Color.FromArgb(173,190,212),gold=Color.FromArgb(255,186,98);
    List<Standing> rows;
    string status="Подготовка полей…";
    int visible; bool finished;
    internal Comparison(List<Tactic> plans,int n){
        this.plans=plans;this.n=n;
        Text="Snowman Helper   /   Сравнение тактик";
        AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;BackColor=Color.FromArgb(16,26,43);
        visible=Math.Min(plans.Count,Math.Max(4,Math.Min(10,(Screen.PrimaryScreen.WorkingArea.Height-276)/44)));
        ClientSize=new Size(772,211+44*visible);
        bar.SetBounds(751,137,17,visible*44);
        bar.Visible=false;bar.ValueChanged+=delegate{Invalidate();};Controls.Add(bar);
        KeyPreview=true;
        KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape)Close();};
        Shown+=Start;
        FormClosing+=delegate{if(rows==null&&!finished)stop.Cancel();};
    }
    async void Start(object sender,EventArgs e){
        var token=stop.Token;
        var progress=new Progress<int>(i=>{
            if(IsDisposed||rows!=null||token.IsCancellationRequested)return;
            status="Проверено тактик   "+i+" / "+plans.Count;Invalidate();
        });
        try{
            var data=await Task.Run(()=>Standing.Calculate(plans,n,token,((IProgress<int>)progress).Report),token);
            if(!IsDisposed&&!token.IsCancellationRequested)Display(data);
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!IsDisposed){status=ex.Message;Invalidate();}}
        finally{finished=true;stop.Dispose();}
    }
    internal void Display(List<Standing> data){
        rows=data;
        if(rows.Count>visible){
            bar.Maximum=rows.Count-1;bar.LargeChange=visible;bar.SmallChange=1;bar.Visible=true;
        }
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(rows==null||e.Y<137||e.Y>=137+visible*44)return;
        var r=rows[bar.Value+(e.Y-137)/44];
        using(var chart=new Distribution(r.Name,r.Hist,r.First))chart.ShowDialog(this);
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        if(rows!=null&&rows.Count>visible)
            bar.Value=Math.Max(0,Math.Min(rows.Count-visible,bar.Value-Math.Sign(e.Delta)*2));
    }
    static void Line(Graphics g,string value,int x,int y,int w,int size,Color color,bool bold=false,bool right=false){
        using(var font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)){
            TextRenderer.DrawText(g,value,font,new Rectangle(x,y,w,30),color,
                TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
                TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|(right?TextFormatFlags.Right:TextFormatFlags.Left));
        }
    }
    static string Number(double v){return v.ToString("F2",System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));}
    protected override void OnPaint(PaintEventArgs e){
        Render(e.Graphics);
    }
    internal void Render(Graphics g){
        g.Clear(BackColor);
        Line(g,"Расход угольков за карточку",22,13,433,22,ink,true);
        Line(g,n==Solver.Layouts.Count?"Все 27 405 раскладок":n+" партий на тактику",460,13,278,15,mint,true,true);
        if(rows==null){
            Line(g,status,22,59,715,16,muted);
            Line(g,"Закрой окно, чтобы остановить расчёт.",22,101,715,14,muted);
            return;
        }
        int tied=rows.Count(r=>r.Rank==1);
        string lead=tied==1?"Лучший результат   ·   "+rows[0].Name:"Первое место делят несколько тактик   ·   "+tied;
        Line(g,lead,22,53,714,17,mint,true);
        Line(g,"№",23,99,30,14,muted,true);
        Line(g,"Тактика",65,99,258,14,muted,true);
        Line(g,"Снеговик",340,99,115,14,muted,true,true);
        Line(g,"Турбовик",464,99,120,14,muted,true,true);
        Line(g,"Мин.–макс. ходов",592,99,144,14,muted,true,true);
        for(int j=0;j<visible;j++){
            var r=rows[j+bar.Value];int y=137+44*j;
            bool first=r.Rank==1;
            using(var brush=new SolidBrush(first?Color.FromArgb(23,65,69):Color.FromArgb(27,43,66)))
                g.FillRectangle(brush,14,y,735,41);
            Line(g,r.Rank.ToString(),23,y+5,37,15,first?mint:muted,true);
            Line(g,r.Name,65,y+5,283,15,first?mint:ink,true);
            Line(g,Number(r.Normal),350,y+5,105,16,ink,true,true);
            Line(g,Number(r.Turbo),464,y+5,120,16,gold,true,true);
            Line(g,r.Min+" – "+r.Max,604,y+5,132,15,muted,false,true);
        }
        int bottom=137+44*visible;
        Line(g,"Средний расход до четырёх кейсов. Один ход стоит 1 уголёк у Снеговика и 10 у Турбовика.",20,bottom+5,735,14,ink);
        Line(g,"Нажми на строку для разбора ходов. Все раскладки считаются равновероятными.",20,bottom+31,735,13,muted);
    }
}


