using System.Buffers;
using System.IO;
using System.Threading.Channels;

namespace VectorBench;

internal sealed record Receiver(int Lna,int Vga,long Count,string? Path=null)
{
    public float[] Data=[];
    public long Received;
    public ulong Lost;
    public Action<long,byte[],int>? ObserveBlock;
    public int? Shortfalls;
}

// The USB callback only fills the native queue. A separate writer never blocks the control loop.
internal sealed class Recording : IDisposable
{
    readonly Receiver receiver;
    readonly byte[] ring;
    public readonly byte[] Buffer=new byte[2*1024*1024];
    readonly Channel<(byte[] Data,int Length)>? queue;
    readonly Task? writer;
    int pos,filled;

    public Recording(Receiver rx)
    {
        receiver=rx;rx.Data=[];rx.Received=0;rx.Lost=0;rx.Shortfalls=null;
        ring=new byte[2*(int)Math.Min(rx.Count==0?16777216:rx.Count,16777216)];
        if(rx.Path==null)return;
        var output=new FileStream(rx.Path,FileMode.CreateNew,FileAccess.Write,FileShare.Read,65536,FileOptions.SequentialScan);
        queue=Channel.CreateBounded<(byte[],int)>(32);
        writer=Task.Run(async ()=>{
            using(output)
            await foreach(var block in queue.Reader.ReadAllAsync()){
                try{await output.WriteAsync(block.Data.AsMemory(0,block.Length));}
                finally{ArrayPool<byte>.Shared.Return(block.Data);}
            }
        });
    }
    public void Append(int pairs)
    {
        if(writer?.IsFaulted==true)writer.GetAwaiter().GetResult();
        if(pairs==0)return;
        int len=pairs*2,first=Math.Min(len,ring.Length-pos);
        receiver.ObserveBlock?.Invoke(receiver.Received,Buffer,pairs);
        Buffer.AsSpan(0,first).CopyTo(ring.AsSpan(pos));
        Buffer.AsSpan(first,len-first).CopyTo(ring);
        pos=(pos+len)%ring.Length;filled=Math.Min(ring.Length,filled+len);
        receiver.Received+=pairs;
        if(queue==null)return;
        var copy=ArrayPool<byte>.Shared.Rent(len);
        Buffer.AsSpan(0,len).CopyTo(copy);
        if(!queue.Writer.TryWrite((copy,len))){
            ArrayPool<byte>.Shared.Return(copy);
            throw new IOException("Recording stopped. Disk queue full. File contains only the earlier samples.");
        }
    }
    public float[] Recent(int pairs)
    {
        int len=Math.Min(filled,2*pairs),start=(ring.Length+pos-len)%ring.Length;
        var result=new float[len];
        for(int i=0;i<len;i++){
            result[i]=unchecked((sbyte)ring[start++])/128f;
            if(start==ring.Length)start=0;
        }
        return result;
    }
    public void Dispose(){
        queue?.Writer.TryComplete();
        writer?.GetAwaiter().GetResult();
    }
}
internal sealed record Gain(int Lna,int Vga)
{
    public Gain Adjust(double peak,bool rails){
        if(rails||peak>.88){
            if(Vga>=6)return this with {Vga=Vga-6};
            if(Lna>=8)return this with {Lna=Lna-8};
            return this with {Vga=0};
        }
        if(peak>0&&peak<.35){
            if(Lna<32&&Vga>=24&&peak<.20)return this with {Lna=Lna+8};
            if(Vga<62)return this with {Vga=Vga+2};
        }
        return this;
    }
}
internal sealed record Meter(ulong Pairs,bool Done,int? Shortfalls,ulong Lost,float[]? Frame,Gain? Applied,float[]? Trial=null);
internal sealed class Transport
{
    public double TxSeconds;
    public volatile bool StopTx,StopRx;
    public volatile bool SampleTrial;
    readonly Gain?[] requests=new Gain?[2];
    public void SetGain(int index,Gain value){
        if(value.Lna is <0 or >40||value.Lna%8!=0||value.Vga is <0 or >62||value.Vga%2!=0)
            throw new ArgumentException("Invalid receiver gain");
        Interlocked.Exchange(ref requests[index],value);
    }
    public Gain? TakeGain(int index)=>Interlocked.Exchange(ref requests[index],null);
    public Action<double,Meter[]>? Update;
}
