using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

sealed class Selector:Form {
    Point start;
    bool drag;
    internal Rectangle Box;
    internal Selector(Rectangle bounds){
        Text="Выдели поле";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        Bounds=bounds;TopMost=true;DoubleBuffered=true;BackColor=Color.Black;Opacity=.48;
        Cursor=Cursors.Cross;
        KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();};
        MouseDown+=(s,e)=>{start=e.Location;drag=true;};
        MouseMove+=(s,e)=>{if(drag){Box=Rectangle.FromLTRB(Math.Min(start.X,e.X),Math.Min(start.Y,e.Y),Math.Max(start.X,e.X)+1,Math.Max(start.Y,e.Y)+1);Invalidate();}};
        MouseUp+=(s,e)=>{drag=false;if(Box.Width<270||Box.Height<220)return;Box.Offset(Location);DialogResult=DialogResult.OK;};
    }
    protected override void OnPaint(PaintEventArgs e){
        using(var pen=new Pen(Color.Aqua,4))e.Graphics.DrawRectangle(pen,Box);
        TextRenderer.DrawText(e.Graphics,"Обведи по внешним краям все 30 клеток.   Esc — отмена",SystemFonts.CaptionFont,new Point(24,24),Color.White);
    }
}

sealed partial class Dashboard:Form {
    readonly Journal journal;readonly Library library;
    readonly Color bg=Color.FromArgb(16,26,43),panel=Color.FromArgb(29,47,72),mint=Color.FromArgb(96,225,202);
    readonly List<Button> tabs=new List<Button>();
    void Highlight(int n){
        for(int i=0;i<tabs.Count;i++){
            var b=tabs[i];b.BackColor=i==n?mint:panel;b.ForeColor=i==n?bg:Color.AliceBlue;
            b.FlatAppearance.MouseOverBackColor=i==n?mint:Color.FromArgb(45,70,97);
        }
    }
    readonly Panel stats=new Panel(),history=new Panel(),search=new Panel();
    readonly ListBox rounds=new ListBox(),ranking=new ListBox();
    readonly Label[] grid=new Label[30];
    Label info,description,progress;
    Button review,confirm,run,save;ComboBox breadth;
    int frame;
    List<Tactic> candidates;
    List<Standing> scores;
    CancellationTokenSource stop;
    T Add<T>(Control parent,T c,int x,int y,int w,int h,string text="") where T:Control{
        c.SetBounds(x,y,w,h);c.Text=text;c.ForeColor=ForeColor;c.BackColor=c is Label?bg:panel;
        parent.Controls.Add(c);return c;
    }
    Button B(Control p,string title,int x,int y,int w,Action act){
        var b=Add(p,new Button(),x,y,w,36,title);
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.ForeColor=mint;b.Cursor=Cursors.Hand;
        b.Click+=delegate{try{act();}catch(Exception ex){MessageBox.Show(this,ex.Message);}};return b;
    }
    Label L(Control p,string text,int x,int y,int w,int h){
        var l=Add(p,new Label(),x,y,w,h,text);l.UseMnemonic=false;return l;
    }
    internal Dashboard(Journal j,Library lib,Options options=null,int? coins=null){
        balance=coins;
        opt=options??new Options();
        journal=j;library=lib;Text="Snowman Helper   /   Мой центр";
        AutoScaleMode=AutoScaleMode.None;Font=new Font("Segoe UI",10);
        BackColor=bg;ForeColor=Color.AliceBlue;ClientSize=new Size(752,510);
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;StartPosition=FormStartPosition.CenterScreen;
        var pages=new[]{stats,history,search,analysis,calc,settings,session};string[] names={"Статистика","Повторы","Поиск","Аналитика","Угольки","Настройки","Сессии"};
        for(int i=0;i<pages.Length;i++){
            int k=i;var page=pages[i];Add(this,page,18,68,716,430);page.BackColor=bg;
            tabs.Add(B(this,names[i],18+i*103,15,99,()=>{Highlight(k);if(k==0)RefreshStats();if(k==6)BuildSession();if(k==3&&updateSample!=null)updateSample();pages[k].BringToFront();}));
        }
        Add(history,rounds,0,5,235,330);
        B(history,"Другие тактики",0,345,235,Alternatives);rounds.BorderStyle=BorderStyle.None;
        foreach(var r in j.Items)rounds.Items.Add(r);
        for(int i=0;i<30;i++){
            var l=grid[i]=L(history,"",261+i%6*74,6+i/6*53,68,47);l.TextAlign=ContentAlignment.MiddleCenter;
        }
        info=L(history,"Пока нет партий Турбовика.",260,276,450,62);
        B(history,"◀  Назад",261,345,125,()=>{frame--;Replay();});
        B(history,"Вперёд  ▶",393,345,125,()=>{frame++;Replay();});
        confirm=B(history,"Проверить итог",525,345,175,Confirm);
        confirm.Enabled=false;
        review=B(history,"Разбор и удача",0,389,235,Review);review.Enabled=false;L(history,"«К» — кейс, «+» — оранжевая рамка.",260,396,440,30);
        rounds.SelectedIndexChanged+=delegate{frame=0;Replay();};
        if(rounds.Items.Count>0)rounds.SelectedIndex=0;
        L(search,"Выбери число новых схем. Поиск сравнит их с библиотекой на всех 27 405 полях. Меньший расход лучше. Расчёт идёт в одном фоновом потоке.",0,0,706,55);
        breadth=Pick(search,0,67,97,new object[]{8,24,48,96},1);run=B(search,"Начать поиск",106,62,154,FindBest);
        progress=L(search,"Расчёт выполняется на компьютере.",272,70,437,28);
        Add(search,ranking,0,115,365,257);ranking.BorderStyle=BorderStyle.None;
        description=L(search,"Здесь появятся параметры выбранной схемы.",387,115,325,185);
        save=B(search,"Сохранить в мои тактики",387,314,318,Store);save.Enabled=false;
        ranking.SelectedIndexChanged+=delegate{ShowPlan();};
        L(search,"Расход указан в угольках Турбовика. В игре выбери сохранённую тактику вручную.",0,390,710,36);
        FormClosing+=delegate{if(stop!=null)stop.Cancel();};
        BuildAnalysis();BuildCalc();BuildSettings();RefreshStats();stats.BringToFront();Highlight(0);
    }
    void RefreshStats(){
        foreach(Control c in stats.Controls.Cast<Control>().ToArray())c.Dispose();
        var a=journal.Items.Where(r=>r.Complete).ToArray();
        L(stats,"ТУРБОВИК    /    ОБЩИЙ ИТОГ",0,5,300,28).ForeColor=mint;
        L(stats,Follow(a),303,2,406,28).TextAlign=ContentAlignment.MiddleRight;
        var v=new[]{a.Length.ToString(),(a.Length*4).ToString(),(a.Sum(r=>r.Moves)*10).ToString(),a.Length==0?"—":a.Average(r=>r.Moves*10).ToString("F1")};
        string[] caption={"Карточки","Кейсы","Угольки","За карточку"};
        for(int i=0;i<4;i++){
            var cell=L(stats,v[i],i*180,42,170,52);cell.Font=new Font("Segoe UI",18,FontStyle.Bold);
            cell.TextAlign=ContentAlignment.MiddleCenter;cell.BackColor=panel;
            var name=L(stats,caption[i],i*180,94,170,32);name.BackColor=panel;name.ForeColor=mint;name.TextAlign=ContentAlignment.MiddleCenter;
        }
        L(stats,a.Length==0?"Начни партию Турбовика. Обычный Снеговик в журнал не попадает.":
            "Сегодня   "+a.Count(r=>r.Time.Date==DateTime.Today)+"     /     Лучшая партия   "+a.Min(r=>r.Moves)+" ход.     /     Худшая   "+a.Max(r=>r.Moves)+" ход.",0,147,704,32);
        var box=Add(stats,new ListBox(),0,191,710,146);box.BorderStyle=BorderStyle.None;
        foreach(var group in a.GroupBy(r=>r.Strategy).OrderBy(g=>g.Average(r=>r.Moves)))
            box.Items.Add(string.Format("{0}     ·     партий {1}     ·     {2:F2} хода     ·     {3:F1} угольков за карточку",group.Key,group.Count(),group.Average(r=>r.Moves),group.Average(r=>10*r.Moves)));
        L(stats,"Ждут проверки   "+journal.Items.Count(r=>!r.Complete&&r.Estimated)+"     /     Фрагменты   "+journal.Items.Count(r=>!r.Complete&&!r.Estimated)+"     "+journal.Error,0,340,710,31).ForeColor=mint;
        L(stats,"Пока центр открыт, сканирование на паузе.",0,385,420,40);
        B(stats,"Рекорды и закономерности",437,380,273,()=>{days.SelectedIndex=0;updateSample();Report();});
    }
    Round Selected {get{return rounds.SelectedItem as Round;}}
    void Replay(){
        var r=Selected;if(r==null)return;
        frame=Math.Max(0,Math.Min(frame,r.Steps.Count-1));var f=r.Steps[frame];
        for(int i=0;i<30;i++){
            var l=grid[i];int v=f.Cells[i];
            l.Text=Solver.Name(i)+(v==0?"":v>=3?"  К":"  ✓")+(v>0&&v%2==0?"+":"");
            l.BackColor=i==f.Move?mint:v>=3?Color.SaddleBrown:panel;
            l.ForeColor=i==f.Move?bg:v==0?Color.LightSteelBlue:Color.White;
        }
        info.Text=string.Format("Кадр {0}/{1}   ·   открыто {2}   ·   {3}\nХод {4}   /   совет {5}   /   {6} угольков",frame+1,r.Steps.Count(),f.Cells.Count(x=>x!=0),f.Plan,
            f.Move<0?"неизвестен":Solver.Name(f.Move),f.Advice<0?"—":Solver.Name(f.Advice),10*f.Cells.Count(x=>x!=0));
        review.Enabled=r.Complete;confirm.Enabled=!r.Complete&&(r.Estimated||r.Last.Count(v=>v>=3)==3);
    }
    void Confirm(){
        var r=Selected;
        if(!r.Estimated){
            var s=new Solver(r.Last,library.Current());
            var menu=new ContextMenuStrip();
            foreach(int i in Enumerable.Range(0,30).Where(i=>r.Last[i]==0&&s.Hits[i]>0)){
                int k=i;
                menu.Items.Add("Последний кейс "+Solver.Name(k),null,delegate{
                    if(MessageBox.Show(this,"Подтвердить последний ход "+Solver.Name(k)+" и итог "+(r.Moves+1)*10+" угольков без других ходов?","Турбовик",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                    var cells=(int[])r.Last.Clone();cells[k]=Enumerable.Range(0,30).Any(j=>cells[j]>=3&&(Solver.Around[k]&(1<<j))!=0)?4:3;
                    r.Steps.Add(new Frame{Seen=DateTime.MinValue,Cells=cells,Plan=r.Steps.Last().Plan,SessionId=r.Steps.Last().SessionId,Paid=10,Advice=-1,Move=k});Finish(r);
                });
            }
            menu.Show(confirm,0,confirm.Height);return;
        }
        if(MessageBox.Show(this,"Последним был "+Solver.Name(r.Steps.Last().Move)+"? Всего "+r.Moves+" ходов, "+r.Moves*10+" угольков. Включить в статистику?","Турбовик",MessageBoxButtons.YesNo)==DialogResult.Yes)Finish(r);
    }
    void Finish(Round r){
        r.Complete=true;r.Estimated=false;journal.Store(r);int i=rounds.SelectedIndex;rounds.Items[i]=r;rounds.SelectedIndex=i;frame=r.Steps.Count-1;Replay();
        if(journal.Error!="")MessageBox.Show(this,journal.Error);
    }
    async void FindBest(){
        if(stop!=null){stop.Cancel();return;}
        stop=new CancellationTokenSource();var token=stop.Token;
        run.Text="Остановить";ranking.Items.Clear();save.Enabled=false;description.Text="Проверяю все раскладки…";
        candidates=library.All();int extra=(int)breadth.SelectedItem;breadth.Enabled=false;int total=candidates.Count+extra;
        var p=new Progress<int>(i=>{if(!IsDisposed&&stop!=null&&!token.IsCancellationRequested)progress.Text="Проверено   "+i+" / "+total;});
        try{
            scores=await Task.Run(()=>SearchPlans.Run(candidates,extra,token,((IProgress<int>)p).Report),token);
            if(IsDisposed||token.IsCancellationRequested)return;
            foreach(var r in scores)ranking.Items.Add(r.Rank+".   "+r.Name+"    ·    "+r.Turbo.ToString("F2"));
            ranking.SelectedIndex=0;progress.Text="Проверено вариантов   "+total;
        }catch(OperationCanceledException){if(!IsDisposed){progress.Text="Остановлено";description.Text="";}}
        catch(Exception ex){if(!IsDisposed)progress.Text=ex.Message;}
        finally{stop.Dispose();stop=null;if(!IsDisposed){breadth.Enabled=true;run.Text="Начать поиск";}}
    }
    Tactic Choice(){return candidates.First(t=>t.Title==scores[ranking.SelectedIndex].Name);}
    void ShowPlan(){
        if(ranking.SelectedIndex<0)return;
        var t=Choice();var row=scores[ranking.SelectedIndex];
        var moves=string.Join(" → ",t.Stages.SelectMany(x=>x).Select(Solver.Name));
        description.Text=t.Title+"\n\nСреднее   "+row.Turbo.ToString("F2")+" угольков\nДиапазон   "+row.Min+" – "+row.Max+" ходов\n"+
            (t.Probability?"По вероятности":t.Policy>0?new[]{"","Экономная","Агрессивная","Сбалансированная","Умная 3.0","Адаптивная"}[t.Policy]:"Вес информации   "+(t.Weight==0?18:t.Weight)+"%")+"\n"+(t.Deep?"Расчёт концовки включён":"Обычный расчёт")+"\n"+(moves==""?"Свободный старт":moves);
        save.Enabled=!library.All().Any(x=>x.Title==t.Title);
    }
    void Store(){
        var t=Choice().Copy();t.Validate();library.Custom.Add(t);
        try{library.Save();}catch{library.Custom.Remove(t);throw;}
        foreach(var pick in calc.Controls.OfType<ComboBox>())if(pick.Items.Count>0&&pick.Items[0] is Tactic)pick.Items.Add(t);
        save.Enabled=false;progress.Text="Сохранено в список тактик   ·   "+t.Title;
    }
}

