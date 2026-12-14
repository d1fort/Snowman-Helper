using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

sealed partial class Editor:Form {
    readonly Library lib;
    readonly ComboBox list=new ComboBox(),phase=new ComboBox(),count=new ComboBox();
    readonly TextBox title=new TextBox();
    readonly Button[] cells=new Button[30];
    readonly CheckBox immediate=new CheckBox(),sure=new CheckBox(),skip=new CheckBox(),prob=new CheckBox();
    readonly Label cover=new Label(),report=new Label();
    readonly Color mint=Color.FromArgb(96,225,202),panel=Color.FromArgb(30,48,73),amber=Color.FromArgb(255,186,98);
    Tactic draft,original;
    bool loading;
    CancellationTokenSource running;
    Button simulate,compare,save,remove;
    T Put<T>(T c,int x,int y,int w,int h,string text="") where T:Control {
        c.SetBounds(x,y,w,h);c.Text=text;c.ForeColor=ForeColor;
        c.BackColor=c is Label||c is CheckBox?BackColor:panel;
        Controls.Add(c);return c;
    }
    Button ActionAt(string text,int x,int y,int w,Action action){
        var c=Put(new Button(),x,y,w,32,text);
        c.FlatStyle=FlatStyle.Flat;c.FlatAppearance.BorderSize=0;c.Cursor=Cursors.Hand;
        c.Click+=delegate{Safe(action);};return c;
    }
    void Safe(Action a){try{a();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Snowman Helper");}}
    void Combo(ComboBox c,int x,int y,int w){
        Put(c,x,y,w,30);c.DropDownStyle=ComboBoxStyle.DropDownList;c.FlatStyle=FlatStyle.Flat;
        c.DrawMode=DrawMode.OwnerDrawFixed;c.ItemHeight=22;
        c.DrawItem+=(o,e)=>DrawChoice(c,e.Graphics,e.Bounds,e.Index,(e.State&DrawItemState.Selected)!=0);
    }
    internal static void DrawChoice(ComboBox c,Graphics g,Rectangle rect,int index,bool selected){
        using(var brush=new SolidBrush(selected?Color.FromArgb(42,74,102):c.BackColor))g.FillRectangle(brush,rect);
        if(index>=0&&index<c.Items.Count)
            TextRenderer.DrawText(g,c.Items[index].ToString(),c.Font,rect,c.ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
    internal Editor(Library library){
        lib=library;Text="Snowman Helper   /   Тактики";
        AutoScaleMode=AutoScaleMode.None;Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(16,26,43);ForeColor=Color.AliceBlue;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(696,612);BuildStudio();
        Combo(list,18,18,294);
        ActionAt("Новая",322,15,78,()=>LoadDraft(new Tactic{Title=Unique("Моя тактика")},null));
        ActionAt("Копия",406,15,79,()=>{var d=ReadDraft();d.Title=Unique(d.Title);LoadDraft(d,null);});
        ActionAt("Импорт",491,15,90,Import);
        ActionAt("Экспорт",587,15,91,Export);
        Put(title,18,62,294,30);title.MaxLength=24;title.BorderStyle=BorderStyle.FixedSingle;
        Combo(phase,18,102,166);
        ActionAt("+ Этап",190,99,78,()=>{
            if(draft.Stages.Count==30||draft.Stages.Last().Count==0)return;
            Remember();draft.Stages.Add(new List<int>());Stages(draft.Stages.Count-1);
        });
        ActionAt("−",274,99,38,()=>{
            int p=phase.SelectedIndex;
            if(draft.Stages[p].Count>0&&MessageBox.Show(this,"Убрать клетки этапа из черновика?","Этап",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            Remember();draft.Stages.RemoveAt(p);if(draft.Stages.Count==0)Remember();draft.Stages.Add(new List<int>());
            Stages(Math.Max(0,p-1));
        });
        for(int i=0;i<30;i++){
            int n=i,x=42+45*(i%6),y=162+42*(i/6);
            if(i<6)Put(new Label(),x,135,40,25,Solver.Name(i)[0].ToString()).TextAlign=ContentAlignment.MiddleCenter;
            if(i%6==0)Put(new Label(),15,y,22,37,(1+i/6).ToString()).TextAlign=ContentAlignment.MiddleCenter;
            var c=cells[i]=ActionAt("",x,y,40,()=>Edit(n,true));c.Height=37;
            HookDrag(c,n);c.MouseUp+=(o,e)=>{if(e.Button==MouseButtons.Right)Edit(n,false);};
        }
        Put(cover,18,383,304,28).ForeColor=mint;
        Put(new Label(),18,415,297,85,"ЛКМ — добавить, ПКМ — убрать.\nБирюзовый — текущий этап.\nЗолотой — другой этап.\nПеретащи ход для замены.");
        ActionAt("Очистить этап",18,508,143,()=>{Remember();draft.Stages[phase.SelectedIndex].Clear();PaintGrid();});
        remove=ActionAt("Удалить тактику",167,508,145,Delete);
        Put(new Label(),340,63,335,24,"Правила выбора хода").ForeColor=mint;
        Put(immediate,340,89,345,27,"Сразу искать кейс по оранжевой рамке");
        Put(sure,340,119,345,27,"Сначала брать гарантированные кейсы");
        Put(skip,340,149,345,27,"Пропускать ходы без новой информации");
        Put(prob,340,179,345,27,"После этапов выбирать по вероятности");
        Put(new Label(),340,212,340,49,"Сними первые три галочки для строгого порядка. Без последней работает умный выбор.");
        Put(new Label(),340,269,335,25,"Симулятор   /   число партий").ForeColor=mint;
        Combo(count,340,301,112);count.Items.AddRange(new object[]{300,1000,10000,"Все 27 405"});count.SelectedIndex=3;
        simulate=ActionAt("Проверить",460,298,101,Simulate);
        compare=ActionAt("Сравнить все",569,298,109,Compare);
        compare.BackColor=Color.FromArgb(39,67,93);compare.ForeColor=mint;
        Put(report,340,345,338,107,"«Проверить» — результат одной схемы.\n«Сравнить все» — рейтинг встроенных и своих тактик на одних и тех же полях.");
        Put(new Label(),340,457,335,43,"Встроенные схемы сохраняются как копии.\nПри смене схемы черновик сбрасывается.").ForeColor=amber;
        save=ActionAt("Сохранить и выбрать",340,508,338,Save);
        save.BackColor=mint;save.ForeColor=BackColor;
        list.SelectedIndexChanged+=delegate{if(!loading&&list.SelectedIndex>=0){
            var t=(Tactic)list.SelectedItem;LoadDraft(t.Copy(),t);
        }};
        phase.SelectedIndexChanged+=delegate{if(!loading)PaintGrid();};
        FormClosed+=delegate{if(running!=null)running.Cancel();};
        RefreshList();
    }
    string Unique(string name){
        var stem=name.Substring(0,Math.Min(19,name.Length));
        for(int i=1;;i++){string s=stem+" "+i;if(!lib.All().Any(t=>Same(t.Title,s)))return s;}
    }
    static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    void RefreshList(){
        loading=true;list.Items.Clear();list.Items.AddRange(lib.All().OrderByDescending(t=>t.Favorite).ThenBy(t=>t.Folder).ToArray());loading=false;
        list.SelectedIndex=Math.Max(0,list.Items.Cast<Tactic>().ToList().FindIndex(t=>t.Title==lib.Active));
    }
    void LoadDraft(Tactic d,Tactic source){
        if(source==null)list.SelectedIndex=-1;
        undo.Clear();draft=d;original=source;title.Text=d.Title;
        immediate.Checked=d.Immediate;sure.Checked=d.Sure;skip.Checked=d.Skip;prob.Checked=d.Probability;
        remove.Enabled=lib.Custom.Contains(source);Stages(0);
    }
    void Stages(int selected){
        loading=true;phase.Items.Clear();
        for(int i=1;i<=draft.Stages.Count;i++)phase.Items.Add("Этап "+i);
        phase.SelectedIndex=selected;loading=false;PaintGrid();
    }
    void Edit(int n,bool add){
        if(moved){moved=false;return;}
        Remember();if(add){
            if(!draft.Stages.Any(s=>s.Contains(n)))draft.Stages[phase.SelectedIndex].Add(n);
        }else draft.Stages[phase.SelectedIndex].Remove(n);
        PaintGrid();
    }
    void PaintGrid(){
        int covered=0,overlap=0;
        var seq=draft.Stages.SelectMany(s=>s).ToList();
        foreach(int i in seq){
            int mask=Solver.Around[i]|1<<i;overlap|=covered&mask;covered|=mask;
        }
        for(int i=0;i<30;i++){
            int k=seq.IndexOf(i);var c=cells[i];
            c.Text=k>=0?(k+1).ToString():(overlap&(1<<i))!=0?"×":"";
            c.ForeColor=k>=0?BackColor:amber;
            c.BackColor=k>=0?(draft.Stages[phase.SelectedIndex].Contains(i)?mint:amber):
                (covered&(1<<i))!=0?Color.FromArgb(44,77,113):panel;
        }
        cover.Text="Охват "+Bits(covered)+"/30     Пересечения "+Bits(overlap);
    }
    static int Bits(int m){int n=0;while(m!=0){m&=m-1;n++;}return n;}
    Tactic ReadDraft(bool allowUnnamed=false){
        var d=draft.Copy();d.Title=title.Text.Trim();d.Immediate=immediate.Checked;d.Sure=sure.Checked;
        d.Skip=skip.Checked;d.Probability=prob.Checked;
        d.Stages.RemoveAll(s=>s.Count==0);if(d.Stages.Count==0)d.Stages.Add(new List<int>());
        if(allowUnnamed&&d.Title.Length==0)d.Title="Без названия";
        d.Validate();return d;
    }
    void Save(){
        var d=ReadDraft();
        if(original!=null&&!lib.Custom.Contains(original)&&Same(d.Title,original.Title)){
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            if(json.Serialize(d)==json.Serialize(original)){lib.Active=d.Title;lib.Save();Close();return;}
            d.Title=Unique(d.Title);
        }
        if(lib.All().Any(t=>t!=original&&Same(t.Title,d.Title)))throw new Exception("Выбери другое название.");
        int idx=lib.Custom.IndexOf(original);
        if(idx<0)lib.Custom.Add(d);else lib.Custom[idx]=d;
        lib.Active=d.Title;lib.Save();Close();
    }
    void Delete(){
        if(MessageBox.Show(this,"Удалить «"+original.Title+"»?","Тактики",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        lib.Custom.Remove(original);if(original.Title==lib.Active)lib.Active=Library.Defaults()[0].Title;
        lib.Save();RefreshList();
    }
    void Import(){
        using(var f=new OpenFileDialog{Filter="Тактика (*.json)|*.json"}){
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            var d=Library.Read<Tactic>(f.FileName);d.Validate();
            if(lib.All().Any(t=>Same(t.Title,d.Title)))d.Title=Unique(d.Title);
            LoadDraft(d,null);
        }
    }
    void Export(){
        var d=ReadDraft();
        using(var f=new SaveFileDialog{Filter="Тактика (*.json)|*.json",FileName="Snowman-tactic.json"}){
            if(f.ShowDialog(this)==DialogResult.OK)Library.Write(f.FileName,d);
        }
    }
    int SampleSize(){return count.SelectedItem is int?(int)count.SelectedItem:Solver.Layouts.Count;}
    void Compare(){
        var plans=lib.All();
        var current=ReadDraft(true);
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        if(original==null||json.Serialize(original)!=json.Serialize(current)){
            current.Title="Черновик · "+current.Title;
            plans.Add(current);
        }
        using(var view=new Comparison(plans,SampleSize()))view.ShowDialog(this);
    }
    async void Simulate(){
        if(running!=null){running.Cancel();return;}
        try{
            var d=ReadDraft();int n=SampleSize();compare.Enabled=count.Enabled=false;
            running=new CancellationTokenSource();var token=running.Token;
            simulate.Text="Остановить";report.Text="Считаю "+n+" партий…";
            var first=new int[31];var hist=await Task.Run(()=>Simulation.Run(d,n,token,first));
            if(IsDisposed)return;
            double mean=hist.Select((v,i)=>v*i).Sum()/(double)n;
            report.Text=string.Format("{0}  ·  {1} партий\nСнеговик   {2:F2} угольков в среднем\nДиапазон   {3} – {4} ходов\nТурбовик   {5:F2} угольков в среднем",d.Title,n,mean,Array.FindIndex(hist,v=>v>0),Array.FindLastIndex(hist,v=>v>0),10*mean);
            using(var chart=new Distribution(d.Title,hist,first))chart.ShowDialog(this);
        }catch(OperationCanceledException){if(!IsDisposed)report.Text="Остановлено";}
        catch(Exception ex){if(!IsDisposed)report.Text=ex.Message;}
        finally{if(running!=null)running.Dispose();running=null;if(!IsDisposed){compare.Enabled=count.Enabled=true;simulate.Text="Проверить";}}
    }
}




