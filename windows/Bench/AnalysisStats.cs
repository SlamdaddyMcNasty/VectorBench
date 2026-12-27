using System.Numerics;
namespace VectorBench;

internal sealed class SymbolScore(Wave format)
{
    public readonly List<Complex> Points=[];
    public readonly List<bool> Bad=[];
    public int Errors,BitErrors,Total;
    double power,error;
    public double Evm=>Math.Sqrt(error/power);
    public double Ber=>(double)BitErrors/(Total*Verification.Bits(format));
    public void Add(Complex x,Complex target){
        int d=Verification.Label(Decisions.Slice(x,format),format)^Verification.Label(target,format);
        Total++;if(d!=0)Errors++;BitErrors+=BitOperations.PopCount((uint)d);
        power+=target.Magnitude*target.Magnitude;
        var e=x-target;error+=e.Real*e.Real+e.Imaginary*e.Imaginary;
        if(Points.Count<32768){Points.Add(x);Bad.Add(d!=0);}
    }
}

internal record AnalysisStats(int Copies,int Frames,SymbolScore Baseline,SymbolScore Selected,
    double? Varying,double? Repeatable,Level Level,int[] I,int[] Q,double[] Amplitude,double[] Phase);

internal sealed class Accumulator(Wave wave,Complex[] targets,int frames,int copies)
{
    readonly Complex[] sum=new Complex[targets.Length],group=new Complex[targets.Length];
    readonly SymbolScore baseline=new(wave),selected=new(wave);
    readonly double[] amplitude=new double[Math.Min(32768,targets.Length*(frames/copies))],
        phase=new double[Math.Min(32768,targets.Length*(frames/copies))];
    double total,energy;
    public void Push(int frame,int j,Complex raw,Complex value){
        var t=targets[j];
        baseline.Add(raw,t);
        var e=value-t;
        sum[j]+=e;total+=e.Real*e.Real+e.Imaginary*e.Imaginary;
        energy+=t.Real*t.Real+t.Imaginary*t.Imaginary;
        group[j]+=value;
        if((frame+1)%copies!=0)return;
        var x=group[j]/copies;group[j]=0;
        if(selected.Total<phase.Length){
            amplitude[selected.Total]=100*(x.Magnitude-t.Magnitude);
            phase[selected.Total]=(x*Complex.Conjugate(t)).Phase*180/Math.PI;
        }
        selected.Add(x,t);
    }
    public AnalysisStats Finish(float[] iq){
        double? varying=null,repeatable=null;
        if(frames>1){
            double variance=Math.Max(0,(total-sum.Sum(z=>z.Real*z.Real+z.Imaginary*z.Imaginary)/frames)*frames/(frames-1));
            varying=Math.Sqrt(variance/energy);
            repeatable=Math.Sqrt(Math.Max(0,total-variance)/energy);
        }
        int[] a=new int[256],b=new int[256];
        int Bin(float v)=>Math.Clamp((int)Math.Round(128*Math.Clamp(v,-1,1))+128,0,255);
        for(int i=0;i<iq.Length;i+=2){a[Bin(iq[i])]++;b[Bin(iq[i+1])]++;}
        return new(copies,frames,baseline,selected,varying,repeatable,Level.Read(iq),a,b,amplitude,phase);
    }
}
