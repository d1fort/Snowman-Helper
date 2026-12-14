using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Globalization;

// Grid detector adapted from Snowman.cs. All coordinates are physical pixels.
class Vision {
 public int w,h;
 byte[] rgb;
 public Vision(Bitmap b){
  w=b.Width;h=b.Height;
  var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{rgb=new byte[w*h*4];Marshal.Copy(d.Scan0,rgb,0,rgb.Length);}finally{b.UnlockBits(d);}
 }
 static int Locate(int[] edge,double p,int n,out double score){
  int best=0;score=0;
  int[] offsets=new int[n*4];
  for(int i=0;i<n;i++) for(int j=0;j<4;j++)
   offsets[i*4+j]=(int)Math.Round(p*(i+new double[]{0,6,116,122}[j]/132));
  int last=edge.Length-offsets.Last();
  for(int x=1;x<last;x++){
   double s=0;foreach(int k in offsets)s+=edge[x+k];
   if(s>score){best=x;score=s;}
  }
  score/=Math.Pow(p,0.57);
  return best;
 }
 public Rectangle Candidate;public int Partial;
 public Rectangle Find(){
  int[] x=new int[w],y=new int[h];
  for(int j=1;j<h;j++)for(int i=1;i<w;i++){
   int k=(j*w+i)*4;
   int b=rgb[k],g=rgb[k+1],r=rgb[k+2];
   if(b<52||b<r+12||b<g+8)continue;
   x[i]+=Math.Min(100,Math.Abs(b-rgb[k-4])+Math.Abs(g-rgb[k-3])+Math.Abs(r-rgb[k-2]));
   y[j]+=Math.Min(100,Math.Abs(b-rgb[k-w*4])+Math.Abs(g-rgb[k-w*4+1])+Math.Abs(r-rgb[k-w*4+2]));
  }
  foreach(int[] a in new[]{x,y}){
   int[] raw=(int[])a.Clone();
   for(int i=1;i<a.Length-1;i++)a[i]=2*raw[i]+raw[i-1]+raw[i+1];
  }
  Rectangle best=Rectangle.Empty;double max=0;
  for(double p=58;p<=Math.Min(300,Math.Min(w/5.92,h/4.92));p+=0.25){
   double sx,sy;int l=Locate(x,p,6,out sx),t=Locate(y,p,5,out sy);
   if(sx*sy<=max)continue;
   var box=new Rectangle(l,t,(int)Math.Round(p*5.92424),(int)Math.Round(p*4.92424));
   if(box.Right>w||box.Bottom>h)continue;
   var data=Read(box);if(Checked>Partial){Partial=Checked;Candidate=box;}if(data==null)continue;
   best=box;max=sx*sy;
  }
  return best;
 }
 int Checked;
 public int Mode,Sensitivity=1;
 public int[] Read(Rectangle box){
  Checked=0;Mode=0;int turbo=0,normal=0;
  if(box.Left<0||box.Top<0||box.Right>w||box.Bottom>h||box.Width<270||box.Height<220)return null;
  double dx=box.Width/782.0,dy=box.Height/650.0;
  int[] s=new int[30];
  for(int i=0;i<30;i++){
   Checked=i;int violet=0,light=0,blue=0,gold=0,brown=0,tag=0,frame=0,red=0,inner=0,rim=0,baseBlue=0;
   int left=box.Left+(int)Math.Round(i%6*132*dx),top=box.Top+(int)Math.Round(i/6*132*dy);
   for(int y=0;y<122;y++){
    int yy=top+(int)(y*dy);
    for(int x=0;x<122;x++){
     int d=Math.Min(Math.Min(x,121-x),Math.Min(y,121-y));
     if(d>22&&y<94)continue;
     int xx=left+(int)(x*dx);
     if(xx>=w||yy>=h)continue;
     int k=(yy*w+xx)*4,b=rgb[k],g=rgb[k+1],r=rgb[k+2];
     if(d>=2&&d<=4){
      if(b-r>65&&b-g>60&&r<70)violet++;
      if(b-r>24&&b-r<59&&r>=51)light++;
     }
     if(d>=4&&d<=9)rim+=b;
     if(d>=13&&d<=18)baseBlue+=b;
     if(d>=5&&d<=8&&b>96&&b>r+19&&b>g+14)inner++;
     if(d<6){
      if(r>174&&g<116&&b<142)red++;
      if(r>184&&g>96&&g<215&&r>g+34&&g>b+50)gold++;
      if(r>145&&g<128&&b<145||r>130&&Math.Abs(r-g)<22&&Math.Abs(g-b)<22)frame++;
     }
     if(d>=11&&d<=22){
      if(b>r+19&&b>g+14&&b>55)blue++;
      if(r>g+22&&g>b+10&&r>68)brown++;
     }
     if(y>=94&&y<=114&&x>86&&x<=115&&r>180&&g>180&&b>180)tag++;
    }
   }
   if(blue>(Sensitivity==0?2670:Sensitivity==2?2060:2420)&&tag<100){if(rim/2616.0-baseBlue/2184.0<4||inner<65||gold>60||red>60)return null;
    if(violet>650)turbo++;else if(light>650)normal++;continue;}
   if(tag<(Sensitivity==0?74:Sensitivity==2?40:55)||gold<35&&frame<55)return null;
   s[i]=(brown>1250?3:1)+(gold>=35?1:0);
  }
  Mode=turbo>=3&&turbo>normal*3?2:normal>=3&&normal>turbo*3?1:0;
  return s;
 }
}



