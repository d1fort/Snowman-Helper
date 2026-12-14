using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;

sealed partial class Editor {
    readonly Stack<Tactic> undo=new Stack<Tactic>();
    bool moved;
    Point origin;
    void Remember(){undo.Push(draft.Copy());}
    void Undo(){
        if(undo.Count==0)return;
        int p=phase.SelectedIndex;draft=undo.Pop();Stages(Math.Min(p,draft.Stages.Count-1));
    }
    internal static void Transform(Tactic t,Func<int,int> map){
        foreach(var stage in t.Stages)for(int i=0;i<stage.Count;i++)stage[i]=map(stage[i]);
    }
    void Rotate(Func<int,int> map){Remember();Transform(draft,map);PaintGrid();}
    void HookDrag(Button c,int n){
        c.MouseDown+=(s,e)=>{origin=e.Location;moved=false;};
        c.MouseMove+=(s,e)=>{
            if(e.Button!=MouseButtons.Left||moved||!draft.Stages.Any(x=>x.Contains(n))||
                (Math.Abs(e.X-origin.X)<6&&Math.Abs(e.Y-origin.Y)<6))return;
            moved=true;c.DoDragDrop("cell:"+n,DragDropEffects.Move);
        };
        c.AllowDrop=true;
        c.DragEnter+=(s,e)=>{if(moved&&e.Data.GetDataPresent(DataFormats.Text))e.Effect=DragDropEffects.Move;};
        c.DragDrop+=(s,e)=>{
            int a;var value=e.Data.GetData(DataFormats.Text) as string;
            if(moved&&value!=null&&value.StartsWith("cell:")&&int.TryParse(value.Substring(5),out a)&&a>=0&&a<30&&a!=n)
                Rotate(i=>i==n?a:i==a?n:i);
        };
    }
    internal static string Pack(Tactic t){
        t.Validate();
        using(var m=new MemoryStream()){
            using(var zip=new DeflateStream(m,CompressionMode.Compress,true)){
                var b=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(t));zip.Write(b,0,b.Length);
            }
            return "SH2-"+Convert.ToBase64String(m.ToArray());
        }
    }
    internal static Tactic Unpack(string code){
        if(code==null||code.Length>8192||!code.StartsWith("SH2-"))throw new Exception("Нужен код SH2.");
        using(var m=new MemoryStream(Convert.FromBase64String(code.Substring(4))))
        using(var zip=new DeflateStream(m,CompressionMode.Decompress))
        using(var data=new MemoryStream()){
            byte[] buffer=new byte[1024];int n;
            while((n=zip.Read(buffer,0,buffer.Length))>0){
                if(data.Length+n>16384)throw new Exception("Код слишком длинный.");
                data.Write(buffer,0,n);
            }
            var t=new JavaScriptSerializer().Deserialize<Tactic>(Encoding.UTF8.GetString(data.ToArray()));
            t.Validate();return t;
        }
    }
    void BuildStudio(){
        ActionAt("Отмена",18,557,84,Undo);
        ActionAt("Зеркало",108,557,88,()=>Rotate(i=>i/6*6+5-i%6));
        ActionAt("180°",202,557,63,()=>Rotate(i=>29-i));
        ActionAt("Условия и описание",271,557,176,Details);
        ActionAt("Код схемы",453,557,110,()=>{
            Clipboard.SetText(Pack(ReadDraft()));report.Text="Код SH2 скопирован. В нём есть название, автор и описание схемы.";
        });
        ActionAt("Из буфера",569,557,109,()=>{
            var t=Unpack(Clipboard.GetText().Trim());
            if(lib.All().Any(x=>Same(x.Title,t.Title)))t.Title=Unique(t.Title);
            LoadDraft(t,null);
        });
        KeyPreview=true;
        KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.Z&&!title.Focused){Undo();e.SuppressKeyPress=true;}};
    }
    void Details(){
        using(var f=new Form{ClientSize=new Size(520,516),StartPosition=FormStartPosition.CenterParent,Text="Правила и описание",BackColor=BackColor,ForeColor=ForeColor,Font=Font,MaximizeBox=false,MinimizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
            Func<Control,string,int,int,int,Control> put=(c,text,x,y,w)=>{
                c.SetBounds(x,y,w,27);c.Text=text;c.ForeColor=ForeColor;c.BackColor=c is Label||c is CheckBox?BackColor:panel;f.Controls.Add(c);return c;};
            put(new Label(),"Папка",18,16,223);put(new Label(),"Автор",270,16,230);
            var folder=(TextBox)put(new TextBox{MaxLength=25},draft.Folder,18,42,224);
            var author=(TextBox)put(new TextBox{MaxLength=32},draft.Author,270,42,231);
            put(new Label(),"Описание",18,82,150);
            var favorite=(CheckBox)put(new CheckBox{Checked=draft.Favorite},"В избранное",270,78,200);
            var notes=(TextBox)put(new TextBox{Multiline=true,MaxLength=240},draft.Notes,18,108,483);notes.Height=58;
            Func<string,int,int,int,NumericUpDown> number=(name,y,max,value)=>{
                put(new Label(),name,18,y,366);
                var c=(NumericUpDown)put(new NumericUpDown(),"",400,y-3,100);c.Maximum=max;c.Value=value;return c;};
            var threshold=number("Взять ход с шансом от %   (0 — выкл.)",186,100,draft.Threshold);
            var cases=number("Перейти после N кейсов   (0 — выкл.)",223,3,draft.JumpCases);
            var stage=number("К этапу   (0 — сразу к алгоритму)",260,30,draft.JumpStage);
            var weight=number("Вес информации, %   (0 — стандартный)",297,150,draft.Weight);
            var deep=(CheckBox)put(new CheckBox{Checked=draft.Deep},"Просчитывать концовку до 9 вариантов (новые схемы — до 18)",18,327,475);
            var explain=put(new Label(),"Сначала проверяются флажки гарантии и рамки, затем порог и этапы. Режим «По вероятности» отключает вес и расчёт концовки.",18,365,480);explain.Height=51;
            var kind=(ComboBox)put(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},"",18,421,483);
            kind.Items.AddRange(new object[]{"Стандартный расчёт с весом информации","Экономная · ценность информации","Агрессивная · шанс кейса","Сбалансированная · учёт худшего исхода","Умная 3.0 · два хода вперёд","Адаптивная · смена алгоритма"});kind.SelectedIndex=draft.Policy;
            var ok=(Button)put(new Button{DialogResult=DialogResult.OK,FlatStyle=FlatStyle.Flat},"Применить к черновику",18,466,483);ok.Height=34;ok.ForeColor=mint;
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            if(cases.Value>0&&stage.Value>draft.Stages.Count)throw new Exception("Сначала создай нужный этап.");
            Remember();draft.Policy=kind.SelectedIndex;draft.Folder=folder.Text.Trim();draft.Author=author.Text.Trim();draft.Notes=notes.Text;
            draft.Favorite=favorite.Checked;draft.Threshold=(int)threshold.Value;draft.JumpCases=(int)cases.Value;
            draft.JumpStage=(int)stage.Value;draft.Weight=(int)weight.Value;draft.Deep=deep.Checked;
            report.Text="Правила применены к черновику. Нажми «Сохранить и выбрать», чтобы оставить изменения.";
        }
    }
}
