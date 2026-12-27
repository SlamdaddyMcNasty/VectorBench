using System.Text.Json;
using System.Text.Json.Serialization;

namespace VectorBench;
public record Step(Wave Wave,decimal Ms,double Offset,double Peak,SignalSettings Signal);
public enum DelayUnit { Samples, ns, µs }
public record Track(List<Step> Steps,int Rate=8000000,long LO=915000000,int Gain=0,
    string Serial="",bool Enabled=false,bool Mute=false,decimal Delay=0,DelayUnit Unit=DelayUnit.Samples)
{
    public long Lead => checked((long)Math.Round(Unit switch {
        DelayUnit.ns=>Delay*Rate/1e9m,DelayUnit.µs=>Delay*Rate/1e6m,_=>Delay
    },MidpointRounding.AwayFromZero));
    public decimal LeadMs=>Lead*1000m/Rate;
    public decimal Duration=>LeadMs+Steps.Sum(s=>s.Ms);
}
public record HardwareOptions(int Mode,double RxSeconds,bool Match,int LnaA,int LnaB,int VgaA,int VgaB);
public record Session(Track[] Tracks,bool Sync=false,int Cycles=1,int Timeout=10,int Version=6,HardwareOptions? Hardware=null)
{
    public static readonly int[] Rates=[8000000,10000000,12500000,16000000,20000000];
    static readonly JsonSerializerOptions Json=new(){WriteIndented=true,Converters={new JsonStringEnumConverter()}};
    public string Encode()=>JsonSerializer.Serialize(this,Json);
    public static Session Decode(string data)
    {
        var p=JsonSerializer.Deserialize<Session>(data,Json)??throw new ArgumentException("Empty project");
        if(p.Version is 4 or 5)p=p with {Version=6};
        p.Compile();
        return p;
    }
    public decimal Total=>Tracks.Max(t=>t.Duration);
    public SpanInfo[] Transmission(int lane,bool dual){
        var plan=Compile()[lane];
        // Remove only compiler-generated trailing padding, preserving explicit Idle and delay.
        return !dual&&plan[^1].Source==null?plan[..^1]:plan;
    }
    public SpanInfo[][] Compile()
    {
        if(Version!=6 || Tracks is not {Length:2} || Cycles is <0 or >100000 || Timeout is <0 or >86400)
            throw new ArgumentException("Invalid project, cycle count or timer.");
        if(Hardware is {} h&&(h.Mode is <0 or >8||h.RxSeconds is <0 or >86400||
            h.LnaA is <0 or >5||h.LnaB is <0 or >5||h.VgaA is <0 or >31||h.VgaB is <0 or >31))
            throw new ArgumentException("Invalid hardware preset.");
        foreach(var t in Tracks)
        {
            if(t==null||t.Steps is not {Count:>0 and <=256} || !Rates.Contains(t.Rate) ||
                t.LO is <1000000 or >6000000000 || t.Gain is <0 or >47 || t.Serial==null ||
                !Enum.IsDefined(t.Unit)||t.Delay<0||t.Lead>3600L*t.Rate ||
                (t.Unit==DelayUnit.Samples && t.Delay!=decimal.Truncate(t.Delay)))
                throw new ArgumentException("Check rate, LO (1–6000 MHz), VGA (0–47), delay (0–1 hour, whole samples) and 1–256 steps.");
            foreach(var s in t.Steps)
                if(s==null||s.Signal==null||!Enum.IsDefined(s.Wave)||s.Ms is <.001m or >3600000m ||
                   !(Math.Abs(s.Offset)<=t.Rate*.4)||!(s.Peak>0&&s.Peak<=1))
                    throw new ArgumentException("Use 0.001–3600000 ms, offset within ±40% of rate and peak above 0 through 1.");
        }
        if(Tracks.Sum(t=>t.Steps.Sum(s=>(long)(s.Signal.Extra?.File?.Length??0)))>60000000)
            throw new ArgumentException("Embedded IQ exceeds the project limit.");
        decimal total=Total;
        return Tracks.Select(t=>{
            var spans=new List<SpanInfo>();
            long at=0;
            void Add(long end,Step? s)
            {
                if(end<=at)return;
                spans.Add(new SpanInfo(s?.Wave??Wave.Idle,at,end){Source=s});
                at=end;
            }
            Add(t.Lead,null);
            decimal ms=0;
            long Count(decimal value)=>(long)Math.Round(value*t.Rate/1000,MidpointRounding.AwayFromZero);
            foreach(var step in t.Steps)Add(t.Lead+Count(ms+=step.Ms),step);
            Add(Count(total),null);
            return spans.ToArray();
        }).ToArray();
    }
    public static void Test()
    {
        Step x=new(Wave.CW,1,125000,.5,new());
        var p=new Session([new([x,x with {Peak=.25}]),new([x],Delay:187.5m,Unit:DelayUnit.ns,Mute:true)]);
        var q=Decode(p.Encode());
        var spans=q.Compile();
        if(q.Encode()!=p.Encode()||spans[1][0].End!=2||spans[1][1].End!=8002||spans[1][2].End!=16000||
            spans[0][1].Source!.Peak!=.25|| (q.Tracks[0] with {Delay=1,Unit=DelayUnit.µs}).Lead!=8)
            throw new Exception("Project or timing regression");
    }
}
