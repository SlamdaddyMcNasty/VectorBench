using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;


namespace VectorBench;

internal sealed record RadioPlan(string Serial, int Rate, long Frequency, int Gain, bool Amplifier,
    double Offset, double Level, SpanInfo[] Spans, SignalSettings Settings,bool Mute=false,Receiver? Rx=null);

internal static class HackRF
{
    const string Lib="VectorBench.libhackrf";
    static nint library;
    public static bool Loaded => library!=0;
    static readonly nint Engine=NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory,"Engine.dll"));
    static readonly nint Fill=NativeLibrary.GetExport(Engine,"stream_fill");
    static readonly nint Receive=NativeLibrary.GetExport(Engine,"capture_fill");
    [DllImport("Engine.dll")] static extern int capture_init(nint stream,long count);
    [DllImport("Engine.dll")] static extern int capture_read(nint stream,[Out] byte[] data,int count);
    [DllImport("Engine.dll")] static extern ulong capture_lost(nint stream);
    [DllImport(Lib,EntryPoint="hackrf_get_m0_state")] static extern int ReadM0(nint device,[Out] uint[] state);
    [DllImport(Lib)] static extern int hackrf_set_lna_gain(nint device,uint gain);
    [DllImport(Lib)] static extern int hackrf_set_vga_gain(nint device,uint gain);
    [DllImport(Lib)] static extern int hackrf_start_rx(nint device,nint callback,nint ctx);
    [DllImport(Lib)] static extern int hackrf_stop_rx(nint device);
    static readonly nint Flush=NativeLibrary.GetExport(Engine,"stream_flush");

    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint LoadLibraryExW(string path,nint file,uint flags);
    [DllImport("Engine.dll")] static extern nint stream_new(int cycles);
    [DllImport("Engine.dll")] static extern void stream_delete(nint stream);
    [DllImport("Engine.dll")] static extern void stream_mute(nint stream,int mute);
    [DllImport("Engine.dll")] static extern int stream_append(nint stream,float[] data,int samples,long duration);
    [DllImport("Engine.dll")] static extern int stream_status(nint stream,out ulong samples);
    [DllImport("Engine.dll")] static extern int stream_test();

    [StructLayout(LayoutKind.Sequential)]
    struct DeviceList { public nint Serials,BoardIds,Indices; public int Count; }

    [DllImport(Lib)] static extern int hackrf_init();
    [DllImport(Lib)] static extern int hackrf_exit();
    [DllImport(Lib)] static extern nint hackrf_library_release();
    [DllImport(Lib)] static extern nint hackrf_device_list();
    [DllImport(Lib)] static extern void hackrf_device_list_free(nint list);
    [DllImport(Lib)] static extern int hackrf_open_by_serial(string serial,out nint device);
    [DllImport(Lib)] static extern int hackrf_close(nint device);
    [DllImport(Lib)] static extern int hackrf_set_sample_rate(nint device,double rate);
    [DllImport(Lib)] static extern int hackrf_set_freq(nint device,ulong hz);
    [DllImport(Lib)] static extern int hackrf_set_amp_enable(nint device,byte on);
    [DllImport(Lib)] static extern int hackrf_set_antenna_enable(nint device,byte on);
    [DllImport(Lib)] static extern int hackrf_set_txvga_gain(nint device,uint gain);
    [DllImport(Lib)] static extern int hackrf_set_hw_sync_mode(nint device,byte mode);
    [DllImport(Lib)] static extern int hackrf_set_clkout_enable(nint device,byte enabled);
    [DllImport(Lib)] static extern int hackrf_get_clkin_status(nint device,out byte detected);
    [DllImport(Lib)] static extern int hackrf_enable_tx_flush(nint device,nint flush,nint ctx);
    [DllImport(Lib)] static extern int hackrf_start_tx(nint device,nint callback,nint ctx);
    [DllImport(Lib)] static extern int hackrf_stop_tx(nint device);
    [DllImport(Lib)] static extern int hackrf_is_streaming(nint device);
    [DllImport(Lib)] static extern nint hackrf_error_name(int code);

    static HackRF()
    {
        NativeLibrary.SetDllImportResolver(typeof(HackRF).Assembly,
            (name,_,_)=>name==Lib ? library : 0);
    }

    public static string? FindLibrary()
    {
        var dirs=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"radioconda","Library","bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"radioconda","Library","bin")};
        return dirs.SelectMany(dir=>new[]{"hackrf-0.dll","hackrf.dll"}.Select(n=>Path.Combine(dir,n))).FirstOrDefault(File.Exists);
    }

    static void Check(int code,string op)
    {
        if(code!=0)throw new InvalidOperationException($"{op}: {Marshal.PtrToStringAnsi(hackrf_error_name(code))} ({code})");
    }

    public static (string Release,string[] Serials) Scan(string path)
    {
        if(library==0)
        {
            // Resolve dependencies from the selected driver directory and Windows system directories.
            var candidate=LoadLibraryExW(Path.GetFullPath(path),0,0x100|0x800);
            if(candidate==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),
                "Cannot load the x64 HackRF DLL and dependencies. Keep it in the Radioconda bin folder.");
            foreach(var method in typeof(HackRF).GetMethods(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static))
                if(method.Name.StartsWith("hackrf_") && !method.Name.Contains("clk") && !NativeLibrary.TryGetExport(candidate,method.Name,out _))
                    throw new EntryPointNotFoundException($"Driver lacks {method.Name}. Restart with a compatible library.");
            library=candidate;
        }
        Check(hackrf_init(),"Initialize");
        try
        {
            nint ptr=hackrf_device_list();
            if(ptr==0)throw new InvalidOperationException("Device list unavailable.");
            try
            {
                var list=Marshal.PtrToStructure<DeviceList>(ptr);
                var ids=new List<string>();
                for(int i=0;i<list.Count;i++)
                {
                    if(Marshal.ReadInt32(list.BoardIds,i*4)!=0x6089)continue; // HackRF One USB product
                    var id=Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(list.Serials,i*IntPtr.Size));
                    if(!string.IsNullOrWhiteSpace(id))ids.Add(id);
                }
                return (Marshal.PtrToStringAnsi(hackrf_library_release())??"unknown",ids.ToArray());
            }
            finally { hackrf_device_list_free(ptr); }
        }
        finally { hackrf_exit(); }
    }

    sealed class Lane
    {
        public nint Device,Stream;
        public Receiver? Rx;
        public Gain? Applied;
        public void SetGain(Gain gain){
            if(Rx==null)throw new InvalidOperationException("RX gain requested on TX lane.");
            if(Applied?.Lna!=gain.Lna)Check(hackrf_set_lna_gain(Device,(uint)gain.Lna),"RX LNA");
            if(Applied?.Vga!=gain.Vga)Check(hackrf_set_vga_gain(Device,(uint)gain.Vga),"RX VGA");
            Applied=gain;
        }
        public Recording? Sink;
        public int? Shortfalls;
        public void Drain(){
            if(Sink==null)return;
            for(int j=0;j<16;j++){
                int count=capture_read(Stream,Sink.Buffer,Sink.Buffer.Length/2);
                Sink.Append(count);
                if(count<Sink.Buffer.Length/2)break;
            }
            Rx!.Lost=capture_lost(Stream);
            if(Rx.Lost>0)throw new IOException($"RX queue overflow. At least {Rx.Lost:N0} sample pairs lost.");
        }
        public int Stop()=>Rx==null?hackrf_stop_tx(Device):hackrf_stop_rx(Device);
        public bool Started,Done,Clock,Triggered,Configured;
        public ulong Samples;
        public long Changed;
        public Lane(int cycles)
        {
            Stream=stream_new(cycles);
            if(Stream==0)throw new OutOfMemoryException();
        }

        public void Prepare(RadioPlan plan,CancellationToken cancel)
        {
            if(plan.Rx is Receiver rx){
                if(rx.Lna is <0 or >40||rx.Lna%8!=0||rx.Vga is <0 or >62||rx.Vga%2!=0||
                   rx.Count<0||capture_init(Stream,rx.Count)!=0)throw new ArgumentException("Invalid RX gain or capture size.");
                Rx=rx;Sink=new Recording(rx);return;
            }
            stream_mute(Stream,plan.Mute?1:0);
            var tables=new Dictionary<Step,float[]>();
            foreach(var span in plan.Spans)
            {
                cancel.ThrowIfCancellationRequested();
                var step=span.Source??new Step(span.Wave,0,plan.Offset,plan.Level,plan.Settings);
                if(!tables.TryGetValue(step,out var samples))
                {
                    samples=Signals.Generate(step.Wave,plan.Rate,step.Offset,step.Peak,step.Signal);
                    tables.Add(step,samples);
                }
                if(stream_append(Stream,samples,samples.Length/2,span.End-span.Start)!=0)
                    throw new InvalidOperationException("Could not prepare the native IQ table.");
            }
        }
        public void Open(string serial)
        {
            Check(hackrf_open_by_serial(serial,out var dev),"Open selected radio");
            Device=dev;
        }
        public void Configure(RadioPlan p,bool triggered)
        {
            var dev=Device;
            Configured=true;
            Check(hackrf_set_antenna_enable(dev,0),"Disable antenna power");
            Check(hackrf_set_amp_enable(dev,0),"Disable RF amplifier");
            Check(hackrf_set_sample_rate(dev,p.Rate),"Sample rate");
            Triggered=triggered;
            Check(hackrf_set_hw_sync_mode(dev,(byte)(triggered?1:0)),"Set start mode");
            Check(hackrf_set_freq(dev,(ulong)p.Frequency),"Frequency");
            if(Rx!=null){
                SetGain(new(Rx.Lna,Rx.Vga));
                return;
            }
            Check(hackrf_set_txvga_gain(dev,(uint)p.Gain),"TX VGA");
            if(p.Amplifier)Check(hackrf_set_amp_enable(dev,1),"RF amplifier");
            Check(hackrf_enable_tx_flush(dev,Flush,Stream),"Enable TX drain");
        }
        public void Close(List<string> errors)
        {
            if(Device!=0)
            {
                if(Started && Stop()!=0)errors.Add("Stop failed");
                if(Triggered && hackrf_set_hw_sync_mode(Device,0)!=0)errors.Add("Trigger reset failed");
                if(Clock && hackrf_set_clkout_enable(Device,0)!=0)errors.Add("CLKOUT reset failed");
                if(Configured && hackrf_set_amp_enable(Device,0)!=0)errors.Add("Amplifier reset failed");
                if(hackrf_close(Device)!=0)errors.Add("Device close failed");
            }
            stream_delete(Stream);
        }
    }

    public static void Run(RadioPlan[] plans,int cycles,CancellationToken token,Action<long> progress,
        bool sync=false,bool checkOnly=false,Action<string>? report=null,Action<ulong,ulong>? counters=null,
        Func<int,bool>? muted=null,Transport? control=null)
    {
        report??=_=>{};
        if(checkOnly&&!sync)throw new ArgumentException("Select hardware sync to check CLKIN.");
        if(sync && (plans.Length!=2 || plans[0].Rate!=plans[1].Rate))
            throw new ArgumentException("Hardware sync requires both lanes at the same sample rate.");
        if(sync && Loaded && (!NativeLibrary.TryGetExport(library,"hackrf_set_clkout_enable",out _) ||
                            !NativeLibrary.TryGetExport(library,"hackrf_get_clkin_status",out _)))
            throw new InvalidOperationException("This driver lacks clock control. Select a newer libhackrf.");
        if(library==0 || plans.Length is <1 or >2 || cycles<0 ||
           plans.Select(p=>p.Serial).Distinct().Count()!=plans.Length)
            throw new ArgumentException("Select a distinct detected device for each active lane.");
        var lanes=new List<Lane>();
        var errors=new List<string>();
        Check(hackrf_init(),"Initialize");
        try
        {
            foreach(var plan in plans)
            {
                var lane=new Lane(cycles);
                lanes.Add(lane);
                if(!checkOnly)lane.Prepare(plan,token);
            }
            for(int i=0;i<plans.Length;i++)
            {
                token.ThrowIfCancellationRequested();
                lanes[i].Open(plans[i].Serial);
            }
            if(sync)
            {
                report("Enabling A CLKOUT and checking B CLKIN…");
                lanes[0].Clock=true;
                Check(hackrf_set_clkout_enable(lanes[0].Device,1),"Enable A CLKOUT");
                for(int attempt=0;;attempt++)
                {
                    if(token.WaitHandle.WaitOne(25))token.ThrowIfCancellationRequested();
                    Check(hackrf_get_clkin_status(lanes[1].Device,out var detected),"Read B CLKIN (requires firmware API 1.06+)");
                    if(detected==1)break;
                    if(attempt>=39)throw new InvalidOperationException("No clock on B. Check A CLKOUT → B CLKIN and serial assignments. TX blocked.");
                }
                if(checkOnly)return;
                report("B detected CLKIN. Configuring hardware start…");
            }
            for(int i=0;i<plans.Length;i++)lanes[i].Configure(plans[i],sync && i==1);
            foreach(var lane in sync || lanes[^1].Rx!=null ? lanes.AsEnumerable().Reverse() : lanes)
            {
                token.ThrowIfCancellationRequested();
                if(lane.Rx!=null)Check(hackrf_start_rx(lane.Device,Receive,lane.Stream),"Start RX");
                else Check(hackrf_start_tx(lane.Device,Fill,lane.Stream),"Start TX");
                lane.Started=true;
                if(sync && lane.Triggered)report("B armed. Starting A to trigger B…");
            }
            var stopwatch=Stopwatch.StartNew();
            long lastMeter=-150,lastM0=-1000;
            bool getM0=control!=null&&NativeLibrary.TryGetExport(library,"hackrf_get_m0_state",out _);
            while(!token.WaitHandle.WaitOne(10))
            {
                if(muted!=null)for(int i=0;i<lanes.Count;i++)stream_mute(lanes[i].Stream,muted(i)?1:0);
                foreach(var lane in lanes.Where(x=>!x.Done))
                {
                    lane.Drain();
                    var state=stream_status(lane.Stream,out var samples);
                    if(samples!=lane.Samples){lane.Samples=samples;lane.Changed=stopwatch.ElapsedMilliseconds;}
                    if(getM0&&stopwatch.ElapsedMilliseconds-lastM0>=1000){
                        var regs=new uint[16];
                        if(ReadM0(lane.Device,regs)==0)lane.Shortfalls=(int)regs[4];
                        else getM0=false;
                    }
                    bool stop=control!=null&&(lane.Rx!=null?control.StopRx:control.StopTx||
                        (control.TxSeconds>0&&stopwatch.Elapsed.TotalSeconds>=control.TxSeconds));
                    if(state==2||stop)
                    {
                        Check(lane.Stop(),"Finish stream");
                        lane.Started=false;
                        lane.Done=true;
                        lane.Drain();
                    }
                    else if(state<0 || (state==0 && hackrf_is_streaming(lane.Device)!=1 && stream_status(lane.Stream,out _)==0) ||
                        stopwatch.ElapsedMilliseconds-lane.Changed>3000)
                        throw new InvalidOperationException(lane.Triggered?"B stalled. Check P28 A15 → B16 and USB.":"Stream interrupted or stalled.");
                    else if(lane.Rx!=null&&control?.TakeGain(lanes.IndexOf(lane)) is Gain next)lane.SetGain(next);
                }
                if(stopwatch.ElapsedMilliseconds-lastM0>=1000)lastM0=stopwatch.ElapsedMilliseconds;
                progress(lanes.Sum(l=>(long)l.Samples));
                counters?.Invoke(lanes[0].Samples,lanes.Count==2?lanes[1].Samples:0);
                if(stopwatch.ElapsedMilliseconds-lastMeter>=150||lanes.All(l=>l.Done)){
                    lastMeter=stopwatch.ElapsedMilliseconds;
                    control?.Update?.Invoke(stopwatch.Elapsed.TotalSeconds,lanes.Select(l=>
                        new Meter(l.Samples,l.Done,l.Shortfalls,l.Rx?.Lost??0,l.Sink?.Recent(8192),l.Applied,
                            control.SampleTrial?l.Sink?.Recent(3*Signals.Size):null)).ToArray());
                }
                if(lanes.All(l=>l.Done))break;
            }
            foreach(var lane in lanes.Where(l=>l.Started)){
                Check(lane.Stop(),"Stop stream");lane.Started=false;
            }
            foreach(var lane in lanes)if(lane.Rx is Receiver rx){
                lane.Drain();
                rx.Data=lane.Sink!.Recent(16777216);
                rx.Shortfalls=lane.Shortfalls;
            }
        }
        finally
        {
            foreach(var lane in lanes.AsEnumerable().Reverse())lane.Close(errors);
            if(hackrf_exit()!=0)errors.Add("Driver shutdown failed");
            foreach(var lane in lanes)try{lane.Sink?.Dispose();}catch(Exception ex){errors.Add("Recording incomplete. "+ex.Message);}
            if(errors.Count>0)throw new InvalidOperationException(string.Join(", ",errors)+". Verify output externally.");
        }
    }

    public static void Test()
    {
        if(stream_test()!=0)throw new Exception("Native callback self-test failed");
        var lane=new Lane(1);
        try
        {
            var spans=Timeline.Compile([new Clip(Wave.QPSK,Wave.FM,2)],8_000_000,false);
            lane.Prepare(new RadioPlan("test",8000000,915000000,0,false,0,.25,spans,new()),CancellationToken.None);
            if(stream_status(lane.Stream,out var count)!=0||count!=0)throw new Exception("Unexpected transfer");
        }
        finally {lane.Close([]);}
    }
}
