import tkinter as tk
from tkinter import ttk, filedialog, messagebox
from pathlib import Path
import os,json,time,threading
from signals import H,R,profiles,fields,ROUTES,np
from sources import DEFAULT
from guidance import Badge,numeric,number,validate
from checks import show_status
from benchtools import diagnostic,locate

SESSION=Path(os.environ.get("LOCALAPPDATA",Path.home()))/"VectorBench"/"session.json"
MODES=[*fields,"IQ file"]
BG="#111e2a"
FG="#edf6ff"
ACC="#47e2cf"

def dialog(parent,title,values,options):
    w=tk.Toplevel(parent,bg=BG)
    w.title(title)
    w.transient(parent)
    w.grab_set()
    inputs={}
    result={}
    badges={}
    for i,(key,label) in enumerate(options.items()):
        choice=isinstance(label,tuple)
        row=tk.Frame(w,bg=BG)
        row.grid(row=i,column=0,padx=10,pady=4,sticky="ew")
        caption=label[0] if choice else label
        lab=tk.Label(row,text=caption,bg=BG,fg=FG)
        lab.pack(side="left")
        badge=badges[key]=Badge(row,key,caption)
        badge.pack(side="right")
        var=tk.StringVar(value=values[key])
        inputs[key]=var
        var.trace_add("write",lambda *_,b=badge,k=key,v=var:show_status(b,k,v.get()))
        show_status(badge,key,var.get())
        widget=ttk.Combobox(w,textvariable=var,values=label[1],state="readonly") if choice else tk.Entry(w,textvariable=var,width=34)
        widget.grid(row=i,column=1,padx=5,sticky="ew")
        if not choice and type(values[key]) in (float,int):
            numeric(widget,key,var,values[key],lab)
        if key in ("iq","message"):
            def browse(k=key,v=var):
                path=filedialog.askopenfilename(parent=w)
                if path:
                    v.set(path)
                    if k=="message":
                        inputs["payload"].set("Binary file")
            ttk.Button(w,text="Browse",command=browse).grid(row=i,column=2,padx=5)
    if "payload" in inputs:
        def verify_payload(*_):
            mode=inputs["payload"].get()
            value=inputs["message"].get()
            b=badges["message"]
            try:
                if mode=="Hex" and not bytes.fromhex(value):
                    raise ValueError
                if mode=="ASCII" and not value.encode("ascii"):
                    raise ValueError
                if mode=="Binary file" and not Path(value).is_file():
                    raise ValueError
                b.status("Valid","This field is unused for the selected source." if mode in ("Random","PRBS7") else "Accepted for "+mode+".")
            except (ValueError,OSError):
                b.status("Invalid","Enter a nonempty "+mode+" payload or select a different source.")
        for k in ("payload","message"):
            inputs[k].trace_add("write",lambda *_:w.after_idle(verify_payload))
        verify_payload()
    def apply():
        if "payload" in inputs:
            verify_payload()
        try:
            for b in badges.values():
                if b.kind=="Invalid":
                    return messagebox.showerror(title,b.title+" | "+b.reason,parent=w)
            out={k:type(values[k])(number(k,var.get())) if type(values[k]) in (int,float) else var.get() for k,var in inputs.items()}
            for k,val in out.items():
                if isinstance(val,float) and not np.isfinite(val):
                    raise ValueError
            if "count" in out and not (0<=out["count"]<=100000 and .01<=out["duration"]<=86400 and 0<=out["timeout"]<=86400):
                raise ValueError
            result.update(out)
            w.destroy()
        except (ValueError,OverflowError):
            messagebox.showerror(title,"Check numeric values and ranges.",parent=w)
    ttk.Button(w,text="Apply",command=apply).grid(row=len(options),column=1,pady=12)
    parent.wait_window(w)
    return result

