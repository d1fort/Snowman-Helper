using System;
using System.Collections.Generic;
using System.Linq;

// 0 hidden, 1/2 ordinary, 3/4 case. Even positive numbers have an amber border.
sealed class Solver {
    internal static readonly int[] Around=new int[30], Stars={9,20,1,12,17,28};
    static readonly List<int> Layouts=new List<int>();
    internal readonly int[] Hits=new int[30];
    internal int Total, Best=-1, Found;
    internal static string Name(int n){return ""+(char)('A'+n%6)+(1+n/6);}
    internal string Chance(int n){
        if(Hits[n]==0)return "0%";
        if(Hits[n]==Total)return "100%";
        return Math.Max(1,Math.Min(99,Math.Round(Hits[n]*100.0/Total)))+"%";
    }
    static Solver(){
        for(int i=0;i<30;i++)for(int j=0;j<30;j++)
            if(Math.Abs(i/6-j/6)+Math.Abs(i%6-j%6)==1) Around[i]|=1<<j;
        for(int a=0;a<27;a++)for(int b=a+1;b<28;b++)
        for(int c=b+1;c<29;c++)for(int d=c+1;d<30;d++)
            Layouts.Add((1<<a)|(1<<b)|(1<<c)|(1<<d));
    }
    internal Solver(int[] board,int strategy=0){
        int open=0,cases=0,forbidden=0;
        var amber=new List<int>();
        for(int i=0;i<30;i++){
            if(board[i]==0)continue;
            open|=1<<i;
            if(board[i]>=3){cases|=1<<i;Found++;}
            if(board[i]%2==0)amber.Add(Around[i]);
            else forbidden|=Around[i];
        }
        int[,] outcomes=new int[30,4];
        foreach(int m in Layouts){
            if((m&open)!=cases||(m&forbidden)!=0)continue;
            bool valid=true;
            foreach(int mask in amber)if((m&mask)==0){valid=false;break;}
            if(!valid)continue;
            Total++;
            for(int i=0;i<30;i++)if(board[i]==0){
                int hit=(m>>i)&1;
                Hits[i]+=hit;
                outcomes[i,hit*2+((m&Around[i])==0?0:1)]++;
            }
        }
        double maximum=-1;
        foreach(int i in Stars.Concat(Enumerable.Range(0,30))){
            if(board[i]!=0||Total==0||Found>=4)continue;
            if(strategy==2 && Stars.Contains(i)){Best=i;break;}
            if(Hits[i]==0)continue;
            double gain=1;
            for(int k=0;k<4;k++){
                double p=(double)outcomes[i,k]/Total;
                gain-=p*p;
            }
            // Expected fraction of eliminated layouts breaks close choices.
            double score=Hits[i]==Total?2:(double)Hits[i]/Total+(strategy==0?.18*gain:0);
            if(score>maximum+1e-9){maximum=score;Best=i;}
        }
    }
}
