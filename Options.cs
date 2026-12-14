using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Media;
using System.Collections.Generic;

public sealed class Options {
    public int Opacity=100,Scale=100,View,Theme,Monitor,Sensitivity=1;
    public int X,Y,W,H,Accent;
    public bool Guided,AutoPause,PanelHints,Expanded;
    public bool Top=true,Tray=true,Heat,Remember=true,Smooth=true;
    public int[] Keys={6,7,8,9,10,11};
    public bool[] Sounds=new bool[5];
    internal static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SnowmanHelper","settings.json");
    internal static Options Load(){
        try{
            var o=Library.Read<Options>(FilePath);
            if(o.Scale>=75&&o.Scale<=150&&o.View>=0&&o.View<=2&&o.Theme>=0&&o.Theme<3&&o.Opacity>=30&&o.Opacity<=100&&o.Keys.Length==6&&o.Sounds.Length==5&&o.Keys.All(k=>k>=0&&k<=12))return o;
        }catch{}
        return new Options();
    }
    internal void Save(){Library.Write(FilePath,this);}
}
sealed partial class Helper {
    Options opt=new Options();
    NotifyIcon tray;
    bool[] registered=new bool[6];
    int[] corrections=Enumerable.Repeat(-1,30).ToArray();
    int[] raw,undoFix;
    int stable;
    string lastSignal="";
    Timer pulse=new Timer{Interval=40};
    int glow;
    void SavePrefs(){
        opt.X=manual.X;opt.Y=manual.Y;opt.W=manual.Width;opt.H=manual.Height;
        try{opt.Save();}catch{note="Нет записи";}
    }
    void Setup(){
        opt=Options.Load();
        var r=new Rectangle(opt.X,opt.Y,opt.W,opt.H);
        if(opt.Remember&&r.Width>=270&&r.Height>=220&&Screen.AllScreens.Any(s=>s.Bounds.Contains(r)))manual=r;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray=new NotifyIcon{Icon=Icon,Text="Snowman Helper",Visible=true};
        tray.DoubleClick+=delegate{Restore();};
        tray.ContextMenuStrip=new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Открыть",null,delegate{Restore();});
        tray.ContextMenuStrip.Items.Add("Пауза / продолжить",null,delegate{if(Enabled)Pause();});
        tray.ContextMenuStrip.Items.Add("Закрыть",null,delegate{if(Enabled)Close();});
        Resize+=delegate{if(opt.Tray&&WindowState==FormWindowState.Minimized)Hide();};
        pulse.Tick+=delegate{if(--glow<=0)pulse.Stop();Invalidate();};
        ApplyOptions();
    }
    void Restore(){if(!Enabled)return;Show();WindowState=FormWindowState.Normal;Activate();}
    void FreeKeys(){for(int i=0;i<6;i++)if(registered[i]){UnregisterHotKey(Handle,i+1);registered[i]=false;}}
    void ApplyOptions(){
        FreeKeys();
        for(int i=0;i<6;i++)if(opt.Keys[i]>0)registered[i]=RegisterHotKey(Handle,i+1,0x4000,(uint)((int)Keys.F1+opt.Keys[i]-1));
        hot=registered[2];
        TopMost=opt.Top;Opacity=opt.Opacity/100.0;
        BackColor=C(new[]{"0C1626","181A1D","201933"}[opt.Theme]);
        panel=C(new[]{"1A2B41","303438","382E52"}[opt.Theme]);
        mint=opt.Accent!=0?Color.FromArgb(opt.Accent):C(new[]{"60E1CA","FFD18F","CEB0FF"}[opt.Theme]);
        SetSize();
        string taken=string.Join(", ",Enumerable.Range(0,6).Where(i=>opt.Keys[i]>0&&!registered[i]).Select(i=>"F"+opt.Keys[i]));
        if(taken!="")tray.ShowBalloonTip(3000,"Клавиши заняты",taken,ToolTipIcon.Info);
    }
    int BaseHeight(){return opt.View==0?592+(opt.Expanded?(opt.PanelHints?150:110):0):opt.View==1?191:48;}
    int drawScale=100;
    void SetSize(){
        var area=Screen.FromControl(this).WorkingArea;
        drawScale=Math.Min(opt.Scale,area.Height*100/BaseHeight());
        ClientSize=new Size(326*drawScale/100,BaseHeight()*drawScale/100);
        Left=Math.Max(area.Left,Math.Min(Left,area.Right-Width));
        Top=Math.Max(area.Top,Math.Min(Top,area.Bottom-Height));Invalidate();
    }
    void ChangeView(int view){opt.View=view;SetSize();SavePrefs();}
    void KeyAction(int i){
        if(!Enabled||!timer.Enabled)return;
        if(i==0){if(Visible&&WindowState!=FormWindowState.Minimized)Hide();else Restore();}
        if(i==1)ChangeView((opt.View+1)%3);
        if(i==2)Pause();
        if(i==3)ResetArea();
        if(i==4){var plans=lib.All();SelectPlan(plans[(plans.FindIndex(p=>p.Title==active.Title)+1)%plans.Count]);}
        if(i==5){Restore();CenterPanel();}
    }
    void ResetArea(){
        manual=Rectangle.Empty;SavePrefs();paused=false;ForgetHint();generation++;pending=null;region=Rectangle.Empty;ResetFix();Clear("Ищу поле");
    }
    void CenterPanel(bool sessions=false){
        ForgetHint();generation++;timer.Stop();
        try{
            int monitor=opt.Monitor;
            using(var ui=new Dashboard(journal,lib,opt,balance)){if(sessions)ui.OpenSession();ui.ShowDialog(this);if(ui.Reload){restart=true;BeginInvoke((Action)Close);return;}}
            if(monitor!=opt.Monitor)manual=Rectangle.Empty;
            if(!opt.Guided)Guide();
            active=lib.Current();ApplyOptions();SavePrefs();
        }finally{pending=null;region=Rectangle.Empty;Clear(paused?"Пауза":"Ищу поле");if(!restart)timer.Start();}
    }
    void ResetFix(){raw=undoFix=null;for(int i=0;i<30;i++)corrections[i]=-1;}
    void Fix(int index){
        if(raw==null||board==null)return;
        var observed=(int[])raw.Clone();
        var menu=new ContextMenuStrip();
        string[] labels={"Как на экране","Закрыто","Предмет","Предмет + рамка","Кейс","Кейс + рамка"};
        for(int i=0;i<labels.Length;i++){
            int value=i-1;
            var item=(ToolStripMenuItem)menu.Items.Add(labels[i],null,delegate{
                if(raw==null||!raw.SequenceEqual(observed))return;ForgetHint();undoFix=(int[])corrections.Clone();corrections[index]=value;
                ShowBoard(Correct(raw));note=corrections.Any(v=>v>=0)?"Ручная правка":"";
            });
            item.Checked=corrections[index]==value;
        }
        if(undoFix!=null)menu.Items.Add("Отменить последнюю правку",null,delegate{
            if(raw==null||undoFix==null||!raw.SequenceEqual(observed))return;
            ForgetHint();corrections=undoFix;undoFix=null;ShowBoard(Correct(raw));
            note=corrections.Any(v=>v>=0)?"Ручная правка":"";
        });
        menu.Closed+=delegate{BeginInvoke((Action)(()=>menu.Dispose()));};
        menu.Show(Cursor.Position);
    }
    int[] Correct(int[] data){
        if(raw!=null&&raw.Where((v,i)=>v>0&&data[i]==0).Any())ResetFix();
        var b=(int[])data.Clone();
        for(int i=0;i<30;i++){
            if(raw!=null&&raw[i]!=data[i]){corrections[i]=-1;undoFix=null;}
            if(corrections[i]>=0)b[i]=corrections[i];
        }
        raw=(int[])data.Clone();return b;
    }
    void Signal(int id){if(opt.Sounds[id])new[]{SystemSounds.Asterisk,SystemSounds.Exclamation,SystemSounds.Question,SystemSounds.Beep,SystemSounds.Hand}[id].Play();}
    void Feedback(){
        string key=string.Join("",board);
        if(lastSignal==key)return;lastSignal=key;
        if(result.Total==0){Signal(4);return;}
        if(result.Found==4){
            Signal(1);
            var r=journal.Current;
            if(r!=null&&r.Complete&&!journal.Items.Any(x=>x!=r&&x.Complete&&x.Moves<=r.Moves))Signal(2);
        }else if(result.Best>=0&&result.Hits[result.Best]==result.Total)Signal(0);
        if(opt.Smooth){glow=5;pulse.Start();}
    }
    void QuickMenu(){
        var m=new ContextMenuStrip();
        m.Items.Add("Мой центр",null,delegate{CenterPanel();});
        m.Items.Add("Мастер настройки",null,delegate{timer.Stop();generation++;try{Guide();}finally{timer.Start();}});
        m.Items.Add("Сменить размер окна",null,delegate{ChangeView((opt.View+1)%3);});
        m.Items.Add("Карта вероятностей",null,delegate{opt.Heat=!opt.Heat;SavePrefs();Invalidate();});
        m.Items.Add("Пауза / продолжить",null,delegate{Pause();});
        m.Items.Add("Найти поле",null,delegate{ResetArea();});
        m.Items.Add("Распознавание",null,delegate{
            MessageBox.Show(this,"Поле   "+(region.IsEmpty?"не найдено":region.ToString())+"\nСовпавших кадров   "+stable+
                "\nРежим   "+(board==null?"—":mode==2?"Турбовик":mode==1?"Снеговик":"не определён")+"\nВариантов   "+(result==null?"—":result.Total.ToString())+
                "\nРучных правок   "+corrections.Count(v=>v>=0),"Состояние поля");});
        m.Items.Add("Сбросить исправления",null,delegate{ResetFix();pending=null;Clear("Проверяю поле");});
        m.Show(Cursor.Position);
    }
    void Mini(Graphics g){
        int best=result==null?-1:result.Best;
        LabelAt(g,best<0?(paused?"Пауза":status):Solver.Name(best)+"    "+result.Chance(best)+"    ·    "+result.Found+"/4",13,8,201,32,15,mint,true);
        LabelAt(g,"↗",213,6,31,35,19,ink,true,true);
        LabelAt(g,"−",248,4,36,38,20,soft,false,true);
        LabelAt(g,"×",284,4,36,38,21,soft,false,true);
        if(opt.View==1){
            Tile(g,panel,15,53,296,67);
            LabelAt(g,best<0?"Жду поле":result.Reason,28,56,272,29,15,ink,true);
            LabelAt(g,active.Title,28,85,265,26,14,soft);
            Tile(g,panel,15,134,140,41);Tile(g,panel,163,134,148,41);
            LabelAt(g,"Мой центр",15,134,140,41,14,mint,true,true);
            LabelAt(g,paused?"Продолжить":"Пауза",163,134,148,41,14,ink,true,true);
        }
    }
}
