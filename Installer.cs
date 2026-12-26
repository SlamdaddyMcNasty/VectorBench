using System;
using System.Reflection;
using System.IO;
using System.Windows.Forms;
using System.Security.Cryptography;

class Installer {
    static Stream Payload() {
        return Assembly.GetExecutingAssembly().GetManifestResourceStream("VectorBench");
    }
    [STAThread]
    static int Main(string[] args) {
        try {
            if(args.Length==1 && args[0]=="--verify") {
                using(Stream src=Payload()) using(SHA256 hash=SHA256.Create()) {
                    string value=BitConverter.ToString(hash.ComputeHash(src)).Replace("-","");
                    return value==Expected.SHA ? 0 : 1;
                }
            }
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","VectorBench");
            string app=Path.Combine(folder,"VectorBench.exe");
            string shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Vector Bench.lnk");
            if(MessageBox.Show("Install Vector Bench 1.4 for this user?\n\n"+folder+"\n\nAdds a Start menu shortcut. Close Vector Bench before updating. Radio drivers are separate.","Vector Bench Setup",MessageBoxButtons.OKCancel)!=DialogResult.OK) return 0;
            Directory.CreateDirectory(folder);
            string temp=Path.Combine(folder,Guid.NewGuid().ToString()+".tmp");
            using(Stream src=Payload()) using(Stream dest=File.Create(temp)) {src.CopyTo(dest);}
            if(File.Exists(app)) File.Replace(temp,app,null); else File.Move(temp,app);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic item=shell.CreateShortcut(shortcut);
            item.TargetPath=app;
            item.WorkingDirectory=folder;
            item.Save();
            MessageBox.Show("Installed. Open Vector Bench from Start. To remove it, delete the shortcut and program folder.","Vector Bench Setup");
            return 0;
        } catch(Exception ex) {
            if(args.Length==0) MessageBox.Show(ex.Message,"Setup failed");
            return 1;
        }
    }
}
