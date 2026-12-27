using System.Numerics;
namespace VectorBench;

internal sealed class WeakCorrelation(double rho) : ArgumentException($"Weak correlation ({rho:F3}). Check the TX step, capture start and shared clock.")
{
    public double Value=>rho;
}

internal record Comparison(int Delay,double Hz,double Phase,double Correlation,double Residual,double Gain,Complex[] Reference,Complex[] Corrected)
{
    static double P(Complex v)=>v.Real*v.Real+v.Imaginary*v.Imaginary;
    public static Comparison Measure(float[] tx,float[] rx,int rate){
        int n=Signals.Size;
        if(tx.Length!=2*n||rx.Length!=2*n)throw new ArgumentException("Select a 65,536-pair periodic reference and capture.");
        Complex[] Read(float[] x)=>Enumerable.Range(0,n).Select(i=>new Complex(x[2*i],x[2*i+1])).ToArray();
        var x=Read(tx);var y=Read(rx);
        double xx=x.Sum(P),yy=y.Sum(P);
        if(xx<1e-10||yy<1e-10)throw new ArgumentException("No signal energy for comparison.");
        var a=x.ToArray();var b=y.ToArray();
        Dsp.Fft(a);Dsp.Fft(b);
        for(int i=0;i<n;i++)b[i]*=Complex.Conjugate(a[i]);
        Dsp.Fft(b,true);
        int lag=Enumerable.Range(0,n).MaxBy(i=>P(b[i]));
        // Track relative phase between adjacent coherent blocks after circular alignment.
        Complex slope=0,prev=0;
        const int block=2048;
        for(int j=0;j<n;j+=block){
            Complex s=0;
            for(int k=j;k<j+block;k++)s+=y[k]*Complex.Conjugate(x[(k-lag+n)%n]);
            slope+=s*Complex.Conjugate(prev);prev=s;
        }
        double omega=slope.Phase/block;
        Complex dot=0;
        for(int i=0;i<n;i++){
            a[i]=x[(i-lag+n)%n];b[i]=y[i]*Complex.FromPolarCoordinates(1,-omega*i);
            dot+=b[i]*Complex.Conjugate(a[i]);
        }
        double rho=Math.Min(1,dot.Magnitude/Math.Sqrt(xx*yy));
        if(rho<.35)throw new WeakCorrelation(rho);
        var gain=dot/xx;
        double error=0;
        for(int i=0;i<n;i++){b[i]/=gain;error+=P(b[i]-a[i]);}
        return new(lag>n/2?lag-n:lag,omega*rate/Math.Tau,gain.Phase*180/Math.PI,rho,Math.Sqrt(error/xx),gain.Magnitude,a,b);
    }
    public static void Test(){
        var tx=Signals.Generate(Wave.QPSK,8000000,-500000,.25,new());
        var rx=new float[tx.Length];
        for(int i=0;i<tx.Length/2;i++){
            int j=2*((i+Signals.Size-91)%Signals.Size);
            var z=new Complex(tx[j],tx[j+1])*Complex.FromPolarCoordinates(.29,.3+Math.Tau*12*i/8000000);
            rx[2*i]=(float)z.Real;rx[2*i+1]=(float)z.Imaginary;
        }
        var r=Measure(tx,rx,8000000);
        if(r.Delay!=91||Math.Abs(r.Hz-12)>.15||Math.Abs(r.Phase-17.19)>.3||r.Residual>.01||r.Correlation<.999)
            throw new Exception($"Correlation fit {r}");
    }
}
