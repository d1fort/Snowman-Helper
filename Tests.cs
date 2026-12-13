using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Diagnostics;
static class Tests{
    internal static void Run(string[] args){
        using(var log=new StreamWriter("checks.txt")){
            log.AutoFlush=true;
            try{
                for(int f=1;f<=3;f++)using(var src=new Bitmap(args[f])){
                    string expected=f==1?new string('0',30):"010000000300103003002010000020";
                    foreach(int width in new[]{0,1720,1920,1500,1280}){
                        if(f==3&&width!=0)continue;
                        using(var b=new Bitmap(width==0?src.Width:width,width==0?src.Height:1080)){
                            using(var g=Graphics.FromImage(b)){
                                double scale=width==1500?.75:width==1280?1.25:1;
                                int w=(int)(src.Width*scale),h=(int)(src.Height*scale);
                                g.DrawImage(src,(b.Width-w)/2,(b.Height-h)/2,w,h);
                            }
                            var sw=Stopwatch.StartNew();
                            var v=new Vision(b);var box=v.Find();var data=v.Read(box);
                            log.WriteLine(f+" "+width+" "+box+" "+sw.ElapsedMilliseconds+" ms "+((f==3?data==null:data!=null&&string.Join("",data)==expected)?"PASS":"FAIL"));
                            if(data==null)continue;
                            using(var crop=b.Clone(box,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                                var cache=new Vision(crop).Read(new Rectangle(Point.Empty,crop.Size));
                                if(cache==null||!cache.SequenceEqual(data))log.WriteLine("FAIL cached");
                            }
                            var s=new Solver(data,Library.Defaults()[0]);
                            if((f==1&&(s.Total!=27405||s.Best!=12))||(f==2&&(s.Total!=2||s.Best!=27)))throw new Exception("scan mismatch");
                            log.WriteLine(string.Join("",data)+" "+s.Total+" "+s.Best);
                            if(width==0)using(var ui=new Helper())using(var shot=new Bitmap(ui.Width,ui.Height)){
                                ui.ShowBoard(data);ui.DrawToBitmap(shot,ui.ClientRectangle);
                                shot.Save("preview"+f+".png",System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                    }
                }
                using(var blank=new Bitmap(1920,1080)){
                    using(var g=Graphics.FromImage(blank))g.Clear(Color.DarkBlue);
                    if(!new Vision(blank).Find().IsEmpty)throw new Exception("blue background");
                }
                
                var lib=new Library();var plan=lib.Current();
                var board=new int[30];
                foreach(int k in new[]{12,1,9,17,20,28}){
                    var s=new Solver(board,plan);
                    if(s.Best!=k)throw new Exception("order "+s.Best);
                    board[k]=1;
                }
                var end=new Solver(board,plan);
                if(end.Total!=1||end.Hits[end.Best]!=1)throw new Exception("corners");
                board=new int[30];board[12]=2;
                if((Solver.Around[12]&(1<<new Solver(board,plan).Best))==0)throw new Exception("clue");
                if(new Solver(board,lib.All()[1]).Best!=1)throw new Exception("strict");
                var custom=plan.Copy();custom.Stages.Clear();
                custom.Title="Тест";custom.Stages.Add(new System.Collections.Generic.List<int>{12});
                custom.Stages.Add(new System.Collections.Generic.List<int>{28});
                string temp=Path.Combine(Environment.CurrentDirectory,Guid.NewGuid()+".json");
                Library.Write(temp,custom);var copy=Library.Read<Tactic>(temp);var saved=new Library();saved.Custom.Add(copy);saved.Active=copy.Title;
                Library.Write(temp,saved);
                if(Library.Read<Library>(temp).Current().Title!=copy.Title)throw new Exception("selection");
                File.Delete(temp);
                copy.Validate();board[12]=1;
                if(new Solver(board,copy).Best!=28)throw new Exception("multi");
                log.WriteLine("Order, corners, immediate, strict, JSON, stages PASS");
                using(var ui=new Editor(lib))using(var shot=new Bitmap(ui.ClientSize.Width,ui.ClientSize.Height)){
                    using(var g=Graphics.FromImage(shot)){g.Clear(ui.BackColor);
                    foreach(System.Windows.Forms.Control c in ui.Controls)using(var pic=new Bitmap(c.Width,c.Height)){
                        c.DrawToBitmap(pic,c.ClientRectangle);
                        var combo=c as System.Windows.Forms.ComboBox;
                        if(combo!=null)using(var p=Graphics.FromImage(pic))Editor.DrawChoice(combo,p,new Rectangle(0,0,c.Width-17,c.Height),combo.SelectedIndex,false);
                        g.DrawImageUnscaled(pic,c.Location);
                    }}
                    shot.Save("editor.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                var token=System.Threading.CancellationToken.None;
                var pool=saved.All();
                var same=pool[2].Copy();same.Title="Копия";pool.Add(same);
                var tied=Standing.Calculate(pool,300,token,null);
                if(tied.Count!=6||tied.First(x=>x.Name==same.Title).Rank!=tied.First(x=>x.Name==pool[2].Title).Rank)
                    throw new Exception("tie ranking");
                var ranks=Standing.Calculate(saved.All(),Solver.Layouts.Count,token,null);
                if(ranks.Count!=5||!ranks.Any(r=>r.Name=="Тест")||ranks.First().Rank!=1||
                   !ranks.SequenceEqual(ranks.OrderBy(r=>r.Moves))||ranks.Any(r=>Math.Abs(r.Normal*10-r.Turbo)>0.00001))
                    throw new Exception("ranking");
                foreach(var r in ranks)log.WriteLine(r.Rank+" "+r.Name+" "+r.Normal+" "+r.Turbo);
                var defaults=Standing.Calculate(lib.All(),Solver.Layouts.Count,token,null);
                if(!defaults.Select(r=>r.Moves).SequenceEqual(ranks.Where(r=>r.Name!="Тест").Select(r=>r.Moves)))throw new Exception("unstable results");
                using(var view=new Comparison(lib.All(),Solver.Layouts.Count))using(var shot=new Bitmap(view.ClientSize.Width,view.ClientSize.Height)){
                    view.Display(defaults);
                    using(var g=Graphics.FromImage(shot))view.Render(g);
                    shot.Save("comparison.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                log.WriteLine("Full comparison, costs, custom, tie PASS");
                foreach(var tactic in lib.All()){
                    var sw=Stopwatch.StartNew();
                    var h=Simulation.Run(tactic,10000,System.Threading.CancellationToken.None);
                    if(h.Sum()!=10000)throw new Exception("bad count");
                    var rng=new Random(39);
                    var simple=new int[31];
                    for(int trial=0;trial<12;trial++){
                        var b=new int[30];int steps=0,m=Solver.Layouts[rng.Next(Solver.Layouts.Count)];
                        while(b.Count(x=>x>=3)<4){
                            int k=new Solver(b,tactic).Best;
                            if(k<0||b[k]!=0)throw new Exception("move");
                            b[k]=1+2*((m>>k)&1)+((m&Solver.Around[k])==0?0:1);steps++;
                        }
                        simple[steps]++;
                    }
                    if(!Simulation.Run(tactic,12,System.Threading.CancellationToken.None).SequenceEqual(simple))throw new Exception("simulation mismatch");
                    log.WriteLine(tactic.Title+" "+h.Select((v,i)=>v*i).Sum()/10000.0+" "+sw.ElapsedMilliseconds+" ms");
                }
            }catch(Exception ex){log.WriteLine(ex);}
        }
    }
}






