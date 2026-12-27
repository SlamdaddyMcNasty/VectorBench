

namespace VectorBench;

public enum Wave { Idle, CW, QPSK, FM, Chirp, AM, PM, DSB_SC, USB, LSB, BPSK, QAM16, QAM64,
    OOK, ASK4, DBPSK, DQPSK, PSK8, PSK16, QAM256, FSK2, FSK4, FSK8, MSK, PSK32, QAM1024,
    GMSK, OFDM_QPSK, OFDM_QAM16, Pulse, Multitone, IQ_File }
public sealed record Clip(Wave A, Wave B, decimal Milliseconds);
public sealed record SpanInfo(Wave Wave, long Start, long End) { public Step? Source {get;init;} }

public static class Timeline
{
    // Round absolute endpoints, never each segment independently.
    public static SpanInfo[] Compile(IEnumerable<Clip> clips, int rate, bool second)
    {
        if (rate < 1_000_000) throw new ArgumentOutOfRangeException(nameof(rate));
        decimal elapsed = 0;
        long start = 0;
        var result = new List<SpanInfo>();
        foreach (var clip in clips)
        {
            if (clip.Milliseconds is < .001m or > 3_600_000m)
                throw new ArgumentException("Choose 0.001 to 3,600,000 ms per step.");
            elapsed += clip.Milliseconds;
            long end = checked((long)decimal.Round(elapsed * rate / 1000, 0, MidpointRounding.AwayFromZero));
            result.Add(new(second ? clip.B : clip.A, start, end));
            start = end;
        }
        if (result.Count == 0) throw new ArgumentException("Add a step.");
        return result.ToArray();
    }

    public static float[] Block(Wave wave, int rate, long first, int count, double hz, double level)
    {
        if (count is < 1 or > 1048576 || first<0) throw new ArgumentOutOfRangeException();
        var samples=Signals.Generate(wave,rate,hz,level,new());
        var result=new float[2*count];
        for(int j=0;j<count;j++){
            int k=(int)((first%Signals.Size+j)%Signals.Size);
            result[2*j]=samples[2*k];
            result[2*j+1]=samples[2*k+1];
        }
        return result;
    }

    // Read a bounded block anywhere in one pass, including across clip boundaries.
    public static float[] Read(SpanInfo[] plan, int rate, long start, int count, double hz, double level)
    {
        if (count is < 1 or > 1048576 || start < 0 || plan.Length == 0 || start > plan[^1].End-count)
            throw new ArgumentOutOfRangeException(nameof(start));
        var output = new float[count*2];
        int copied = 0;
        foreach (var clip in plan)
        {
            if (clip.End <= start) continue;
            int take = (int)Math.Min(count-copied,clip.End-start);
            var pair = Block(clip.Wave,rate,start-clip.Start,take,hz,level);
            pair.CopyTo(output,copied*2);
            start+=take;
            copied+=take;
            if (copied==count) break;
        }
        return output;
    }

    public static void Test()
    {
        var demo = new Clip[] { new(Wave.CW, Wave.Idle, 2000), new(Wave.QPSK,Wave.FM,3000),
            new(Wave.FM,Wave.CW,3000), new(Wave.Chirp,Wave.QPSK,2000) };
        if (!Compile(demo,8_000_000,false).Select(s=>s.End).SequenceEqual(
            new long[] {16_000_000,40_000_000,64_000_000,80_000_000}))
            throw new Exception("1.4 sequence timing regression");
        if (!Compile(demo,10_000_000,true).Select(s=>s.End).SequenceEqual(
            new long[] {20_000_000,50_000_000,80_000_000,100_000_000}))
            throw new Exception("Second lane timing regression");
        var transition=Read(Compile(demo,10_000_000,true),10_000_000,19_999_987,128,0,.75);
        if (transition.Take(26).Any(x=>x!=0) || transition[26]!=.75f)
            throw new Exception("Unexpected sample at idle-to-FM boundary");
        var quarter=Block(Wave.CW,8_000_000,0,4,2_000_000,1);
        if (quarter[0]!=1 || quarter[3]!=1 || quarter[4]!=-1 || quarter[7]!=-1)
            throw new Exception("IQ order or sign error");
        var clips = Enumerable.Repeat(new Clip(Wave.FM,Wave.Chirp,.00125m),10000).ToArray();
        foreach (int rate in new[]{8_000_000,10_000_000,12_500_000,20_000_000})
        {
            var plan = Compile(clips,rate,true);
            for(int j=0;j<plan.Length;j++)
                if(Math.Abs(plan[j].End - (j+1)*.00125m*rate/1000)>.5m)
                    throw new Exception("Absolute timing drift");
            if (plan[^1].End != rate / 80 || plan[1].Start != plan[0].End || plan[0].Wave != Wave.Chirp)
                throw new Exception("Timeline error");
            foreach (Wave wave in new[]{Wave.CW,Wave.FM,Wave.Chirp,Wave.Idle,Wave.QPSK})
            {
                var whole=Block(wave,rate,0,4096,150000,.75);
                var split=Block(wave,rate,0,137,150000,.75).Concat(Block(wave,rate,137,3959,150000,.75));
                if (!whole.SequenceEqual(split)) throw new Exception("Block boundary error");
                for(int i=0;i<whole.Length;i+=2)
                    if (!(Math.Abs(whole[i]*whole[i]+whole[i+1]*whole[i+1]-(wave==Wave.Idle?0:.5625))<1e-6 || wave==Wave.QPSK))
                        throw new Exception("IQ level error");
            }
        }
    }
}
