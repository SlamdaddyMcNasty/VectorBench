using VectorBench;
using System.Runtime.InteropServices;

if(args.SequenceEqual(new[]{"--probe"}))
{
    var dll=HackRF.FindLibrary()??throw new FileNotFoundException("No Radioconda DLL");
    var probe=HackRF.Scan(dll);
    Console.WriteLine($"libhackrf {probe.Release}, detected {probe.Serials.Length} HackRF One device(s). Enumeration only.");
    return;
}

string mock=Path.Combine(AppContext.BaseDirectory,"Mock.dll");
var lib=NativeLibrary.Load(mock);
var closed=Marshal.GetDelegateForFunctionPointer<Closed>(NativeLibrary.GetExport(lib,"mock_closed"));
var result=HackRF.Scan(mock);
if(result.Release!="VectorBench test fixture" || !result.Serials.SequenceEqual(new[]{"TEST-A","TEST-B"}))
    throw new Exception("Refusing to run with anything other than the mock driver.");
var clips=new[]{new Clip(Wave.QPSK,Wave.FM,1),new Clip(Wave.Idle,Wave.CW,2)};
RadioPlan Plan(string serial,int rate)=>new(serial,rate,915000000,9,true,125000,.75,
    Timeline.Compile(clips,rate,serial=="TEST-B"),new());
var a=Plan("TEST-A",8000000);
var b=Plan("TEST-B",10000000);
long samples=0;
HackRF.Run([a,b],2,CancellationToken.None,n=>samples=n);
if(samples!=108000 || closed()!=1)throw new Exception("Dual-lane count or cleanup");
try { HackRF.Run([a,a],1,CancellationToken.None,_=>{});throw new Exception("Duplicate serial accepted"); }
catch(ArgumentException){}
try { HackRF.Run([a,b with {Gain=3}],1,CancellationToken.None,_=>{});throw new Exception("Start failure missed"); }
catch(InvalidOperationException e) when(e.Message.Contains("Start TX")){}
if(closed()!=1)throw new Exception("Failed start left open device");
using var stop=new CancellationTokenSource(2000);
HackRF.Run([a,b],0,stop.Token,_=>stop.Cancel());
if(closed()!=1)throw new Exception("Cancellation cleanup");
Console.WriteLine("Mock driver passed: enumeration, serial selection, two rates, repeat count, partial start failure and cancellation.");
var starts=Marshal.GetDelegateForFunctionPointer<Closed>(NativeLibrary.GetExport(lib,"mock_starts"));
var follower=Plan("TEST-B",8000000);
int prior=starts();
HackRF.Run([a,follower],1,CancellationToken.None,_=>{},true,true);
try { HackRF.Run([follower,a],1,CancellationToken.None,_=>{},true);throw new Exception("Missing clock accepted"); }
catch(InvalidOperationException e) when(e.Message.Contains("No clock")){}
try { HackRF.Run([a,b],1,CancellationToken.None,_=>{},true);throw new Exception("Mixed rates accepted"); }
catch(ArgumentException){}
if(starts()!=prior||closed()!=1)throw new Exception("Clock preflight started TX or leaked state");
using var abort=new CancellationTokenSource();
try {
    HackRF.Run([a,follower],1,abort.Token,_=>{},true,false,msg=>{if(msg.StartsWith("B armed"))abort.Cancel();});
    throw new Exception("Abort ignored");
} catch(OperationCanceledException){}
if(starts()!=prior+1||closed()!=1)throw new Exception("Arm cancellation failed");
HackRF.Run([a,follower],2,CancellationToken.None,n=>samples=n,true);
if(samples!=96000||starts()!=prior+3||closed()!=1)throw new Exception("Clocked playback failed");
Console.WriteLine("Passed clock-only check, missing clock, unequal rates, armed cancellation, follower-first start and cleanup.");
Step pulse=new(Wave.CW,1,125000,.25,new());
var timed=new Session([new([pulse,pulse with {Peak=.75,Offset=-125000}]),new([pulse],Delay:25,Unit:DelayUnit.µs)]);
var timeline=timed.Compile();
ulong queuedA=0,queuedB=0;
HackRF.Run([a with {Spans=timeline[0]},follower with {Spans=timeline[1],Mute=true}],2,
    CancellationToken.None,_=>{},true,counters:(x,y)=>{queuedA=x;queuedB=y;});
