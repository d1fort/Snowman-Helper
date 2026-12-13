using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.0.0")]
sealed class Helper:Form {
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
    Tactic active;
    readonly Timer timer=new Timer();
    readonly Color ink=C("F1F6FF"), soft=C("ADBED4"), mint=C("60E1CA"), amber=C("FFBA62"), panel=C("1B2B42");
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
        ClientSize=new Size(326,510);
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
            hot=RegisterHotKey(Handle,1,0x4000,(uint)Keys.F8);
            timer.Interval=320;timer.Tick+=Scan;timer.Start();Invalidate();
        };
        FormClosed+=delegate{timer.Stop();if(hot)UnregisterHotKey(Handle,1);};
    }
    protected override void WndProc(ref Message msg){
        if(msg.Msg==0x312 && msg.WParam.ToInt32()==1)Pause();
        base.WndProc(ref msg);
    }
    void Clear(string text){
        status=text;result=null;board=null;Invalidate();
    }
    void Pause(){
        paused=!paused;generation++;pending=null;region=Rectangle.Empty;
        Clear(paused?"Сканирование выключено":"Ищу поле");
    }
    static int[] ReadScreen(Rectangle r,out Rectangle found,bool search){
        found=Rectangle.Empty;
        using(var bmp=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(r.Location,Point.Empty,r.Size,CopyPixelOperation.SourceCopy);
            var vision=new Vision(bmp);
            var box=search?vision.Find():new Rectangle(Point.Empty,r.Size);
            if(box.IsEmpty)return null;
            var data=vision.Read(box);
            if(data!=null){box.Offset(r.Location);found=box;}
            return data;
        }
    }
    async void Scan(object sender,EventArgs e){
        if(busy||paused)return;
        busy=true;
        int version=generation;
        Rectangle last=region,next=Rectangle.Empty;
        var screens=Screen.AllScreens.OrderByDescending(s=>s.Primary).Select(s=>s.Bounds).ToArray();
        try{
            int[] data=await Task.Run(delegate(){
                if(!last.IsEmpty)return ReadScreen(last,out next,false);
                foreach(var screen in screens){
                    var cells=ReadScreen(screen,out next,true);
                    if(cells!=null)return cells;
                }
                return (int[])null;
            });
            if(IsDisposed||version!=generation)return;
            region=next;
            timer.Interval=data==null?950:320;
            if(data==null){pending=null;Clear("Ищу поле  ·  проверь видимость");return;}
            if(next.IntersectsWith(Bounds)){pending=null;Clear("Передвинь окно в сторону");return;}
            if(pending==null||!pending.SequenceEqual(data)){
                pending=data;Clear("Проверяю поле…");return;
            }
            if(board==null||!board.SequenceEqual(data))ShowBoard(data);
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
        if(e.Button!=MouseButtons.Left)return;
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
                foreach(var t in lib.All()){
                    var choice=t;
                    var item=new ToolStripMenuItem(t.Title.Replace("&","&&")){Checked=t.Title==active.Title};
                    item.Click+=delegate{SelectPlan(choice);};menu.Items.Add(item);
                }
                menu.Closed+=delegate{BeginInvoke((Action)(()=>menu.Dispose()));};
                menu.Show(this,new Point(15,444),ToolStripDropDownDirection.AboveRight);
            }else{
                generation++;timer.Stop();
                try{using(var editor=new Editor(lib))editor.ShowDialog(this);}
                finally{active=lib.Current();pending=null;Clear(paused?"Сканирование выключено":"Ищу поле");timer.Start();}
            }
        }else if(e.Y>=455&&e.Y<497){
            if(e.X<200)Pause();
            else{paused=false;generation++;pending=null;region=Rectangle.Empty;Clear("Ищу поле");}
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
    static void LabelAt(Graphics g,string s,int x,int y,int w,int h,int size,Color c,bool bold=false,bool center=false){
        using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,s,f,new Rectangle(x,y,w,h),c,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    protected override void OnPaint(PaintEventArgs e){
        Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using(var pen=new Pen(C("344862")))g.DrawRectangle(pen,0,0,Width-1,Height-1);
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
                    if(i==best){bg=mint;fg=BackColor;}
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
        LabelAt(g,(paused?"Продолжить":"Пауза")+(hot?"   F8":""),15,455,180,40,14,paused?BackColor:ink,true,true);
        LabelAt(g,"Найти поле",202,455,109,40,14,ink,true,true);
    }
}





