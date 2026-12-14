using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;

sealed partial class Helper {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
    readonly int self=Process.GetCurrentProcess().Id;
    bool sleeping;
    int partialCells;
    Rectangle candidate;
    bool Inactive(){
        bool away=false;
        if(opt.AutoPause){
            int pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            try{using(var p=Process.GetProcessById(pid))away=pid!=self&&!p.ProcessName.StartsWith("stalzone",StringComparison.OrdinalIgnoreCase);}
            catch{away=true;}
        }
        if(away!=sleeping||away&&status!="Автопауза"){
            sleeping=away;pending=null;region=Rectangle.Empty;ForgetHint();
            Clear(away?"Автопауза":"Ищу поле");
        }
        return away;
    }
    string Diagnosis(Rectangle last){
        if(Visible&&WindowState!=FormWindowState.Minimized&&
           ((!last.IsEmpty&&last.IntersectsWith(Bounds))||(!manual.IsEmpty&&manual.IntersectsWith(Bounds))||
            (partialCells>=9&&candidate.IntersectsWith(Bounds))))return "Окно закрывает сетку";
        if(!manual.IsEmpty)return "Проверь выделение";
        if(partialCells>=9)return "Вижу часть сетки";
        if(opt.Monitor>0)return "Проверь монитор "+opt.Monitor;
        return "Не вижу поле 6 × 5";
    }
    string Guidance(){
        if(sleeping)return "Вернись в STALZONE";
        if(status.Contains("закрывает"))return "Передвинь помощника в сторону";
        if(status.Contains("выделение"))return "Выдели заново или нажми «Найти поле»";
        if(status.Contains("Рамки"))return "Исправь клетку правой кнопкой";
        if(status.Contains("часть"))return "Убери окна и покажи всю сетку";
        if(status.Contains("недоступен"))return "Попробуй окно без рамки";
        return "Открой лотерею целиком или выдели её";
    }
    internal void Guide(bool test=false){
        ForgetHint();pending=null;region=Rectangle.Empty;
        using(var f=new Form{Text="Snowman Helper   /   Быстрый старт",ClientSize=new Size(352,484),BackColor=BackColor,ForeColor=ink,Font=new Font("Segoe UI",10),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.Manual,TopMost=true})
        using(var preview=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,BackColor=panel}){
            var screens=Screen.AllScreens.OrderByDescending(s=>s.Primary).ToArray();
            var area=Screen.FromControl(this).WorkingArea;
            f.Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-f.Width)),Math.Max(area.Top,Math.Min(Top,area.Bottom-f.Height)));
            var choose=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
            choose.Items.Add("Все мониторы");
            for(int i=0;i<screens.Length;i++)choose.Items.Add("Монитор "+(i+1)+"   ·   "+screens[i].Bounds.Size.Width+" × "+screens[i].Bounds.Height);
            choose.SelectedIndex=Math.Max(0,Math.Min(opt.Monitor,screens.Length));
            preview.Paint+=(o,e)=>{
                if(preview.Image!=null)return;
                var g=e.Graphics;
                for(int j=0;j<30;j++)Tile(g,BackColor,33+(j%6)*43,22+(j/6)*40,37,34,5);
                LabelAt(g,"Здесь появится твоё поле",8,233,300,28,14,soft,false,true);
            };
            var hint=new Label{Text="2   Открой лотерею и нажми «Проверить»"};
            var check=new Button{Text="Проверить",FlatStyle=FlatStyle.Flat,ForeColor=mint};
            var yes=new Button{Text="Всё верно",Enabled=false,FlatStyle=FlatStyle.Flat,ForeColor=mint};
            var skip=new Button{Text="Пропустить",FlatStyle=FlatStyle.Flat};
            Action<Control,int,int,int,int> add=(c,x,y,w,h)=>{c.SetBounds(x,y,w,h);f.Controls.Add(c);};
            add(new Label{Text="1   Где открыта игра?",ForeColor=mint},17,15,310,26);
            add(choose,17,45,318,30);add(hint,17,87,320,48);add(preview,17,140,318,273);
            add(check,15,430,103,36);add(yes,124,430,102,36);add(skip,232,430,106,36);
            choose.SelectedIndexChanged+=delegate{yes.Enabled=false;if(preview.Image!=null)preview.Image.Dispose();preview.Image=null;hint.Text="2   Открой лотерею и нажми «Проверить»";};
            skip.Click+=delegate{f.Close();};
            yes.Click+=delegate{opt.Monitor=choose.SelectedIndex;manual=Rectangle.Empty;ResetFix();f.Close();};
            check.Click+=delegate{
                yes.Enabled=false;if(preview.Image!=null)preview.Image.Dispose();preview.Image=null;
                int index=choose.SelectedIndex;f.Opacity=0;Opacity=0;
                try{
                    System.Threading.Thread.Sleep(180);
                    foreach(var screen in index==0?screens:new[]{screens[index-1]}){
                        var r=screen.Bounds;
                        using(var bmp=new Bitmap(r.Width,r.Height)){
                            using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(r.Location,Point.Empty,r.Size);
                            var box=new Vision(bmp).Find();if(box.IsEmpty)continue;
                            var crop=bmp.Clone(box,bmp.PixelFormat);
                            using(var g=Graphics.FromImage(crop))using(var pen=new Pen(mint,6))g.DrawRectangle(pen,3,3,crop.Width-6,crop.Height-6);
                            preview.Image=crop;yes.Enabled=true;break;
                        }
                    }
                    hint.Text=yes.Enabled?"3   В рамке ровно 30 клеток? Подтверди, если всё совпадает.":"2   Покажи всю сетку в окне без рамки или выбери другой монитор.";
                }catch{hint.Text="Экран недоступен. Попробуй оконный режим.";}
                finally{Opacity=opt.Opacity/100.0;f.Opacity=1;f.Activate();}
            };
            if(test){
                f.ShowInTaskbar=false;f.Opacity=0;
                f.Shown+=delegate{
                    using(var shot=new Bitmap(f.ClientSize.Width,f.ClientSize.Height)){
                        using(var g=Graphics.FromImage(shot)){
                            g.Clear(f.BackColor);
                            foreach(Control c in f.Controls)using(var pic=new Bitmap(c.Width,c.Height)){
                                c.DrawToBitmap(pic,c.ClientRectangle);g.DrawImageUnscaled(pic,c.Location);
                            }
                        }
                        shot.Save("guide.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    skip.PerformClick();
                };
            }
            if(test)f.ShowDialog();else f.ShowDialog(this);
            if(preview.Image!=null)preview.Image.Dispose();
        }
        opt.Guided=true;if(!test)SavePrefs();Clear(paused?"Пауза":"Ищу поле");
    }
}
