using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.0.0.0")]
sealed partial class Helper:Form {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,int a,int b);
    [STAThread] static void Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        if(args.Length>0 && args[0]=="--test"){Tests.Run(args);return;}
        Application.Run(new Helper());
    }
    Library lib;
    Journal journal;
    int mode,pendingMode;
    Rectangle manual;
    string note="";
    Tactic active;
    readonly Timer timer=new Timer();
    Color ink=C("F1F6FF"), soft=C("ADBED4"), mint=C("60E1CA"), amber=C("FFBA62"), panel=C("1B2B42");
    static Color C(string s){return ColorTranslator.FromHtml("#"+s);}
    int[] board,pending;
    Solver result;
    bool paused,busy,hot;
    int generation;
    Rectangle region;
    string status="Открой лотерею";
    readonly string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SnowmanHelper","window.txt");
    internal Helper(){
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        Text="Snowman Helper";
        ClientSize=new Size(326,558);
        try{lib=Library.Load();}catch(Exception ex){MessageBox.Show("Ошибка тактик. "+ex.Message);lib=new Library();}
        active=lib.Current();
        StartPosition=FormStartPosition.Manual;
        TopMost=true;DoubleBuffered=true;BackColor=C("101A2B");
        var a=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(a.Right-Width-20,a.Top+(a.Height-Height)/2);
        try{
            var v=File.ReadAllLines(config);
            var r=new Rectangle(int.Parse(v[0]),int.Parse(v[1]),Width,Height);
            if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(r)))Location=r.Location;
        }catch{}
        Shown+=delegate{
            journal=new Journal(Path.Combine(Path.GetDirectoryName(config),"Turbo"));
            Setup();
            timer.Interval=320;timer.Tick+=Scan;timer.Start();Invalidate();
        };
        FormClosed+=delegate{timer.Stop();FreeKeys();pulse.Dispose();if(tray!=null)tray.Dispose();};
    }
    protected override void WndProc(ref Message msg){
        if(msg.Msg==0x312)KeyAction(msg.WParam.ToInt32()-1);
        base.WndProc(ref msg);
    }
    void Clear(string text){
        status=text;result=null;board=null;Invalidate();
    }
    void Pause(){
        paused=!paused;generation++;pending=null;region=Rectangle.Empty;
        Clear(paused?"Сканирование выключено":"Ищу поле");
    }
    int[] ReadScreen(Rectangle r,out Rectangle found,bool search,out int detected){
        detected=0;
        found=Rectangle.Empty;
        using(var bmp=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(r.Location,Point.Empty,r.Size,CopyPixelOperation.SourceCopy);
            var vision=new Vision(bmp){Sensitivity=opt.Sensitivity};
            var box=search?vision.Find():new Rectangle(Point.Empty,r.Size);
            if(box.IsEmpty)return null;
            var data=vision.Read(box);detected=vision.Mode;
            if(data!=null){box.Offset(r.Location);found=box;}
            return data;
        }
    }
    async void Scan(object sender,EventArgs e){
        if(busy||paused)return;
        busy=true;
        int version=generation;
        Rectangle last=region,next=Rectangle.Empty;int detected=0;
        Rectangle selected=manual;
        var monitor=Screen.FromRectangle(selected).Bounds;
        var screens=Screen.AllScreens.OrderByDescending(s=>s.Primary).Select(s=>s.Bounds).ToArray();
        try{
            if(opt.Monitor>0&&opt.Monitor<=screens.Length)screens=new[]{screens[opt.Monitor-1]};
            int[] data=await Task.Run(delegate(){
                if(!last.IsEmpty)return ReadScreen(last,out next,false,out detected);
                if(!selected.IsEmpty){
                    var padded=Rectangle.Intersect(Rectangle.Inflate(selected,22,22),monitor);
                    var located=ReadScreen(padded,out next,true,out detected);
                    return located??ReadScreen(selected,out next,false,out detected);
                }
                foreach(var screen in screens){
                    var cells=ReadScreen(screen,out next,true,out detected);
                    if(cells!=null)return cells;
                }
                return (int[])null;
            });
            if(IsDisposed||version!=generation)return;
            region=next;
            timer.Interval=data==null?750:165;
            if(data==null){if(board!=null)Signal(3);stable=0;pending=null;Clear(manual.IsEmpty?"Ищу поле  ·  проверь видимость":"Проверь выделение");return;}
            if(Visible&&WindowState!=FormWindowState.Minimized&&next.IntersectsWith(Bounds)){pending=null;Clear("Передвинь окно в сторону");return;}
            if(pending==null||pendingMode!=detected||!pending.SequenceEqual(data)){
                stable=1;pendingMode=detected;pending=data;Clear("Проверяю поле…");return;
            }
            stable=Math.Min(99,stable+1);
            if(opt.Sensitivity==0&&stable<3)return;
            if(raw!=null&&mode!=detected&&detected!=0)ResetFix();
            data=Correct(data);
            if(board==null||mode!=detected||!board.SequenceEqual(data)){
                mode=detected;ShowBoard(data);
                if(result.Total>0&&!corrections.Any(v=>v>=0)){
                    int hint=-1;
                    if(journal.Current!=null&&!journal.Current.Complete&&!journal.Current.Estimated)
                        hint=new Solver(journal.Current.Last,active).Best;
                    else if(data.Count(x=>x!=0)==1)hint=new Solver(new int[30],active).Best;
                    journal.Observe(data,mode,active,hint);
                }
                note=journal.Error!=""?journal.Error:mode==2?"Турбовик":mode==1?"Снеговик":"Режим неясен";
                if(journal.Current!=null&&journal.Current.Estimated&&!journal.Current.Complete)note="Проверь итог";
                if(corrections.Any(v=>v>=0))note="Ручная правка";
                Feedback();
                if(result.Total==0)note="Проверь поле";
                Invalidate();
            }
        }catch(Exception){
            region=Rectangle.Empty;pending=null;
            if(!paused&&!IsDisposed)Clear("Экран недоступен");
        }finally{busy=false;}
    }
    internal void ShowBoard(int[] data){
        board=data;result=new Solver(data,active);
        status=result.Found==4?"Карточка закрыта":result.Total==0?"Рамки не сходятся": "Поле найдено";
        Invalidate();
    }
    void SelectPlan(Tactic t){
        active=t;lib.Active=t.Title;
        try{lib.Save();}catch(Exception ex){MessageBox.Show(this,ex.Message);}
        if(board!=null)ShowBoard(board);else Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e){
        e=new MouseEventArgs(e.Button,e.Clicks,e.X*100/opt.Scale,e.Y*100/opt.Scale,e.Delta);
        if(e.Button==MouseButtons.Right){
            if(opt.View==0&&e.X>=35&&e.X<311&&e.Y>=151&&e.Y<361)Fix((e.Y-151)/42*6+(e.X-35)/46);
            else QuickMenu();return;
        }
        if(e.Button!=MouseButtons.Left)return;
        if(e.Y<48&&e.X>=210&&e.X<248){ChangeView((opt.View+1)%3);return;}
        
        if(opt.View!=0&&e.Y>=48){
            if(e.Y>=134){if(e.X<160)CenterPanel();else Pause();}else ChangeView(0);
            return;
        }
        if(e.Y>=501&&e.Y<546){
            if(e.X<202){CenterPanel();return;}
            generation++;timer.Stop();
            try{
                {
                    var screen=Screen.FromPoint(Cursor.Position);
                    Hide();
                    try{using(var selector=new Selector(screen.Bounds)){
                        if(selector.ShowDialog()==DialogResult.OK){manual=selector.Box;ResetFix();SavePrefs();}
                    }}finally{Show();}
                }
            }finally{region=Rectangle.Empty;pending=null;note="";Clear(paused?"Пауза":"Ищу поле");timer.Start();}
            return;
        }
        if(e.Y<48){
            if(e.X>284){Close();return;}
            if(e.X>247){WindowState=FormWindowState.Minimized;return;}
            ReleaseCapture();SendMessage(Handle,0xA1,2,0);
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(config));
                File.WriteAllLines(config,new[]{Left.ToString(),Top.ToString()});
            }catch{}
        }else if(e.Y>=404&&e.Y<445){
            if(e.X<207){
                var menu=new ContextMenuStrip{Font=new Font("Segoe UI",10),BackColor=panel,ForeColor=ink};
                foreach(var t in lib.All().OrderByDescending(x=>x.Favorite).ThenBy(x=>x.Folder)){
                    var choice=t;
                    var item=new ToolStripMenuItem(t.ToString().Replace("&","&&")){Checked=t.Title==active.Title};
                    item.Click+=delegate{SelectPlan(choice);};menu.Items.Add(item);
                }
                menu.Closed+=delegate{BeginInvoke((Action)(()=>menu.Dispose()));};
                menu.Show(this,new Point(15,444*opt.Scale/100),ToolStripDropDownDirection.AboveRight);
            }else{
                generation++;timer.Stop();
                try{using(var editor=new Editor(lib))editor.ShowDialog(this);}
                finally{active=lib.Current();pending=null;Clear(paused?"Сканирование выключено":"Ищу поле");timer.Start();}
            }
        }else if(e.Y>=455&&e.Y<497){
            if(e.X<200)Pause();
            else ResetArea();
        }
    }
    static void Tile(Graphics g,Color col,int x,int y,int w,int h,int radius=8){
        using(var brush=new SolidBrush(col))using(var p=new GraphicsPath()){
            int d=radius*2;
            p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
            p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);
            p.CloseFigure();g.FillPath(brush,p);
        }
    }
    internal static void LabelAt(Graphics g,string s,int x,int y,int w,int h,int size,Color c,bool bold=false,bool center=false){
        using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,s,f,new Rectangle(x,y,w,h),c,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    protected override void OnPaint(PaintEventArgs e){
        if(opt.Scale==100){DrawMain(e.Graphics);return;}
        using(var bitmap=new Bitmap(326,BaseHeight())){
            using(var canvas=Graphics.FromImage(bitmap))DrawMain(canvas);
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(bitmap,ClientRectangle);
        }
    }
    void DrawMain(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using(var pen=new Pen(C("344862")))g.DrawRectangle(pen,0,0,325,BaseHeight()-1);
        if(opt.View!=0){Mini(g);return;}
        LabelAt(g,"↘",210,6,36,36,18,soft,true,true);
        Tile(g,paused?amber:result!=null&&result.Total>0?mint:soft,17,20,10,10,5);
        LabelAt(g,"Snowman Helper",36,5,208,38,18,ink,true);
        LabelAt(g,"−",248,4,36,38,20,soft,false,true);
        LabelAt(g,"×",284,4,36,38,21,soft,false,true);
        Tile(g,panel,15,50,296,70,11);
        int best=result==null?-1:result.Best;
        if(best>=0){
            LabelAt(g,Solver.Name(best),19,50,76,69,36,mint,true,true);
            LabelAt(g,result.Reason,100,57,204,27,15,ink,true);
            LabelAt(g,"Шанс кейса  "+result.Chance(best),100,84,206,25,14,soft);
        }else{
            LabelAt(g,paused?"Пауза":status,27,55,275,29,15,ink,true);
            LabelAt(g,paused?"Нажми «Продолжить»":result!=null&&result.Found==4?"Жду следующую карточку":"Покажи все 30 клеток целиком",27,83,275,25,13,soft);
        }
        for(int i=0;i<30;i++){
            int x=35+46*(i%6),y=151+42*(i/6);
            if(i<6)LabelAt(g,((char)('A'+i)).ToString(),x,124,42,26,13,soft,true,true);
            if(i%6==0)LabelAt(g,(1+i/6).ToString(),6,y,27,37,13,soft,true,true);
            int v=board==null?0:board[i];
            Color bg=panel,fg=ink;
            string t="·";
            if(v!=0){
                t=v>=3?"К":"✓";fg=v>=3?amber:soft;bg=v>=3?C("493526"):C("1B2637");
                if(v%2==0){Tile(g,amber,x,y,42,37);Tile(g,bg,x+2,y+2,38,33,6);}
                else Tile(g,bg,x,y,42,37);
            }else{
                if(best>=0){
                    t=result.Chance(i);
                    if(result.Hits[i]==0){fg=C("899AB2");t="–";}
                    if(result.Total==27405 && i!=best){t="·";fg=soft;}
                    if(opt.Heat&&result.Hits[i]>0){
                        double chance=(double)result.Hits[i]/result.Total;
                        bg=C(chance>=.65?"933D50":chance>=.35?"8B522B":chance>=.2?"216259":"254D7C");fg=ink;
                        t=result.Chance(i);
                    }
                    if(i==best){bg=ControlPaint.Light(mint,glow*.08f);fg=BackColor;}
                    else if(result.Hits[i]==result.Total)fg=mint;
                }
                Tile(g,bg,x,y,42,37);
            }
            LabelAt(g,t,x,y,42,37,v!=0?16:13,fg,true,true);
        }
        LabelAt(g,"Кейсы   "+(result==null?"–":result.Found.ToString())+" / 4",16,364,119,32,14,amber,true);
        LabelAt(g,board==null?"Открыто   – / 30":"Открыто   "+board.Count(x=>x!=0)+" / 30",165,364,145,32,14,soft,false,true);
        Tile(g,panel,15,404,188,39);
        LabelAt(g,active.Title.Length>18?active.Title.Substring(0,17)+"…":active.Title,24,404,153,39,13,ink,true);
        LabelAt(g,"▼",178,404,19,39,11,mint,true,true);
        Tile(g,panel,210,404,101,39);
        LabelAt(g,"Тактики",210,404,101,39,14,mint,true,true);
        Tile(g,paused?mint:C("27435D"),15,455,180,40);
        Tile(g,panel,202,455,109,40);
        LabelAt(g,(paused?"Продолжить":"Пауза")+(hot?"   F"+opt.Keys[2]:""),15,455,180,40,14,paused?BackColor:ink,true,true);
        LabelAt(g,"Найти поле",202,455,109,40,14,ink,true,true);
        Tile(g,panel,15,505,180,38);
        LabelAt(g,board==null||note==""?"Мой центр":"Центр · "+note,15,505,180,38,13,mint,true,true);
        Tile(g,panel,202,505,109,38);
        LabelAt(g,manual.IsEmpty?"Выделить":"Область",202,505,109,38,14,ink,true,true);
    }
}








