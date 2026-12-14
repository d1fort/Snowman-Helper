using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

// The inventory is above and to the right of the board. Anchor on the amber
// icon, then read only the light gold strokes in the same badge.
static class Balance {
    internal static Rectangle Area(Rectangle box,Rectangle screen){
        double z=box.Width/782.0;
        return Rectangle.Intersect(screen,new Rectangle(box.Right+(int)(30*z),box.Top-(int)(249*z),
            (int)(720*z),(int)(108*z)));
    }
    internal static int? Read(Bitmap bmp,double z){
        int w=bmp.Width,h=bmp.Height;
        bool[,] icon=new bool[w,h],text=new bool[w,h];
        for(int x=0;x<w;x++)for(int y=0;y<h;y++){
            Color c=bmp.GetPixel(x,y);
            icon[x,y]=c.R>=150&&c.R>c.G+28&&c.G>c.B+43&&c.B<94;
            text[x,y]=c.R>152&&c.G>118&&c.R>c.G+19&&c.G>c.B+30&&c.B>=80;
        }
        var q=new Queue<Point>();
        for(int i=w-1;i>=0;i--)for(int j=0;j<h;j++){
            if(!icon[i,j])continue;
            q.Enqueue(new Point(i,j));icon[i,j]=false;
            int l=i,r=i,t=j,b=j,count=0;
            while(q.Count>0){
                var a=q.Dequeue();count++;
                l=Math.Min(l,a.X);t=Math.Min(t,a.Y);b=Math.Max(b,a.Y);
                for(int x=Math.Max(0,a.X-1);x<=Math.Min(w-1,a.X+1);x++)
                for(int y=Math.Max(0,a.Y-1);y<=Math.Min(h-1,a.Y+1);y++)
                    if(icon[x,y]){q.Enqueue(new Point(x,y));icon[x,y]=false;}
            }
            if(count<65*z*z||r-l<10*z||r-l>24*z||b-t<10*z||b-t>24*z)continue;
            int mid=(t+b)/2,y0=Math.Max(0,mid-(int)(9*z)),y1=Math.Min(h-1,mid+(int)(10*z));
            int start=-1,last=r,value=0,n=0;
            for(int x=r+(int)Math.Max(2,4*z);x<w&&x<=r+116*z;x++){
                bool any=false;
                for(int y=y0;y<=y1;y++)any|=text[x,y];
                if(any){if(start<0)start=x;continue;}
                if(start<0){
                    if(x-last>(n==0?16:8)*z)break;
                    continue;
                }
                int digit=Digit(text,start,x,y0,y1,z);
                if(digit<0||++n>7){n=0;break;}
                value=value*10+digit;last=x;start=-1;
            }
            if(n>0&&start<0&&last+4*z<w&&value<=1000000)return value;
        }
        return null;
    }
    // Segment order: top, upper right, lower right, bottom, lower left, upper left, middle.
    static readonly int[] masks={63,6,91,79,102,109,125,7,127,111};
    static int Digit(bool[,] p,int x0,int x1,int y0,int y1,double z){
        int top=y1,low=y0,w=x1-x0;
        for(int x=x0;x<x1;x++)for(int y=y0;y<=y1;y++)if(p[x,y]){top=Math.Min(top,y);low=Math.Max(low,y);}
        int h=low-top+1;
        if(h<8*z||h>16*z||w>13*z||w<1)return -1;
        if(w<.48*h)return 1;
        int mask=0;
        int[] rows=new int[h];
        bool[,] sides=new bool[4,h];
        for(int x=x0;x<x1;x++)for(int y=top;y<=low;y++)if(p[x,y]){
            rows[y-top]++;
            double a=(x-x0)/(w-1.0),b=(y-top)/(h-1.0);
            if(a>=.28&&a<=.72){
                if(b<=.14)mask|=1;
                if(b>=.86)mask|=8;
                if(b>=.4&&b<=.6)mask|=64;
            }
            if(b>=.16&&b<=.38){if(a<.25)sides[0,y-top]=true;if(a>.75)sides[1,y-top]=true;}
            if(b>=.62&&b<=.84){if(a<.25)sides[2,y-top]=true;if(a>.75)sides[3,y-top]=true;}
        }
        for(int i=0;i<4;i++)if(Enumerable.Range(0,h).Count(y=>sides[i,y])>=Math.Max(1,(int)Math.Round(.15*h)))mask|=new[]{32,2,16,4}[i];
        int cap=Math.Max(2,h/6);
        bool broad=rows.Take(cap).Max()>=w*.52;
        if(rows.Skip(h-cap).Max()<w*.38){
            if(broad)return 7;
            if(rows.Max()>=w*.75)return 4;
            return -1;
        }
        if(mask==123)return 2;
        if(mask==95)return 3;
        if(mask==127&&Enumerable.Range(0,h).Count(y=>sides[1,y])==1)return 6;
        return Array.IndexOf(masks,mask);
    }
}
sealed partial class Helper {
    int? balance,previous;
    DateTime nextRead;
    void ReadCoins(Rectangle box){
        if(DateTime.UtcNow<nextRead)return;
        nextRead=DateTime.UtcNow.AddMilliseconds(550);
        int? value=null;
        var r=Balance.Area(box,Screen.FromRectangle(box).Bounds);
        try{
            if(r.Width>0&&r.Height>0)using(var bmp=new Bitmap(r.Width,r.Height)){
                using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(r.Location,Point.Empty,r.Size);
                value=Balance.Read(bmp,box.Width/782.0);
            }
        }catch{}
        balance=value==previous?value:null;previous=value;Invalidate();
    }
}
