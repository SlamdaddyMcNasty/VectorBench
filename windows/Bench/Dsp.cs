using System.Numerics;
using System.Globalization;
using System.IO;
namespace VectorBench;

public record Extras(double BT=.3,int Fft=256,int Carriers=48,int Cp=32,double Period=128,double Width=32,
    double Rise=2,double Fall=2,string Tones="-200 1 0; 0 0.5 90; 200 1 0",string? File=null,
    double Start=1,double End=1,double From=0,double To=0,double Drift=0,double Snr=0,
    double Gain=0,double Phase=0,double DcI=0,double DcQ=0,double Noise=0);

public static class Dsp
{
    public static float[] Window(float[] data,int start=0)
    {
        if(data.Length==2*Signals.Size&&start==0)return data;
        var frame=new float[Signals.Size*2];
        for(int j=0;j<frame.Length;j++)frame[j]=data[(start*2+j)%data.Length];
        return frame;
    }
    public static void Fft(Complex[] a,bool inverse=false)
    {
        int n=a.Length;
        for(int i=1,j=0;i<n;i++){
            int k=n/2;
            for(; (j&k)!=0;k/=2)j^=k;
            j^=k;
            if(i<j)(a[i],a[j])=(a[j],a[i]);
        }
        for(int len=2;len<=n;len*=2){
            Complex step=Complex.FromPolarCoordinates(1,(inverse?1:-1)*Math.Tau/len);
            for(int i=0;i<n;i+=len){
                Complex z=1;
                for(int j=0;j<len/2;j++){
                    var u=a[i+j];var v=z*a[i+j+len/2];
                    a[i+j]=u+v;a[i+j+len/2]=u-v;z*=step;
                }
            }
        }
        if(inverse)for(int i=0;i<n;i++)a[i]/=n;
    }
    public static IEnumerable<double[]> Rows(string text,int count)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>4096)throw new ArgumentException("Enter a nonempty list under 4096 characters.");
        foreach(var row in text.Split(';',StringSplitOptions.RemoveEmptyEntries)){
            var v=row.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).ToArray();
            if(v.Length!=count||!v.All(double.IsFinite))throw new ArgumentException($"Expected {count} finite values per row.");
            yield return v;
        }
    }
    public static float[] Create(Wave w,int rate,double offset,double peak,SignalSettings s)
    {
        var e=s.Extra??new();
        int n=Signals.Size;
        var rng=new Random((int)s.Seed);
        var a=new float[n*2];
        void Put(int j,Complex z){a[2*j]=(float)z.Real;a[2*j+1]=(float)z.Imaginary;}
        double edge=0;
        if(w==Wave.IQ_File){
            if(e.File==null||e.File.Length>11200000)throw new ArgumentException("Import an IQ file first.");
            var bytes=Convert.FromBase64String(e.File);
            if(bytes.Length is <8 or >8388608 || bytes.Length%8!=0)throw new ArgumentException("Invalid IQ length.");
            a=new float[bytes.Length/4];Buffer.BlockCopy(bytes,0,a,0,bytes.Length);
        }else if(w==Wave.Pulse){
            if(!(e.Period>=2e6/rate&&e.Period<=n*1e6/rate&&e.Width>=1e6/rate&&e.Width<=e.Period&&
                e.Rise>=0&&e.Fall>=0&&e.Rise+e.Fall<=e.Width))throw new ArgumentException("Check period, width and rise + fall. Period must fit in one table.");
            int period=(int)Math.Round(e.Period*rate/1e6);
            a=new float[2*(n/period)*period];
            for(int j=0;j<a.Length/2;j++){
                double t=(j%period)*1e6/rate;
                if(t<e.Width)a[2*j]=(float)(t<e.Rise?t/e.Rise:t>e.Width-e.Fall?(e.Width-t)/e.Fall:1);
            }
        }else if(w==Wave.Multitone){
            var tones=Rows(e.Tones,3).ToArray();
            if(tones.Length is <1 or >64)throw new ArgumentException("Choose 1–64 tones.");
            foreach(var v in tones){
                if(v[1]<0||v[1]>1000)throw new ArgumentException("Tone weights must be 0–1000.");
                double f=Math.Round(v[0]*1000*n/rate)/n;
                if(Math.Max(Math.Abs(offset+f*rate+e.From),Math.Abs(offset+f*rate+e.To+e.Drift*n/rate))>=.48*rate)throw new ArgumentException("Tone outside passband.");
                for(int j=0;j<n;j++){
                    double angle=Math.Tau*(j*f+v[2]/360);
                    a[2*j]+=(float)(v[1]*Math.Cos(angle));a[2*j+1]+=(float)(v[1]*Math.Sin(angle));
                }
            }
        }else if(w==Wave.GMSK){
            if(!(s.Baud>=4.0*rate/n&&s.Baud<=rate/3.0&&e.BT>=.1&&e.BT<=1))throw new ArgumentException("GMSK requires BT 0.1–1 and 4 or more symbols with at least 3 samples each.");
            int symbols=2*(int)Math.Round(s.Baud*n/rate/2);
            var bits=Enumerable.Range(0,symbols).Select(i=>i%2==0?1.0:-1.0).ToArray();
            rng.Shuffle(bits);
            double sigma=Math.Sqrt(Math.Log(2))*n/(Math.Tau*e.BT*symbols);
            var freq=new Complex[n];
            for(int j=0;j<n;j++)freq[j]=bits[(int)((long)j*symbols/n)];
            Fft(freq);
            for(int j=0;j<n;j++)freq[j]*=Math.Exp(-.5*Math.Pow(Math.Tau*sigma*Math.Min(j,n-j)/n,2));
            Fft(freq,true);
            double phase=0,mean=freq.Average(z=>z.Real);
            for(int j=0;j<n;j++){
                Put(j,Complex.FromPolarCoordinates(1,phase));
                phase+=Math.PI*.5*symbols/n*(freq[j].Real-mean);
            }
            edge=s.Baud;
        }else{
            int m=e.Fft;
            if(m is <32 or >4096 || (m&(m-1))!=0||e.Carriers<2||e.Carriers>=m||e.Carriers%2!=0||e.Cp<0||e.Cp>m)
                throw new ArgumentException("FFT 32–4096 (power of two), even active carriers below FFT, prefix 0–FFT.");
            edge=(e.Carriers/2+1.0)*rate/m;
            int k=w==Wave.OFDM_QPSK?2:4;
            a=new float[2*(n/(m+e.Cp))*(m+e.Cp)];
            for(int pos=0;pos<a.Length/2;pos+=m+e.Cp){
                var bins=new Complex[m];
                for(int j=-e.Carriers/2;j<=e.Carriers/2;j++)if(j!=0)
                    bins[(j+m)%m]=new Complex(2*rng.Next(k)-k+1,2*rng.Next(k)-k+1);
                Fft(bins,true);
                for(int j=-e.Cp;j<m;j++)Put(pos+j+e.Cp,bins[(j+m)%m]);
            }
        }
        if(Math.Max(Math.Abs(offset+e.From),Math.Abs(offset+e.To+e.Drift*a.Length/(2*rate)))+edge>=rate*.48)
            throw new ArgumentException("Reduce offset, sweep or occupied bandwidth.");
        Process(a,rate,offset,peak,s,offset);
        return a;
    }
    public static void Process(float[] a,int rate,double offset,double peak,SignalSettings s,double mix)
    {
        var e=s.Extra??new();
        int n=a.Length/2;
        if(!(peak>0&&peak<=1&&e.Start>=0&&e.End>=0&&Math.Max(e.Start,e.End)<=100&&
            Math.Abs(e.Gain)<=40&&Math.Abs(e.Phase)<=90&&Math.Abs(e.DcI)<=1&&Math.Abs(e.DcQ)<=1&&
            e.Noise>=0&&e.Noise<=180&&e.Snr>=0&&e.Snr<=160&&
            Math.Max(Math.Abs(offset+e.From),Math.Abs(offset+e.To+e.Drift*n/rate))<rate*.48))
            throw new ArgumentException("Check sweep endpoints, DC ±1, gain ±40 dB, phase ±90°, noise 0–180°, SNR 0–160.");
        var rng=new Random((int)s.Seed^971);
        double Gaussian()=>Math.Sqrt(-2*Math.Log(1-rng.NextDouble()))*Math.Cos(Math.Tau*rng.NextDouble());
        double angle=0,power=0,max=0,phi=e.Phase*Math.PI/180,g=Math.Pow(10,e.Gain/20);
        for(int j=0;j<a.Length;j+=2)max=Math.Max(max,Math.Sqrt((double)a[j]*a[j]+(double)a[j+1]*a[j+1]));
        if(!double.IsFinite(max))throw new ArgumentException("Invalid IQ samples.");
        if(max==0)max=1;
        for(int j=0;j<n;j++){
            double u=(double)j/Math.Max(1,n-1),scale=((1-u)*e.Start+u*e.End)/max;
            double ph=angle+(e.Noise==0?0:e.Noise*Math.PI/180*Gaussian());
            double x=a[j*2]*scale,y=a[j*2+1]*scale;
            double i=x*Math.Cos(ph)-y*Math.Sin(ph),q=y*Math.Cos(ph)+x*Math.Sin(ph);
            angle+=Math.Tau*(mix+e.From+(e.To-e.From)*u+e.Drift*j/rate)/rate;
            q=g*(Math.Cos(phi)*q+Math.Sin(phi)*i)+e.DcQ;i+=e.DcI;
            a[2*j]=(float)i;a[2*j+1]=(float)q;power+=i*i+q*q;
        }
        double sigma=e.Snr==0?0:Math.Sqrt(power/(2*n))*Math.Pow(10,-e.Snr/20);
        max=0;
        for(int j=0;j<a.Length;j+=2){
            if(sigma!=0){a[j]+=(float)(sigma*Gaussian());a[j+1]+=(float)(sigma*Gaussian());}
            max=Math.Max(max,Math.Sqrt(a[j]*a[j]+a[j+1]*a[j+1]));
        }
        if(!double.IsFinite(max))throw new ArgumentException("Invalid signal level.");
        if(max>0)for(int j=0;j<a.Length;j++)a[j]*=(float)(peak/max);
    }
    public static float[] Import(string path)
    {
        int bytes=Path.GetExtension(path).ToLowerInvariant() switch {".cs8"=>1,".cs16"=>2,".cf32"=>4,_=>throw new ArgumentException("Use .cs8, .cs16 or .cf32")};
        using var rd=new BinaryReader(File.OpenRead(path));
        long size=rd.BaseStream.Length;
        if(size==0||size%(2*bytes)!=0||size>2097152*bytes)throw new ArgumentException("Use 1–1,048,576 complete IQ pairs.");
        var a=new float[size/bytes];
        for(int j=0;j<a.Length;j++)a[j]=bytes switch {1=>rd.ReadSByte()/128f,2=>rd.ReadInt16()/32768f,_=>rd.ReadSingle()};
        if(!a.All(float.IsFinite))throw new ArgumentException("Nonfinite IQ data.");
        return a;
    }
    public static void Export(string path,float[] data)
    {
        var format=Path.GetExtension(path).ToLowerInvariant();
        if(format is not (".cs8" or ".cs16" or ".cf32"))throw new ArgumentException("Use .cs8, .cs16 or .cf32.");
        using var wr=new BinaryWriter(new BufferedStream(File.Create(path),65536));
        foreach(float v in data)switch(format){
            case ".cs8":wr.Write((sbyte)Math.Clamp(Math.Round(128*v),-128,127));break;
            case ".cs16":wr.Write((short)Math.Clamp(Math.Round(32768*v),-32768,32767));break;
            default:wr.Write(v);break;
        }
    }
}
