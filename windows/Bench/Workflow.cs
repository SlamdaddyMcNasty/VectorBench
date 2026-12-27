using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
namespace VectorBench;
public partial class MainWindow
{
    readonly ComboBox frequencyUnits=Choice(["Hz","kHz","MHz"],1),durationUnits=Choice(["µs","ms","s"],1);
    double HzUnit=>frequencyUnits.SelectedIndex switch {0=>1,2=>1e6,_=>1000};
    decimal MsUnit=>durationUnits.SelectedIndex switch {0=>.001m,2=>1000m,_=>1};
    readonly List<Session> past=[],future=[];
    Session? snapshot;
    Step? copied;
    static Session Clone(Session s)=>s with {Tracks=s.Tracks.Select(t=>t with {Steps=[..t.Steps]}).ToArray()};
    void History(){
        if(snapshot!=null){
            bool same=(project with {Tracks=snapshot.Tracks})==snapshot;
            for(int i=0;i<2;i++){
                var t=project.Tracks[i];var prev=snapshot.Tracks[i];
                same&=(t with {Steps=prev.Steps})==prev&&t.Steps.SequenceEqual(prev.Steps);
            }
            if(same)return;
            past.Add(snapshot);if(past.Count>32)past.RemoveAt(0);future.Clear();
        }
        snapshot=Clone(project);
    }
    void Restore(bool undo){
        var src=undo?past:future;
        if(src.Count==0||snapshot==null)return;
        (undo?future:past).Add(snapshot);
        snapshot=src[^1];src.RemoveAt(src.Count-1);
        project=Clone(snapshot);Select(lane,Math.Min(index,Current.Steps.Count-1));
    }
    static string EncodeIQ(float[] iq){
        var bytes=new byte[iq.Length*4];Buffer.BlockCopy(iq,0,bytes,0,bytes.Length);
        return Convert.ToBase64String(bytes);
    }
    void Insert(Step step){
        var list=Current.Steps.ToList();list.Insert(index+1,step);
        Commit(lane,Current with {Steps=list},index+1);
    }
    WrapPanel Workflow(){
        frequencyUnits.Width=durationUnits.Width=78;
        frequencyUnits.SelectionChanged+=(_,_)=>Refresh();
        durationUnits.SelectionChanged+=(_,_)=>Refresh();
        void Copy(){copied=Current.Steps[index];info.Text=$"Copied {copied.Wave}. Select a destination step and paste after it.";}
        void Paste(){try{if(copied!=null)Insert(copied);else info.Text="Copy a step first.";}catch(Exception ex){info.Text=ex.Message;}}
        var keys=new Dictionary<Key,Action>{{Key.Z,()=>Restore(true)},{Key.Y,()=>Restore(false)},{Key.C,Copy},{Key.V,Paste},
            {Key.S,Save},{Key.O,Open},{Key.E,()=>Lab(false)},{Key.R,CaptureDialog},{Key.P,Library}};
        PreviewKeyDown+=(_,e)=>{
            if(busy||Keyboard.FocusedElement is TextBox)return;
            if(Keyboard.Modifiers==ModifierKeys.Control&&keys.TryGetValue(e.Key,out var act)){
                e.Handled=true;if(page>1&&e.Key is not (Key.E or Key.R))Design();act();
            }
        };
        Button B(string name,Key key,bool highlight=false){
            var b=ActionButton(name,keys[key],highlight);b.ToolTip="Ctrl+"+key;b.Padding=new(10,7,10,7);return b;
        }
        return Row(B("Undo",Key.Z),B("Redo",Key.Y),B("Copy",Key.C),B("Paste",Key.V));
    }
    void Library()=>Editor("Waveform presets",body=>{
        var names=Enum.GetNames<Wave>().Where(x=>x!="IQ_File").ToArray();
        var pick=Choice(names,2);pick.Width=220;
        Step? custom=null;
        var label=Label("Apply inserts a preset after the selection.",Teal);
        const string filter="Waveform preset|*.vbpreset";
        pick.SelectionChanged+=(_,_)=>{custom=null;label.Text="Factory preset";};
        body.Children.Add(Row(pick,Label("Factory presets",Muted)));
        body.Children.Add(Row(ActionButton("Save selected step…",()=>{
            try{
                var f=new SaveFileDialog{Filter=filter,FileName=Current.Steps[index].Wave+".vbpreset"};
                if(f.ShowDialog(Window.GetWindow(body))==true)File.WriteAllText(f.FileName,JsonSerializer.Serialize(Current.Steps[index]));
            }catch(Exception ex){label.Text=ex.Message;}
        }),ActionButton("Load preset…",()=>{
            try{
                var f=new OpenFileDialog{Filter=filter};
                if(f.ShowDialog(Window.GetWindow(body))!=true)return;
                if(new FileInfo(f.FileName).Length>13000000)throw new ArgumentException("Preset too large.");
                custom=JsonSerializer.Deserialize<Step>(File.ReadAllText(f.FileName))??throw new ArgumentException("Empty preset");
                label.Text=$"{custom.Wave}    {custom.Ms:g} ms    {custom.Offset:g} Hz";
            }catch(Exception ex){custom=null;label.Text=ex.Message;}
        })));
        body.Children.Add(label);
        return ()=>Insert(custom??new Step(Enum.Parse<Wave>(pick.Text),500,0,.25,new()));
    });
    void Effects(Extras e,Action<Extras> save)=>Editor("Per-table sweeps & impairments",panel=>{
        panel.Children.Add(Label("Repeats every IQ table. Final peak is normalized.",Teal));
        var names=new[]{"Start amplitude • relative","End amplitude • relative","Start shift • Hz","End shift • Hz","Frequency drift • Hz/s",
            "AWGN SNR • dB (0 off)","Q gain error • dB","Quadrature error • degrees","I DC • relative","Q DC • relative","Phase noise • degrees RMS"};
        double[] values=[e.Start,e.End,e.From,e.To,e.Drift,e.Snr,e.Gain,e.Phase,e.DcI,e.DcQ,e.Noise];
        var inputs=values.Select((v,i)=>Field(panel,names[i],v)).ToArray();
        return ()=>{
            var v=inputs.Select(b=>double.Parse(b.Text)).ToArray();
            if(!v.All(double.IsFinite))throw new ArgumentException("Use finite values.");
            save(e with {Start=v[0],End=v[1],From=v[2],To=v[3],Drift=v[4],Snr=v[5],Gain=v[6],Phase=v[7],
                DcI=v[8],DcQ=v[9],Noise=v[10]});
        };
    });
}