class Workspace:
    def install(self,restore):
        self.extra=DEFAULT.copy()
        self.config=dict(count=0,duration=5.,timeout=60.)
        self.advanced=self.analyzer.options
        self.position=None
        self.last_error=""
        self.report="Checking HackRF..."
        self.drag_index=None
        self.listing.bind("<ButtonPress-1>",self.begin_drag)
        self.listing.bind("<ButtonRelease-1>",self.drop)
        self.strip.bind("<ButtonPress-1>",self.begin_drag)
        self.strip.bind("<ButtonRelease-1>",self.drop)
        self.w.bind("<Escape>",lambda _:self.stop.set())
        menu=self.menu=tk.Menu(self.w)
        self.w.config(menu=menu)
        for name,items in [
            ("File",[("Save preset",lambda:self.store(False)),("Load preset",lambda:self.read(False)),
                     ("Save sequence",lambda:self.store(True)),("Load sequence",lambda:self.read(True)),
                     ("Export preview PNG",lambda:self.analyzer.png())]),
            ("Signal",[("Payload, tones, IQ and impairments",self.signal_options),("Import IQ file",self.import_iq),
                       ("Reset signal options",self.reset_extra)]),
            ("Playback",[("Repetitions, duration and timeout",self.play_options),("Simulate",lambda:self.transmit(True)),
                         ("Enable / disable selected step",self.toggle),("Gap after selected step",self.gap)]),
            ("Display",[("FFT, units and persistence",self.display_options)]+[(n,lambda view=n:self.expand(view)) for n in ("Spectrum","Time","Constellation","Waterfall","Eye")]),
            ("Hardware",[("Diagnostics",self.diagnostics),("Select HackRF tools folder",self.tools_folder)])]:
            sub=tk.Menu(menu,tearoff=False)
            menu.add_cascade(label=name,menu=sub)
            for label,fn in items:
                sub.add_command(label=label,command=lambda f=fn:None if self.busy and f!=self.diagnostics else f())
        for label,fn in [("Signal",self.signal_options),("Playback",self.play_options),("Simulate",lambda:self.transmit(True))]:
            tk.Button(self.tabs,text=label,command=fn,relief="flat",bg="#243747",fg=ACC).pack(side="left",padx=3)
        self.clock=self.label(self.tabs,"",FG)
        self.clock.pack(side="right")
        if restore and SESSION.exists():
            self.read(True,SESSION)
        if restore:
            self.scan()

    def tools_folder(self):
        path=filedialog.askdirectory()
        if path:
            import benchtools
            benchtools.folder=path
            self.scan()

    def scan(self):
        def probe():
            try:
                self.report=diagnostic()
            except Exception as e:
                self.report=str(e)
            self.events.put(("scan",self.report))
        threading.Thread(target=probe,daemon=True).start()

    def diagnostics(self):
        messagebox.showinfo("Device diagnostics",self.report+"\n\nLast output error: "+(self.last_error or "None"))
        if not self.busy:
            self.scan()

    def signal_options(self):
        self.extra.update(dialog(self.w,"Signal settings for this draft",self.extra,dict(
            payload=("Digital payload",["Random","ASCII","Hex","Binary file","PRBS7"]),
            message="Text, hex or binary path",tones="Tones: kHz, gain, degrees ; ...",iq="IQ file path",
            snr="AWGN SNR dB (0 disables)",error="Frequency error Hz",phase="Phase noise RMS deg",
            imbalance="Q gain error dB",skew="Quadrature error deg",dc_i="I DC bias",dc_q="Q DC bias")))
        self.refresh()

    def reset_extra(self):
        self.extra=DEFAULT.copy()
        self.refresh()

    def import_iq(self):
        path=filedialog.askopenfilename(filetypes=[("Interleaved IQ","*.cf32 *.cs16 *.cs8")])
        if path:
            self.extra["iq"]=path
            self.mode.set("IQ file")
            self.parameters()

    def play_options(self):
        self.config.update(dialog(self.w,"Playback settings",self.config,dict(count="Cycles (0 continuous, 1 single shot)",
            duration="Waveform duration per cycle (s)",timeout="TX timeout seconds (0 disables)")))
        self.refresh()

    def display_options(self):
        self.advanced.update(dialog(self.w,"Display settings",self.advanced,dict(
            fft=("FFT size",["Buffer","256","1024","4096","16384","65536"]),
            window=("Window",["Hann","Blackman","Hamming","Rectangular"]),
            averaging=("Power averages",["1","4","8","16"]),hold=("Persistence",["Off","Peak hold","Min hold"]),
            unit=("Frequency",["MHz","kHz","Hz"]),time=("Time",["us","ms","s"]))))
        self.analyzer.history=None
        self.refresh()

    def expand(self,view):
        if not self.data:
            return
        from analyzer import Analyzer
        w=tk.Toplevel(self.w,bg=BG)
        w.title("Vector Bench  /  "+view+" snapshot")
        w.geometry("980x600")
        a=Analyzer(w)
        a.options.update(self.advanced)
        if view=="Waterfall" and self.tab.get()=="Sequence" and self.track:
            try:
                a.sequence=self.compile_track()
            except (ValueError,OSError) as err:
                w.destroy()
                return messagebox.showerror("Waterfall",str(err))
        a.view=view
        a.iq.set(view=="Constellation")
        a.update_signal(self.data[3],self.mode.get(),self.data[1])
        w.panel=a
        def dock():
            if not self.busy:
                self.add_panel(view)
                w.destroy()
        tk.Button(a.bar,text="Dock",command=dock,relief="flat",bg="#243747",fg=ACC).pack(side="left",padx=2)

    def begin_drag(self,e):
        if self.busy or not self.track:
            return
        self.drag_index=self.index_at(e)

    def index_at(self,e):
        if e.widget==self.listing:
            return self.listing.nearest(e.y)
        edges=np.cumsum([t+p.get("_gap",0) for _,t,p in self.track])
        return min(len(edges)-1,int(np.searchsorted(edges,e.x*edges[-1]/self.strip.winfo_width())))

    def drop(self,e):
        if self.busy or self.drag_index is None:
            return
        i=self.drag_index
        self.drag_index=None
        j=self.index_at(e)
        if i!=j:
            self.track.insert(j,self.track.pop(i))
            self.populate()
            self.select(j)

    def edit_step(self,gap=False):
        if not self.listing.curselection():
            return messagebox.showinfo("Sequence","Select a step first.")
        i=self.listing.curselection()[0]
        p=self.track[i][2]
        if gap:
            t=dialog(self.w,"Gap",dict(gap=float(p.get("_gap",0))),dict(gap="Silence after this step (s)")).get("gap")
            if t is None or not np.isfinite(t):
                return
            p["_gap"]=t
        else:
            p["_off"]=not p.get("_off",False)
        self.populate()
        self.select(i)

    def toggle(self):
        self.edit_step()

    def gap(self):
        self.edit_step(True)

    def store(self,full,path=None):
        import benchtools
        data=dict(device=self.device.get(),route=self.route.get() if self.device.get()==R else "",mode=self.mode.get(),
                  values={k:v.get() for k,v in self.vars.items()},extra=self.extra,play=self.config,display=self.advanced)
        if full:
            data["tracks"]=[[list(k),v] for k,v in self.tracks.items() if v]
            data["tab"]=self.tab.get()
        if path==SESSION:
            data["tools"]=benchtools.folder
        path=path or filedialog.asksaveasfilename(defaultextension=".json",filetypes=[("Vector Bench","*.json")])
        if path:
            try:
                path=Path(path)
                path.parent.mkdir(exist_ok=True,parents=True)
                path.write_text(json.dumps(data,indent=2),encoding="utf8")
                if path!=SESSION: self.remember(path,full)
            except OSError as e:
                messagebox.showerror("Save failed",str(e))

    def read(self,full,path=None):
        file=path or filedialog.askopenfilename(filetypes=[("Vector Bench","*.json")])
        if not file:
            return
        try:
            data=json.loads(Path(file).read_text(encoding="utf8"))
            d=data["device"]
            if d not in profiles or data["mode"] not in MODES:
                raise ValueError("Unknown device or signal")
            config=data["play"]
            if not (type(config["count"]) is int and 0<=config["count"]<=100000 and .01<=config["duration"]<=86400 and 0<=config["timeout"]<=86400):
                raise ValueError("Invalid playback options")
            if d==R and data["route"] not in ROUTES:
                raise ValueError("Invalid output route")
            if full:
                tracks={}
                for key,rows in data["tracks"]:
                    for name,t,p in rows:
                        if name not in MODES or not .01<=t<=86400 or not 0<=p.get("_gap",0)<=86400:
                            raise ValueError("Invalid step")
                        if set(p)-{"offset","level","extra","_gap","_off",*fields.get(name,{})}:
                            raise ValueError("Unexpected step settings")
                    tracks[tuple(key)]=rows
                self.tracks=tracks
            if path==SESSION:
                import benchtools
                benchtools.folder=data.get("tools","")
            self.device.set(d)
            self.setup()
            if d==R:
                self.route.set(data["route"])
                self.routing()
            self.mode.set(data["mode"])
            self.parameters()
            for k,val in data["values"].items():
                self.vars[k].set(val)
            self.extra={**DEFAULT,**data["extra"]}
            self.config.update(data["play"])
            for field in ("obw","mask","channel"):
                if field in data["display"]:
                    validate(field,data["display"][field])
            self.advanced.update(data["display"])
            self.tab.set(data.get("tab","Waveform"))
            self.switch()
            if path!=SESSION: self.remember(file,full)
        except Exception as err:
            messagebox.showerror("Cannot load settings",str(err))

