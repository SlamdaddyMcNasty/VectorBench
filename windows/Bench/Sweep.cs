using System.Numerics;
namespace VectorBench;

internal sealed class Sweep
{
    const int N=Signals.Size;
    sealed class Slice(int number,Step step,long start,int pairs){
        public int Number=number;
        public Step Step=step;
        public long Start=start;
        public byte[] Bytes=new byte[2*pairs];
        public int Written;
    }
    readonly List<Slice> windows=[];
    readonly int rate;
    public Sweep(RadioPlan tx,int depth=8){
        rate=tx.Rate;
        int number=0;
        foreach(var segment in tx.Spans){
            if(segment.Source is not Step step)continue;
            number++;
            if(!Decisions.Modes.Contains(step.Wave)||windows.Count>=12)continue;
            int pairs=(int)Math.Min(depth,(segment.End-segment.Start)/N)*N;
            windows.Add(new(number,step,segment.Start+(segment.End-segment.Start-pairs)/2,pairs));
        }
    }
    public void Collect(long start,byte[] buffer,int pairs){
        foreach(var slot in windows){
            long first=Math.Max(start,slot.Start),end=Math.Min(start+pairs,slot.Start+slot.Bytes.Length/2);
            if(end<=first)continue;
            int bytes=2*(int)(end-first);
            Buffer.BlockCopy(buffer,2*(int)(first-start),slot.Bytes,2*(int)(first-slot.Start),bytes);
            slot.Written+=bytes;
        }
    }
    public CheckInput[] Finish()=>windows.Select(slot=>{
        var data=new float[slot.Written==slot.Bytes.Length?slot.Written:0];
        for(int i=0;i<data.Length;i++)data[i]=unchecked((sbyte)slot.Bytes[i])/128f;
        return new CheckInput(slot.Number,slot.Step,rate,data,"Paired capture");
    }).ToArray();

