using System;
using System.Linq;
using System.Collections.Generic;

// The objective is the number of misses. All solutions pay for the same cases.
// Memoize only reachable subsets. A previously opened cell cannot split a subset.
sealed class Planning {
    readonly int[] order;
    readonly uint[,] parts=new uint[30,4];
    readonly Dictionary<uint,int> costs=new Dictionary<uint,int>();
    int choice=-1;
    static int Outcome(int m,int i){return ((m>>i)&1)*2+((m&Solver.Around[i])==0?0:1);}
    static int Bits(uint s){int n=0;while(s!=0){s&=s-1;n++;}return n;}
    int Cost(uint set){
        if((set&(set-1))==0)return 0;
        int saved;if(costs.TryGetValue(set,out saved))return saved;
        int low=int.MaxValue,move=-1;
        foreach(int i in order){
            uint a=parts[i,0]&set,b=parts[i,1]&set,c=parts[i,2]&set,d=parts[i,3]&set;
            if(a==set||b==set||c==set||d==set)continue;
            int score=Bits(a|b);
            if(score>=low)continue;
            score+=Cost(a)+Cost(b)+Cost(c)+Cost(d);
            if(score<low){low=score;move=i;}
        }
        choice=move;costs[set]=low;return low;
    }
    Planning(List<int> pool,int[] cells){
        order=cells;
        foreach(int i in cells)for(int j=0;j<pool.Count;j++)parts[i,Outcome(pool[j],i)]|=1u<<j;
        Cost(uint.MaxValue>>(32-pool.Count));
    }
    internal static int Exact(List<int> pool,int[] cells){return new Planning(pool,cells).choice;}
    // Value of the next observation in bits, with a separate reward for a case.
    static double Value(int a,int b,int c,int d,int n,double[] logs){
        if(n==0)return 0;
        return c+d+.8*(logs[n]-logs[a]-logs[b]-logs[c]-logs[d]);
    }
    internal static int Two(List<int> pool,int[] cells,int[,] outcomes){
        int n=pool.Count;
        var logs=new double[n+1];
        for(int j=1;j<=n;j++)logs[j]=j*Math.Log(j,2);
        Func<int,double> now=i=>Value(outcomes[i,0],outcomes[i,1],outcomes[i,2],outcomes[i,3],n,logs);
        int move=-1;double high=-1;
        var counts=new int[480];var next=new double[4];
        foreach(int i in cells.OrderByDescending(now).Take(5)){
            double score=now(i);
            if(score<=0)continue;
            Array.Clear(counts,0,counts.Length);Array.Clear(next,0,4);
            foreach(int m in pool){
                int offset=Outcome(m,i)*120;
                foreach(int k in cells)if(k!=i)counts[offset+4*k+Outcome(m,k)]++;
            }
            for(int r=0;r<4;r++){
                foreach(int k in cells)if(k!=i){
                    int p=r*120+k*4;
                    next[r]=Math.Max(next[r],Value(counts[p],counts[p+1],counts[p+2],counts[p+3],outcomes[i,r],logs));
                }
                score+=.85*next[r];
            }
            if(score>high+1e-8){high=score;move=i;}
        }
        return move;
    }
}
