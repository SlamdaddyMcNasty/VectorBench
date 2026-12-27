using System.IO;
using System.Text.RegularExpressions;
namespace VectorBench;

internal static class Offline
{
    public static CheckInput Load(string path,Track lane,int selected,long start){
        string name=Path.GetFileNameWithoutExtension(path);
        var match=Regex.Match(name,@"^Step-(\d+)-(\w+)-(\d+)sps",RegexOptions.IgnoreCase);
        if(match.Success){
            if(!int.TryParse(match.Groups[3].Value,out int rate)||rate!=lane.Rate)
                throw new ArgumentException("Sample rate mismatch. Open the original project and select the TX lane.");
            if(!int.TryParse(match.Groups[1].Value,out int number)||number<1||number>lane.Steps.Count||
                !lane.Steps[number-1].Wave.ToString().Equals(match.Groups[2].Value,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The file's step does not match this lane. Open the original project and select its TX lane.");
            selected=number-1;
        }
        var step=lane.Steps[selected];
        if(!Decisions.Modes.Contains(step.Wave))throw new ArgumentException("Select a supported PSK or QAM reference in Sequence.");
        int bytes=Path.GetExtension(path).ToLowerInvariant() switch{
            ".cs8"=>1,".cs16"=>2,".cf32"=>4,_=>throw new ArgumentException("Choose CS8, CS16 or CF32.")};
        using var f=File.OpenRead(path);
        long size=f.Length/(2*bytes);
        if(f.Length%(2*bytes)!=0||start<0||start>size-Signals.Size)
            throw new ArgumentException("Need complete I/Q pairs with at least 65,536 pairs after Start pair.");
        f.Position=start*2*bytes;
        var data=new float[2*(int)Math.Min(32L*Signals.Size,size-start)];
        using var reader=new BinaryReader(f);
        for(int i=0;i<data.Length;i++){
            float x=bytes switch{1=>reader.ReadSByte()/128f,2=>reader.ReadInt16()/32768f,_=>reader.ReadSingle()};
            if(!float.IsFinite(x)||Math.Abs(x)>1e6)throw new ArgumentException("Check the file type and IQ scaling.");
            data[i]=x;
        }
        return new(selected+1,step,lane.Rate,data,"File "+Path.GetExtension(path)[1..].ToUpperInvariant());
    }
    public static void Regression(string folder){
        var tx=Session.Decode(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Symbols-6.vb2.json"))).Tracks[0];
        int[][] expected=[[0,0,0,0],[1649,183,13,0],[8422,2354,502,61]];
        int[] steps=[2,5,6];
        var lines=new List<string>();
        for(int j=0;j<steps.Length;j++){
            int k=steps[j];
            var input=Load(Directory.GetFiles(folder,$"Step-{k:D2}-*.cs8").Single(),tx,0,0);
            for(int i=0;i<4;i++){
                var r=Verification.Run(input,false,1<<i);
                lines.Add($"{r.Input.Step.Wave} {1<<i}x {r.WrongBits}/{r.Bits} EVM {r.Evm:P4}");
                if(r.WrongBits!=expected[j][i]||r.Total!=12032>>i||r.Stats.Baseline.BitErrors!=expected[j][0])
                    throw new Exception(lines.Last());
            }
        }
        File.WriteAllLines(Path.Combine(folder,"Recovery-check.txt"),lines);
    }
}
