using System.Numerics;
using System.Runtime.InteropServices;
namespace VectorBench;

internal sealed record CheckInput(int Number,Step Step,int Rate,float[] Data,string Source);
internal sealed record CheckResult(CheckInput Input,int Total,int Errors,int Bits,int WrongBits,double Evm,
    int Delay,double Hz,double Phase,double Lock,Complex[] Points,bool[] Bad,Complex[][] Eyes,double Wide,double Channel)
{
    public required AnalysisStats Stats {get;init;}
    public double Ber=>(double)WrongBits/Bits;
    public double Ser=>(double)Errors/Total;
}

internal static class Verification
{
    const int N=Signals.Size;
    [DllImport("Engine.dll")]
    static extern int reference_symbols(Wave mode,int count,uint seed,[Out]float[] result);
    static double Power(Complex x)=>x.Real*x.Real+x.Imaginary*x.Imaginary;
    static Complex[] Reference(Step step,int count){
        var raw=new float[2*count];
        if(reference_symbols(step.Wave,count,step.Signal.Seed,raw)!=0)throw new ArgumentException("Reference unavailable.");
        double rms=Bits(step.Wave)<=3?1:Math.Sqrt(2.0*((1<<Bits(step.Wave))-1)/3);
        return Enumerable.Range(0,count).Select(i=>Decisions.Slice(new Complex(raw[2*i],raw[2*i+1])/rms,step.Wave)).ToArray();
    }
    public static int Bits(Wave w)=>w switch{Wave.BPSK=>1,Wave.QPSK=>2,Wave.PSK8=>3,Wave.QAM16=>4,Wave.QAM64=>6,Wave.QAM256=>8,_=>throw new ArgumentException("Unsupported symbol format.")};
    public static int Label(Complex point,Wave w){
        static int Gray(int i)=>i^(i>>1);
        int bits=Bits(w);
        if(bits<=3){
            int m=1<<bits;
            double angle=point.Phase-(w==Wave.QPSK?Math.PI/4:0);
            return Gray((int)Math.Round(angle*m/Math.Tau)&(m-1));
        }
        int side=1<<(bits/2);
        double unit=Math.Sqrt(1.5/(side*side-1));
        int Axis(double a)=>Gray(Math.Clamp((int)Math.Round((a/unit+side-1)/2),0,side-1));
        return Axis(point.Real)*side+Axis(point.Imaginary);
    }
    // Complex least squares over pilot symbols only. Refit the taps for each received table.
    static Complex[] Train(Complex[] x,Complex[] target,int pilots,int taps){
        var a=new Complex[taps,taps+1];
        for(int i=5;i<pilots-5;i++){
            for(int k=0;k<taps;k++){
                var c=Complex.Conjugate(x[i+k-taps/2]);
                for(int j=0;j<taps;j++)a[k,j]+=c*x[i+j-taps/2];
                a[k,taps]+=c*target[i];
            }
        }
        double reg=a[0,0].Real*1e-5;
        for(int k=0;k<taps;k++)a[k,k]+=reg;
        for(int k=0;k<taps;k++){
            var d=a[k,k];
            if(d.Magnitude<1e-15)throw new ArgumentException("No pilot energy.");
            for(int j=k;j<=taps;j++)a[k,j]/=d;
            for(int i=0;i<taps;i++)if(i!=k){
                var c=a[i,k];
                for(int j=k;j<=taps;j++)a[i,j]-=c*a[k,j];
            }
        }
        return Enumerable.Range(0,taps).Select(k=>a[k,taps]).ToArray();
    }
    public static CheckResult Run(CheckInput input,bool equalize,int copies=1,CancellationToken cancel=default){
        var step=input.Step;
        var w=step.Wave;
        int rate=input.Rate,count=(int)Math.Round(step.Signal.Baud*N/rate);
        if(count<256||count>N/2)throw new ArgumentException("Use at least 256 symbols per table and two samples per symbol.");
        if(input.Data.Length<2*N)throw new ArgumentException("Incomplete capture. Need 65,536 contiguous IQ pairs.");
        var symbols=Reference(step,count);
        var tx=Signals.Generate(w,rate,step.Offset,step.Peak,step.Signal with{Extra=null});
        if(copies is not (1 or 2 or 4 or 8 or 16 or 32))throw new ArgumentException("Invalid combining factor");
        int available=Math.Min(32,input.Data.Length/(2*N)),pilot=count/4;
        int frames=available/copies*copies;
        if(frames==0)throw new ArgumentException($"Need {copies} copies, have {available}. Capture a longer step or select a lower factor.");
        double period=(double)N/count,offset=Math.Round(step.Offset*N/rate)*rate/N;
        double alpha=step.Signal.Alpha;
        double lockMin=1;
        var eyes=new List<Complex[]>();
        // Filter only the acquisition copy. The matched filter and scoring still use original IQ.
        var first=input.Data[..(2*N)];
        double wide;
        try{wide=Comparison.Measure(tx,first,rate).Correlation;}
        catch(WeakCorrelation weak){wide=weak.Value;}
        int center=(int)Math.Round(offset*N/rate);
        int half=(int)Math.Ceiling(count*(1+alpha)/2)+3;
        Complex[] Channel(int frame){
            var bins=new Complex[N];
            for(int i=0;i<N;i++){
                int k=2*(frame*N+i);
                bins[i]=new Complex(input.Data[k],input.Data[k+1]);
            }
            Dsp.Fft(bins);
            for(int i=0;i<N;i++){
                int d=Math.Abs((i<N/2?i:i-N)-center);
                if(d>half)bins[i]=0;
            }
            return bins;
        }
        var spectrum=Channel(0);
        var filtered=spectrum.ToArray();
        Dsp.Fft(filtered,true);
        for(int i=0;i<N;i++){
            first[2*i]=(float)filtered[i].Real;
            first[2*i+1]=(float)filtered[i].Imaginary;
        }
        Comparison fit;
        try{fit=Comparison.Measure(tx,first,rate);}
        catch(WeakCorrelation weak){
            throw new ArgumentException($"Acquisition failed    /    Wide {wide:F3}    •    Channel {weak.Value:F3} below 0.350    •    Check signal, offset and reference.");
        }
        // Refine the small residual offset using adjacent repeats, with coarse phase unwrapping.
        double hz=fit.Hz;
        if(frames>1){
            Complex cross=0;
            for(int frame=1;frame<frames;frame++){
                cancel.ThrowIfCancellationRequested();var next=Channel(frame);
                for(int i=0;i<N;i++)cross+=next[i]*Complex.Conjugate(spectrum[i]);
                spectrum=next;
            }
            double bin=rate/(double)N;
            double fine=cross.Phase*bin/Math.Tau;
            hz=fine+bin*Math.Round((hz-fine)/bin);
        }
        int lag=fit.Delay;
        int origin=(int)Math.Ceiling((10*period-lag)/period);
        int length=count-22;
        var truth=Enumerable.Range(0,length).Select(i=>symbols[(i+origin+count)%count]).ToArray();
        var stats=new Accumulator(w,truth[(pilot+5)..(length-5)],frames,copies);
        for(int frame=0;frame<frames;frame++){
            cancel.ThrowIfCancellationRequested();
            var z=new Complex[N];
            for(int i=0;i<N;i++){
                int k=2*(frame*N+i);
                z[i]=new Complex(input.Data[k],input.Data[k+1])*Complex.FromPolarCoordinates(1,-Math.Tau*(offset+hz)*i/rate);
            }
            Dsp.Fft(z);
            for(int i=0;i<N;i++){
                double f=Math.Min(i,N-i)/(double)count;
                z[i]*=Math.Cos(Math.PI*.5*Math.Clamp((f-.5*(1-alpha))/alpha,0,1));
            }
            Dsp.Fft(z,true);
            Complex At(double j,double shift){
                double t=lag+(origin+j)*period+shift;
                int k=(int)t;return z[k]+(z[k+1]-z[k])*(t-k);
            }
            double best=-1,timing=0;
            for(int q=-8;q<=8;q++){
                double shift=q/8.0,xx=0,yy=0;
                Complex dot=0;
                for(int j=0;j<pilot;j++){
                    var x=At(j,shift);
                    dot+=Complex.Conjugate(x)*truth[j];xx+=Power(x);yy+=Power(truth[j]);
                }
                double rho=dot.Magnitude/Math.Sqrt(xx*yy);
                if(rho>best){best=rho;timing=shift;}
            }
            if(best<.65)throw new ArgumentException($"Wide {wide:F3}    •    Channel {fit.Correlation:F3}    •    Pilot {Math.Max(0,best):F3} below 0.65 in block {frame+1}.");
            lockMin=Math.Min(lockMin,best);
            var samples=Enumerable.Range(0,length).Select(j=>At(j,timing)).ToArray();
            var scalar=Train(samples,truth,pilot,1);
            var taps=equalize?Train(samples,truth,pilot,5):scalar;
            Complex Filter(double j){
                Complex v=0;
                for(int k=0;k<taps.Length;k++)v+=taps[k]*At(j+k-taps.Length/2,timing);
                return v;
            }
            for(int j=pilot+5;j<length-5;j++){
                stats.Push(frame,j-pilot-5,samples[j]*scalar[0],Filter(j));
                if(eyes.Count<120)eyes.Add(Enumerable.Range(-32,65).Select(k=>Filter(j+k/32.0)).ToArray());
            }
        }
        var result=stats.Finish(input.Data);
        var final=result.Selected;
        return new(input,final.Total,final.Errors,final.Total*Bits(w),final.BitErrors,final.Evm,lag,hz,fit.Phase,lockMin,final.Points.ToArray(),final.Bad.ToArray(),eyes.ToArray(),wide,fit.Correlation){Stats=result};
    }
}
