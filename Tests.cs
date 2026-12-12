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
                            var s=new Solver(data);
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
                var rnd=new Random(39);
                int[] moves=new int[3];
                for(int t=0;t<300;t++){
                    int m=0;for(int i=0;i<4;){int bit=1<<rnd.Next(30);if((bit&m)==0){m|=bit;i++;}}
                    for(int strategy=0;strategy<3;strategy++){
                        int[] b=new int[30];int found=0;
                        while(found<4){
                            var s=new Solver(b,strategy);
                            int k=s.Best;
                            if(k<0||b[k]!=0)throw new Exception("invalid move");
                            int hit=(m>>k)&1;
                            b[k]=1+2*hit+((m&Solver.Around[k])==0?0:1);
                            moves[strategy]++;found+=hit;
                        }
                    }
                }
                log.WriteLine("300 games: "+string.Join(", ",moves.Select(n=>n/300.0)));
            }catch(Exception ex){log.WriteLine(ex);}
        }
    }
}

