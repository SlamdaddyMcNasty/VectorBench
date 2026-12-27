using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace VectorBench;

public partial class MainWindow
{
    record SavedSetup(int Version,string Project,Preferences Workspace,int Lane,int Step,int Preview);
    ColumnDefinition designSide=null!;
    Button themeKey=null!;
    string EncodeSetup(){
        prefs.Hz=frequencyUnits.SelectedIndex;prefs.Time=durationUnits.SelectedIndex;
        prefs.Page=page;prefs.Width=RestoreBounds.Width;prefs.Height=RestoreBounds.Height;
        prefs.Maximized=WindowState==WindowState.Maximized;
        var json=JsonSerializer.Serialize(new SavedSetup(1,project.Encode(),prefs,lane,index,view.SelectedIndex));
        if(json.Length>134217728)throw new ArgumentException("Setup exceeds 128 MiB.");
        return json;
    }
    void RestoreSetup(string json){
        var setup=JsonSerializer.Deserialize<SavedSetup>(json)??throw new ArgumentException("Empty setup.");
        if(setup.Version!=1)throw new ArgumentException("Unsupported setup version.");
        var p=Session.Decode(setup.Project);
        foreach(var t in p.Tracks)ValidateTrack(t);
        var state=setup.Workspace;
        state.Analyzer.Validate();
        if(setup.Lane is <0 or >1||setup.Step<0||setup.Step>=p.Tracks[setup.Lane].Steps.Count||setup.Preview is <0 or >2)
            throw new ArgumentException("Check setup selection.");
        Stop();Leave();prefs=state;
        ApplyTheme();themeKey.Content=prefs.Light?"Dark":"Light";
        designSide.Width=new GridLength(Math.Clamp(state.DesignWidth,260,440));
        var bounds=SystemParameters.WorkArea;
        WindowState=WindowState.Normal;
        Width=Math.Clamp(state.Width,MinWidth,Math.Max(MinWidth,bounds.Width));
        Height=Math.Clamp(state.Height,MinHeight,Math.Max(MinHeight,bounds.Height));
        if(state.Maximized)WindowState=WindowState.Maximized;
        project=p;zoom=1;Select(setup.Lane,setup.Step);
        view.SelectedIndex=setup.Preview;RestorePage();
    }
    void Setup(bool save){
        if(busy)return;
        const string filter="Vector Bench workspace|*.vbw";
        try{
            if(save){
                var file=new SaveFileDialog{Filter=filter,FileName="Bench.vbw"};
                if(file.ShowDialog(this)==true)File.WriteAllText(file.FileName,EncodeSetup());
            }else{
                var file=new OpenFileDialog{Filter=filter};
                if(file.ShowDialog(this)!=true)return;
                if(new FileInfo(file.FileName).Length>134217728)throw new ArgumentException("Setup exceeds 128 MiB.");
                RestoreSetup(File.ReadAllText(file.FileName));
                Title="Vector Bench   /   "+Path.GetFileName(file.FileName);
            }
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Workspace setup");}
    }
}