if(queuedA!=32000||queuedB!=32000||closed()!=1)throw new Exception("Independent timelines lost alignment");
Console.WriteLine("Passed independent tracks, sample delay, idle padding, muted follower and paired counters.");
var rx=new Receiver(16,12,5);
var receiving=follower with {Rx=rx};
foreach(var pair in new[]{new[]{receiving},new[]{a,receiving}}){
    int initial=starts();
    long seen=0;
    rx.ObserveBlock=(offset,buffer,pairs)=>{
        if(offset!=seen||buffer.Length<2*pairs)throw new Exception("Sweep capture index");
        seen+=pairs;
    };
    HackRF.Run(pair,1,CancellationToken.None,_=>{},pair.Length==2);
    if(seen!=5)throw new Exception("Partial sweep capture");
    if(starts()!=initial+pair.Length-1||closed()!=1||!rx.Data.SequenceEqual(new float[]{-1,127/128f,0,.5f,-1/128f,.25f,-1,127/128f,0,.5f}))
        throw new Exception("Capture order, bounds, gain or cleanup");
}
Console.WriteLine("RX-only and triggered TX/RX passed, including signed IQ and partial final transfers.");
if(timed.Transmission(1,false)[^1].End!=8200||timed.Transmission(1,true)[^1].End!=16000)
    throw new Exception("Single TX padded to disabled lane");
var rxA=a with { Rx=new Receiver(16,12,5) };
var rxB=follower with { Rx=new Receiver(16,12,5) };
foreach(var pair in new[]{new[]{a},new[]{b},new[]{rxA},new[]{rxB},new[]{rxA,rxB},new[]{rxA,follower},new[]{a,rxB},new[]{a,follower}}){
    Meter[]? meters=null;
    HackRF.Run(pair,1,CancellationToken.None,_=>{},pair.Length==2,control:new Transport{Update=(_,m)=>meters=m});
    if(meters==null||meters.Any(m=>!m.Done||m.Shortfalls!=7)||closed()!=1)throw new Exception("Mode or diagnostics failed");
}
var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".cs8");
try{
    var ctrl=new Transport{TxSeconds=.09};
    int polls=0;
    HackRF.Run([a,rxB with {Rx=new Receiver(16,12,5,file)}],0,CancellationToken.None,_=>polls++,true,control:ctrl);
    if(polls<2||!File.ReadAllBytes(file).SequenceEqual(new byte[]{128,127,0,64,255,32,128,127,0,64}))throw new Exception("RX prematurely ended TX or disk mismatch");
    try{HackRF.Run([rxB with {Rx=new Receiver(16,12,5,file)}],0,CancellationToken.None,_=>{});throw new Exception("Overwrote recording");}
    catch(IOException){}
}finally{File.Delete(file);}
foreach(bool txFirst in new[]{true,false}){
    var ctrl=new Transport();int polls=0;
    var openRx=new Receiver(16,12,0);
    HackRF.Run([a,rxB with {Rx=openRx}],0,CancellationToken.None,_=>{
        polls++;if(txFirst||polls>=3)ctrl.StopTx=true;if(!txFirst||polls>=3)ctrl.StopRx=true;
    },true,control:ctrl);
    if(polls!=4||openRx.Data.Length!=12||closed()!=1)throw new Exception("Independent stops");
}
Console.WriteLine("All six modes passed including reversed lanes, independent timers/stops, shortfalls, recording and overwrite protection.");
var extended=new Receiver(24,12,140*131072+25,file);
try{
    var requested=new Transport{SampleTrial=true};
    int trialLength=0;
    requested.Update=(_,ms)=>trialLength=Math.Max(trialLength,ms[0].Trial?.Length??0);
    HackRF.Run([rxB with {Rx=extended}],0,CancellationToken.None,_=>{},control:requested);
    if(trialLength!=6*Signals.Size)throw new Exception("Gain sweep sample request");
    if(extended.Data.Length!=33554432||extended.Data[0]!=12/128f||extended.Data[^1]!=-116/128f||
        extended.Received!=extended.Count||extended.Lost!=0||closed()!=1)throw new Exception("Recent IQ retained incorrectly");
    using var recorded=File.OpenRead(file);
    if(recorded.Length!=extended.Count*2)throw new Exception("Disk write length");
    var bytes=new byte[262144];
    for(int j=0;j<=140;j++){
        int size=j==140?50:bytes.Length;
        recorded.ReadExactly(bytes,0,size);
        if(bytes.AsSpan(0,size).ContainsAnyExcept((byte)j))throw new Exception("Missing or reordered block "+j);
    }
}finally{File.Delete(file);}
Console.WriteLine("Threaded recording passed 18,350,105 IQ pairs including repeated wraps and partial final transfer.");
var gains=new Transport();
Gain? applied=null;
int updates=0;
gains.Update=(_,ms)=>applied=ms[0].Applied;
HackRF.Run([rxB with {Rx=new Receiver(16,12,0)}],0,CancellationToken.None,_=>{
    if(++updates==1)gains.SetGain(0,new(16,24));
    if(updates==4)gains.StopRx=true;
},control:gains);
if(applied!=new Gain(16,24)||closed()!=1)throw new Exception("Live gain failed");
var baseline=new Gain(24,24);
if(baseline.Adjust(.5,false)!=baseline||baseline.Adjust(.1,false)!=new Gain(32,24)||
   baseline.Adjust(.999,true)!=new Gain(24,18))throw new Exception("Gain adjustment");
try{gains.SetGain(0,new(24,25));throw new Exception("Invalid live gain");}catch(ArgumentException){}
Console.WriteLine("Live gain command, manual step limits and automatic gain response passed.");
delegate int Closed();