    public static CheckInput[] Demo(int frames=2){
        var rng=new Random(88);
        return Decisions.Modes.Select((w,k)=>{
            var step=new Step(w,1000,-500000,.25,new());
            var tx=Signals.Generate(w,8000000,step.Offset,step.Peak,step.Signal);
            var data=new float[2*frames*N];
            for(int j=0;j<data.Length/2;j++){
                int i=2*((j+N-91)%N);
                var v=new Complex(tx[i],tx[i+1])*Complex.FromPolarCoordinates(.8,.47+Math.Tau*12*j/8000000);
                double Noise()=>.012*Math.Sqrt(-2*Math.Log(1-rng.NextDouble()))*Math.Cos(Math.Tau*rng.NextDouble());
                data[2*j]=(float)(v.Real+Noise());data[2*j+1]=(float)(v.Imaginary+Noise());
            }
            return new CheckInput(k+1,step,8000000,data,"Simulation");
        }).ToArray();
    }
    public static void Test(){
        var full=Demo(32)[4];
        foreach(int k in new[]{16,32}){
            var result=Verification.Run(full,false,k);
            if(result.Total!=1504*32/k||result.Stats.I.Sum()!=32*N||result.Stats.Q.Sum()!=32*N||
               result.Stats.Varying==null||result.Evm>=result.Stats.Baseline.Evm)
                throw new Exception($"Combining {k}");
        }
        try{Verification.Run(full with{Data=full.Data[..(16*N)]},false,16);throw new Exception("Short capture accepted");}
        catch(ArgumentException ex) when(ex.Message.StartsWith("Need ")){}
        foreach(var x in Demo()){
            var r=Verification.Run(x,false);
            if(r.Delay!=91||Math.Abs(r.Hz-12)>3||r.Evm>.12||r.Total!=3008||x.Step.Wave==Wave.QAM256&&r.Errors==0)
                throw new Exception($"Simulated {x.Step.Wave} {r}");
            var step=x.Step with{Signal=new(Seed:601)};
            var clean=Signals.Generate(step.Wave,x.Rate,step.Offset,step.Peak,step.Signal);
            var y=x with{Step=step,Data=clean};
            var good=Verification.Run(y,true);
            if(step.Wave is Wave.BPSK or Wave.QPSK){
                // Include a large DC term outside the -500 kHz channel and reproduce the reported wideband score.
                const double target=.269;
                double dc=Math.Sqrt(clean.Sum(v=>(double)v*v)/N*(1/(target*target)-1));
                var biased=clean.Select((v,i)=>(float)(v+(i%2==0?dc:0))).ToArray();
                var recovered=Verification.Run(y with{Data=biased},false);
                if(Math.Abs(recovered.Wide-target)>.002||recovered.Channel<.99||recovered.Errors!=0)
                    throw new Exception($"Channel acquisition {step.Wave} {recovered}");
                var rng=new Random(101);
                var noise=clean.Select(_=>(float)(rng.NextDouble()-.5)).ToArray();
                try{
                    Verification.Run(y with{Data=noise},false);
                    throw new Exception("Noise-only capture locked");
                }catch(WeakCorrelation){}
                catch(ArgumentException ex) when(ex.Message.StartsWith("Acquisition failed")){}
            }
            if(good.Errors!=0||good.Evm>.035)throw new Exception($"Clean {good}");
            if(step.Wave==Wave.QAM64){
                var echo=clean.Select((v,i)=>v+.24f*clean[(i+clean.Length-64)%clean.Length]).ToArray();
                var impaired=y with{Data=echo};
                var raw=Verification.Run(impaired,false);
                var eq=Verification.Run(impaired,true);
                if(raw.Errors==0||eq.Errors>=raw.Errors||eq.Evm>=raw.Evm*.5)
                    throw new Exception("Equalizer did not reduce symbol-spaced echo");
            }
            if(step.Wave==Wave.BPSK){
                for(int j=2*(1100*32-16);j<2*(1100*32+16);j++)clean[j]*=-1;
                var flipped=Verification.Run(y,false);
                if(flipped.WrongBits!=1||flipped.Errors!=1)throw new Exception($"Bit inversion {flipped}");
            }
        }
        var track=new Track(Decisions.Modes.Select(w=>new Step(w,100,-500000,.25,new())).ToList());
        var plan=new RadioPlan("sim",8000000,915000000,0,false,0,1,new Session([track,track]).Transmission(0,false),new());
        var sweep=new Sweep(plan);
        var bytes=Enumerable.Repeat((byte)128,200002).ToArray();
        for(int j=0;j<4800000;j+=100001)sweep.Collect(j,bytes,100001);
        var all=sweep.Finish();
        if(all.Length!=6||all.Any(x=>x.Data.Length!=16*N||x.Data.Any(v=>v!=-1)))throw new Exception("Sweep boundaries");
        // Exercise the actual signed CS8 recording path with a delayed, phase-rotated reference.
        var real=new Sweep(plan);
        var receiver=new Receiver(24,24,4800000){ObserveBlock=real.Collect};
        using var sink=new Recording(receiver);
        foreach(var segment in plan.Spans){
            var step=segment.Source!;
            var iq=Signals.Generate(step.Wave,plan.Rate,step.Offset,step.Peak,step.Signal);
            int sent=0;
            while(sent<800000){
                int count=Math.Min(111113,800000-sent);
                for(int j=0;j<count;j++){
                    int k=2*((sent+j+N-13)%N);
                    sink.Buffer[2*j]=unchecked((byte)(int)Math.Round(-iq[k+1]*128));
                    sink.Buffer[2*j+1]=unchecked((byte)(int)Math.Round(iq[k]*128));
                }
                sink.Append(count);sent+=count;
            }
        }
        foreach(var x in real.Finish()){
            var r=Verification.Run(x,false);
            if(r.Errors!=0||r.Total!=12032||r.Delay!=13-400000%N)
                throw new Exception($"CS8 sweep recovery {r}");
        }
        try{
            var x=real.Finish()[4];
            Verification.Run(x with{Step=x.Step with{Signal=new(Seed:43)}},false);
            throw new Exception("Incorrect seed acquired");
        }catch(ArgumentException){}
    }
}
