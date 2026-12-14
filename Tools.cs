using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

static class Coal {
    // Renewal recurrence counts only fully paid cards. Independent uniform layouts.
    internal static double[] Estimate(int[] hist,int budget,int price,int goal){
        double total=hist.Sum();
        int cap=budget/price;
        var p=hist.Select(x=>x/total).ToArray();
        int max=Array.FindLastIndex(hist,x=>x>0);
        double mean=p.Select((x,i)=>x*i).Sum();
        double[] expected=new double[cap+1];
        for(int i=1;i<=cap;i++)
            for(int j=4;j<=max&&j<=i;j++)expected[i]+=p[j]*(1+expected[i-j]);
        double[] dist=new double[goal*max+1];dist[0]=1;
        for(int k=0;k<goal;k++){
            for(int i=(k+1)*max;i>=0;i--){
                double sum=0;
                for(int j=4;j<=max&&j<=i;j++)sum+=dist[i-j]*p[j];
                dist[i]=sum;
            }
        }
        double prob=0,cumulative=0;int q=0;
        for(int i=0;i<dist.Length;i++){
            if(i<=cap)prob+=dist[i];
            cumulative+=dist[i];if(q==0&&cumulative>=.9)q=i;
        }
        return new[]{expected[cap],mean*price,mean*price*goal,prob,q*price};
    }
    internal static int Replay(int mask,Tactic t){
        var b=new int[30];int hits=0;
        for(int i=1;i<=30;i++){
            int k=new Solver(b,t).Best;
            if(k<0||b[k]!=0)throw new Exception("Невозможно воспроизвести поле");
            int hit=(mask>>k)&1;b[k]=1+2*hit+((mask&Solver.Around[k])==0?0:1);
            hits+=hit;if(hits==4)return i;
        }
        throw new Exception("В поле нет четырёх кейсов");
    }
}
sealed partial class Dashboard {
    Options opt;
    Panel analysis=new Panel(),calc=new Panel(),settings=new Panel();
    ComboBox days;Action updateSample;
    Round[] sample=new Round[0];
    ComboBox Pick(Control c,int x,int y,int w,object[] values,int selected){
        var box=Add(c,new ComboBox(),x,y,w,29);
        box.FlatStyle=FlatStyle.Flat;box.DropDownStyle=ComboBoxStyle.DropDownList;box.Items.AddRange(values);
        box.SelectedIndex=Math.Max(0,Math.Min(selected,values.Length-1));return box;
    }
    CheckBox Toggle(Control p,string name,int x,int y,int w,bool value,Action<bool> set){
        var b=Add(p,new CheckBox(),x,y,w,28,name);b.BackColor=bg;b.Checked=value;
        b.CheckedChanged+=delegate{set(b.Checked);};return b;
    }
    NumericUpDown Num(Control p,int x,int y,int w,int min,int max,int value){
        var b=Add(p,new NumericUpDown(),x,y,w,28);b.Minimum=min;b.Maximum=max;b.Value=value;
        b.ThousandsSeparator=true;return b;
    }
    void BuildCalc(){
        L(calc,"На сколько карточек хватит угольков?",0,4,700,31).ForeColor=mint;
        L(calc,"Режим",0,48,168,24);L(calc,"Угольки",180,48,145,24);
        L(calc,"Цель, карточек",332,48,144,24);L(calc,"Тактика",480,48,220,24);
        var mode=Pick(calc,0,75,168,new object[]{"Турбовик","Снеговик"},0);
        var budget=Num(calc,180,75,139,0,1000000,balance??10000);
        var target=Num(calc,332,75,132,1,300,50);
        var choose=Pick(calc,480,75,230,library.All().ToArray(),library.All().FindIndex(x=>x.Title==library.Active));
        var report=L(calc,"Укажи запас угольков и цель. Результат учитывает только полностью закрытые карточки.",0,174,710,158);
        report.BackColor=panel;report.Padding=new Padding(14);report.Font=new Font("Segoe UI",11);
        L(calc,"Секунд на ход",195,126,128,30);
        var seconds=Num(calc,319,124,73,1,120,3);
        Button go=null;
        go=B(calc,"Рассчитать",0,119,167,async delegate{
            go.Enabled=false;report.Text="Считаю 27 405 раскладок…";
            var t=(Tactic)choose.SelectedItem;int price=mode.SelectedIndex==0?10:1,coins=(int)budget.Value,goal=(int)target.Value,sec=(int)seconds.Value;
            try{
                var a=await Task.Run(()=>Coal.Estimate(Simulation.Run(t,27405,CancellationToken.None),coins,price,goal));
                if(!IsDisposed)report.Text=string.Format("{0}   ·   {1:N0} угольков   ·   {2}\nВ среднем   {3:F2} карточки   /   {4:F2} кейса   /   {5:F2} уголька за карточку\n\nЦель   {6} карточек     ·     шанс достичь цели   {7:P2}\nСредний расход   {8:N1}     ·     запас для шанса 90%   {9:N0}\nВремя до цели без пауз   ≈ {10:F1} мин.",price==10?"Турбовик":"Снеговик",coins,t.Title,a[0],4*a[0],a[1],goal,a[3],a[2],a[4],a[2]*sec/price/60);
            }catch(Exception ex){if(!IsDisposed)report.Text=ex.Message;}finally{if(!IsDisposed)go.Enabled=true;}
        });
        L(calc,"Каждая карточка содержит четыре главные награды. Стоимость хода — 10 или 1 уголёк. Модель предполагает независимые равновероятные поля и следование подсказкам. Время зависит от указанного темпа игры.",0,351,707,76);
    }
    void BuildSettings(){
        L(settings,"Окно помощника",0,2,220,24).ForeColor=mint;
        L(settings,"Режим",0,37,105,25);
        Pick(settings,107,33,172,new object[]{"Обычный","Компактный","Минимальный"},opt.View).SelectedIndexChanged+=(o,e)=>opt.View=((ComboBox)o).SelectedIndex;
        L(settings,"Тема",0,72,103,24);
        Pick(settings,107,68,172,new object[]{"Полярная","Графит","Сирень"},opt.Theme).SelectedIndexChanged+=(o,e)=>opt.Theme=((ComboBox)o).SelectedIndex;
        L(settings,"Масштаб %",0,108,103,23);
        var scale=Num(settings,107,103,78,75,150,opt.Scale);scale.Increment=5;scale.ValueChanged+=delegate{opt.Scale=(int)scale.Value;};
        B(settings,"Акцент",193,99,86,()=>{using(var d=new ColorDialog()){if(d.ShowDialog(this)==DialogResult.OK){
            if(d.Color.GetBrightness()<.45f)throw new Exception("Выбери более светлый оттенок.");
            opt.Accent=d.Color.ToArgb();}}});
        L(settings,"Видимость %",0,144,108,23);
        var opacity=Num(settings,107,140,78,30,100,opt.Opacity);opacity.Increment=5;opacity.ValueChanged+=delegate{opt.Opacity=(int)opacity.Value;};
        B(settings,"По теме",193,139,86,()=>opt.Accent=0);
        Toggle(settings,"Поверх окон",0,181,145,opt.Top,v=>opt.Top=v);
        Toggle(settings,"В трей",156,181,118,opt.Tray,v=>opt.Tray=v);
        Toggle(settings,"Карта вероятностей",0,211,268,opt.Heat,v=>opt.Heat=v);
        Toggle(settings,"Анимация подсказки",0,241,267,opt.Smooth,v=>opt.Smooth=v);
        Toggle(settings,"Запоминать область поля",0,271,275,opt.Remember,v=>opt.Remember=v);
        var monitors=new[]{"Все мониторы"}.Concat(Screen.AllScreens.OrderByDescending(s=>s.Primary).Select(s=>s.DeviceName+"   "+s.Bounds.Width+" × "+s.Bounds.Height)).ToArray();
        Pick(settings,0,310,276,monitors,opt.Monitor).SelectedIndexChanged+=(o,e)=>opt.Monitor=((ComboBox)o).SelectedIndex;
        Pick(settings,0,348,276,new object[]{"Строгое распознавание","Обычное распознавание","Мягкое распознавание"},opt.Sensitivity).SelectedIndexChanged+=(o,e)=>opt.Sensitivity=((ComboBox)o).SelectedIndex;
        L(settings,"Клавиши",310,2,165,25).ForeColor=mint;
        string[] actions={"Скрыть / вернуть","Размер окна","Пауза","Найти поле","Тактика","Мой центр"};
        var boxes=new ComboBox[6];
        for(int i=0;i<6;i++){
            int k=i;L(settings,actions[k],310,37+38*i,131,28);
            boxes[k]=Pick(settings,446,34+38*i,78,new[]{"Выкл."}.Concat(Enumerable.Range(1,12).Select(v=>"F"+v)).ToArray(),opt.Keys[k]);
            boxes[k].SelectedIndexChanged+=delegate{
                int key=boxes[k].SelectedIndex;
                int old=Array.IndexOf(opt.Keys,key);
                if(key!=0&&old>=0&&old!=k)boxes[old].SelectedIndex=0;
                opt.Keys[k]=key;
            };
        }
        L(settings,"Звуки",546,2,150,25).ForeColor=mint;
        string[] sounds={"Кейс 100%","Финал","Рекорд","Поле потеряно","Ошибка рамки"};
        for(int i=0;i<5;i++){int k=i;Toggle(settings,sounds[i],545,33+i*38,171,opt.Sounds[i],v=>opt.Sounds[k]=v);}
        Toggle(settings,"Автопауза вне игры",310,271,380,opt.AutoPause,v=>opt.AutoPause=v);
        Toggle(settings,"Топ-3 в панели вместо клеток",310,304,390,opt.PanelHints,v=>{opt.PanelHints=v;if(v)opt.Expanded=true;});
        B(settings,"Мастер",310,344,120,()=>{opt.Guided=false;Close();});
        B(settings,BackupError==""?"Резервные копии":"Ошибка копии",440,344,265,ManageCopies);
        L(settings,"Snowman Helper 2.2   ·   Discord d1fort     /     Настройки применяются при закрытии центра.",0,393,715,30).ForeColor=mint;
    }
    void BuildAnalysis(){
        days=Pick(analysis,0,0,148,new object[]{"Всё время","Сегодня","7 дней","30 дней"},0);
        var summary=L(analysis,"",0,45,710,48);
        var chart=Add(analysis,new Panel(),0,102,709,269);chart.BackColor=panel;
        chart.Paint+=(o,e)=>DrawAnalytics(e.Graphics);
        Action refresh=()=>{
            int span=new[]{0,1,7,30}[days.SelectedIndex];
            sample=journal.Items.Where(r=>r.Complete&&(span==0||r.Time.Date>=DateTime.Today.AddDays(1-span))).OrderBy(r=>r.Time).ToArray();
            summary.Text=Describe(sample);chart.Invalidate();
        };
        updateSample=refresh;days.SelectedIndexChanged+=delegate{refresh();};refresh();
        B(analysis,"Отчёт и рекорды",155,0,176,Report);
        B(analysis,"CSV",338,0,107,()=>ExportStats(sample));
        B(analysis,"Архивировать и сбросить",453,0,256,()=>{
            if(journal.Items.Count==0||MessageBox.Show(this,"Перенести все записи и сессии Турбовика в архив и начать новый журнал? Архив останется на компьютере.","Сброс",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            journal.Archive();rounds.Items.Clear();info.Text="Журнал пуст";confirm.Enabled=review.Enabled=false;
            foreach(var c in grid)c.Text="";refresh();
        });
        L(analysis,"Ожидаемая частота — 13,33%. Прошлые поля не предсказывают новые. Время — сумма интервалов до двух минут между ходами с версии 2.0.",0,380,710,48);
    }
    static int Mask(Round r){
        int m=0;for(int i=0;i<30;i++)if(r.Last[i]>=3)m|=1<<i;return m;
    }
    internal void TestViews(){
        ShowInTaskbar=false;Opacity=0;Show();
        
        ShowReport(true);BuildSession();foreach(var p in new[]{analysis,calc,settings,session}){
            Highlight(p==analysis?3:p==calc?4:p==settings?5:6);p.BringToFront();p.Update();
            using(var pic=new Bitmap(ClientSize.Width,ClientSize.Height)){
                using(var g=Graphics.FromImage(pic)){
                    g.Clear(bg);
                    foreach(Control c in Controls.Cast<Control>().Where(c=>c is Button).Concat(p.Controls.Cast<Control>())){
                        using(var b=new Bitmap(c.Width,c.Height)){
                            c.DrawToBitmap(b,c.ClientRectangle);
                            if(c is ComboBox)using(var cg=Graphics.FromImage(b)){
                                var box=(ComboBox)c;Editor.DrawChoice(box,cg,new Rectangle(0,0,c.Width-18,c.Height),box.SelectedIndex,false);
                            }
                            g.DrawImageUnscaled(b,c.Left+(c.Parent==p?p.Left:0),c.Top+(c.Parent==p?p.Top:0));
                        }
                    }
                }
                pic.Save((p==analysis?"analytics":p==calc?"calc":p==session?"sessions":"settings")+"-test.png",System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
    internal static string Describe(Round[] a){
        if(a.Length==0)return "За этот период нет завершённых карточек Турбовика.";
        double tracked=0;
        foreach(var round in a)for(int i=1;i<round.Steps.Count;i++){
            double d=(round.Steps[i].Seen-round.Steps[i-1].Seen).TotalSeconds;
            if(d>0&&d<=120)tracked+=d;
        }
        int[] masks=a.Select(Mask).ToArray();
        int near=masks.Count(m=>Enumerable.Range(0,30).Any(i=>(m&(1<<i))!=0&&(m&Solver.Around[i])!=0));
        int corner=masks.Count(m=>(m&((1<<0)|(1<<5)|(1<<24)|(1<<29)))!=0);
        return string.Format("Карточек   {0}     ·     угольков   {1:N0}     ·     среднее   {2:F2}     ·     рекорд   {3} ход.    ·    {7:F1} мин.\nС соседними кейсами   {4:P1}    ·    с кейсом в углу   {5:P1}    ·    повторных полей   {6}",a.Length,a.Sum(r=>10*r.Moves),a.Average(r=>10*r.Moves),a.Min(r=>r.Moves),near/(double)a.Length,corner/(double)a.Length,masks.Length-masks.Distinct().Count(),tracked/60);
    }
    void DrawAnalytics(Graphics g){
        Helper.LabelAt(g,"Кейсы по клеткам",12,6,280,28,15,mint,true);
        Helper.LabelAt(g,"Средний расход  ·  до 30 карт",362,6,337,28,15,mint,true);
        var a=sample;if(a.Length==0)return;
        for(int i=0;i<30;i++){
            double p=a.Count(r=>r.Last[i]>=3)/(double)a.Length;
            int x=10+i%6*56,y=42+i/6*44;
            using(var b=new SolidBrush(Color.FromArgb(28,(int)(54+90*Math.Min(1,p*4)),104)))g.FillRectangle(b,x,y,52,40);
            Helper.LabelAt(g,Solver.Name(i),x,y,52,18,11,Color.White,false,true);
            Helper.LabelAt(g,p.ToString("P0"),x,y+17,52,21,13,Color.White,true,true);
        }
        var series=a.Skip(Math.Max(0,a.Length-30)).ToArray();
        for(int i=0;i<series.Length;i++){
            int h=series[i].Moves*5;
            using(var b=new SolidBrush(series[i].Moves<=a.Average(x=>x.Moves)?mint:Color.SandyBrown))
                g.FillRectangle(b,365+11*i,224-h,8,h);
        }
        var points=series.Select((r,i)=>new PointF(369+11*i,(float)(224-5*series.Take(i+1).Average(y=>y.Moves)))).ToArray();
        if(points.Length>1)using(var pen=new Pen(Color.White,2))g.DrawLines(pen,points);
        Helper.LabelAt(g,"Белая линия — среднее с начала графика",364,230,335,25,13,Color.White);
    }
    static string Quoted(string text){return "\""+(" "+text).Replace("\"","\"\"").Replace("\n"," ").Replace("\r"," ")+"\"";}
    void ExportStats(Round[] source){
        if(source.Length==0)throw new Exception("Пока нет результатов.");
        using(var f=new SaveFileDialog{FileName="Turbo-"+DateTime.Today.ToString("yyyy-MM-dd")+".csv",Filter="CSV|*.csv"}){
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            using(var w=new StreamWriter(f.FileName,false,new UTF8Encoding(true))){
                w.WriteLine("Дата;Тактика;Ходы;Угольки;Кейсы;Ходы по кадрам");
                foreach(var r in source)w.WriteLine("{0:yyyy-MM-dd HH:mm:ss};{1};{2};{3};{4};{5}",r.Time,Quoted(r.Strategy),r.Moves,10*r.Moves,
                    Quoted(string.Join(" ",Enumerable.Range(0,30).Where(i=>r.Last[i]>=3).Select(Solver.Name))),
                    Quoted(string.Join(" ",r.Steps.Select(fx=>fx.Move<0?"?":Solver.Name(fx.Move)))));
            }
        }
    }
    void Alternatives(){
        var r=Selected;if(r==null||!r.Complete||r.Last.Count(x=>x>=3)!=4)throw new Exception("Выбери завершённую карточку.");
        int m=Mask(r);
        using(var f=new Form{Text="Та же раскладка  /  Турбовик",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(468,385),BackColor=bg,ForeColor=ForeColor,Font=Font}){
            L(f,"Фактически   "+r.Moves+" ходов   ·   "+(10*r.Moves)+" угольков",18,15,430,36).ForeColor=mint;
            var box=Add(f,new ListBox(),18,61,432,303);
            foreach(var pair in library.All().Select(t=>new{t.Title,Moves=Coal.Replay(m,t)}).OrderBy(x=>x.Moves))
                box.Items.Add(pair.Title+"    ·    "+pair.Moves+" ход.    ·    "+10*pair.Moves+" уг.");
            f.ShowDialog(this);
        }
    }
}
