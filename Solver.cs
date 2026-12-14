using System;
using System.Collections.Generic;
using System.Linq;

// 0 hidden, 1/2 ordinary, 3/4 case. Even positive numbers have an amber border.
sealed class Solver {
    internal static readonly int[] Around=new int[30], Stars={9,20,1,12,17,28};
    internal static readonly List<int> Layouts=new List<int>();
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
    internal string Reason;
    internal Solver(int[] board,Tactic plan,List<int> pool=null,int exclude=0){
        int open=0,cases=0,forbidden=0;
        var amber=new List<int>();
        for(int i=0;i<30;i++){
            if(board[i]==0)continue;
            open|=1<<i;
            if(board[i]>=3){cases|=1<<i;Found++;}
            if(board[i]%2==0)amber.Add(Around[i]);
            else forbidden|=Around[i];
        }
        bool advanced=plan.Policy>=4&&!plan.Probability;
        var remaining=new List<int>(10);
        int[,] outcomes=new int[30,4];
        foreach(int m in pool??Layouts){
            if((m&open)!=cases||(m&forbidden)!=0)continue;
            bool valid=true;
            foreach(int mask in amber)if((m&mask)==0){valid=false;break;}
            if(!valid)continue;
            Total++;if(advanced||Total<=9)remaining.Add(m);
            for(int i=0;i<30;i++)if(board[i]==0){
                int hit=(m>>i)&1;
                Hits[i]+=hit;
                outcomes[i,hit*2+((m&Around[i])==0?0:1)]++;
            }
        }
        
        if(Total==0||Found==4)return;
        var order=Stars.Concat(Enumerable.Range(0,30)).Distinct().Where(i=>board[i]==0&&(exclude&(1<<i))==0).ToArray();
        if(order.Length==0)return;
        int sure=-1;
        foreach(int i in order)if(Hits[i]==Total){sure=i;break;}
        if(plan.Sure&&sure>=0){Best=sure;Reason="Кейс во всех вариантах";return;}

        // A revealed case can already account for an orange border.
        int nearby=0;
        for(int j=0;j<30;j++)if(board[j]>0&&board[j]%2==0&&(Around[j]&cases)==0)nearby|=Around[j];
        if(plan.Immediate && nearby!=0){
            Best=order.Where(i=>(nearby&(1<<i))!=0 && Hits[i]>0).OrderByDescending(i=>Hits[i]).DefaultIfEmpty(-1).First();
            if(Best>=0){
                int clue=Enumerable.Range(0,30).First(j=>board[j]>0&&board[j]%2==0&&(Around[j]&cases)==0&&(Around[j]&(1<<Best))!=0);
                Reason="Поиск рядом с "+Name(clue);return;
            }
        }
        if(plan.Threshold>0){
            int top=order.OrderByDescending(i=>Hits[i]).First();
            if(100*Hits[top]>=plan.Threshold*Total){Best=top;Reason="Шанс от "+plan.Threshold+"%";return;}
        }
        int firstStage=plan.JumpCases>0&&Found>=plan.JumpCases?(plan.JumpStage==0?plan.Stages.Count:plan.JumpStage-1):0;
        for(int p=firstStage;p<plan.Stages.Count;p++){
            var stage=plan.Stages[p];
            for(int j=0;j<stage.Count;j++){
                int i=stage[j];
                if(board[i]!=0||(exclude&(1<<i))!=0)continue;
                // A zero-chance cell can still reveal useful information.
                if(plan.Skip&&Hits[i]==0&&(outcomes[i,0]==Total||outcomes[i,1]==Total))continue;
                Best=i;Reason="Этап "+(p+1)+"  ·  ход "+(j+1)+" из "+stage.Count;return;
            }
        }
        if(advanced&&Total>1){
            if(exclude==0&&plan.Deep&&Total<=18){
                Best=Planning.Exact(remaining,order);Reason="Расчёт до конца";return;
            }
            if(Total<=(plan.Policy==4?1500:300)){
                Best=Planning.Two(remaining,order,outcomes);
                if(Best>=0){Reason="На два хода вперёд";return;}
            }
        }
        if(exclude==0&&plan.Deep&&!plan.Probability&&Total>1&&Total<=9){
            Best=Endgame.Choose(remaining,order);
            Reason="Расчёт до конца";return;
        }
        double maximum=-1;
        foreach(int i in order){
            if(Hits[i]==0&&(plan.Policy!=1||plan.Probability))continue;
            double gain=1;
            for(int k=0;k<4;k++){
                double p=(double)outcomes[i,k]/Total;
                gain-=p*p;
            }
            double score=Hits[i]==Total?2:(double)Hits[i]/Total+(plan.Probability?0:(plan.Weight==0?.18:plan.Weight/100.0)*gain);
            if(!plan.Probability&&Hits[i]!=Total){
                double worst=0,entropy=0;
                for(int k=0;k<4;k++){
                    double p=(double)outcomes[i,k]/Total;
                    worst=Math.Max(worst,p);if(p>0)entropy-=p*Math.Log(p,2);
                }
                double hit=(double)Hits[i]/Total;
                if(plan.Policy==4||plan.Policy==1||plan.Policy==5&&Found>0)score=hit+entropy*.5;
                if(plan.Policy==2)score=hit+.000001*gain;
                if(plan.Policy==3||plan.Policy==5&&Found==0)score=hit+.65*gain+.35*(1-worst);
            }
            if(score>maximum+1e-9){maximum=score;Best=i;}
        }
        Reason=Best==sure?"Кейс во всех вариантах":plan.Probability?"Максимальный шанс":plan.Policy==5?(Found==0?"Баланс на старте":"Поиск информации"):plan.Policy==4?"Поиск информации":"Умный выбор";
    }
}

// Every strategy must collect the same remaining cases. Minimize expected misses.
// A subset is enough: previously tested cells never split that subset again.
static class Endgame {
    internal static int Choose(List<int> layouts,int[] order){
        int n=layouts.Count, full=(1<<n)-1;
        int[,] groups=new int[30,4];
        foreach(int i in order)for(int j=0;j<n;j++){
            int m=layouts[j],k=((m>>i)&1)*2+((m&Solver.Around[i])==0?0:1);
            groups[i,k]|=1<<j;
        }
        int[] cost=new int[full+1],bits=new int[full+1];
        int best=-1;
        for(int set=1;set<=full;set++){
            bits[set]=1+bits[set&(set-1)];
            if(bits[set]==1)continue;
            int min=9999;
            foreach(int i in order){
                int a=groups[i,0]&set,b=groups[i,1]&set,c=groups[i,2]&set,d=groups[i,3]&set;
                if(a==set||b==set||c==set||d==set)continue;
                int score=bits[a|b]+cost[a]+cost[b]+cost[c]+cost[d];
                if(score<min){min=score;if(set==full)best=i;}
            }
            cost[set]=min;
        }
        return best;
    }
}

