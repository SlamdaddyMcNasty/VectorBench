import numpy as np
import tkinter as tk
from tkinter import filedialog,messagebox

def render_png(c,path):
    from PIL import Image,ImageDraw,ImageFont
    image=Image.new("RGB",(c.winfo_width(),c.winfo_height()),c["bg"])
    draw=ImageDraw.Draw(image)
    try:
        font=ImageFont.truetype("consola.ttf",13)
    except OSError:
        font=ImageFont.load_default()
    for tag in c.find_all():
        kind=c.type(tag)
        xy=c.coords(tag)
        opt=lambda key:c.itemcget(tag,key) or None
        if kind=="image":
            image.paste(c.waterfall,(int(xy[0]),int(xy[1])))
        elif kind=="text":
            draw.text(xy,opt("text"),fill=opt("fill"),font=font,anchor={"w":"lm","e":"rm"}.get(opt("anchor"),"mm"))
        elif kind=="line":
            draw.line(xy,fill=opt("fill"),width=max(1,round(float(opt("width")))))
        elif kind in ("oval","rectangle"):
            fn=draw.ellipse if kind=="oval" else draw.rectangle
            fn(xy,outline=opt("outline"),fill=opt("fill"))
    image.save(path)

class Plots:
    def png(self):
        path=filedialog.asksaveasfilename(defaultextension=".png",filetypes=[("PNG","*.png")])
        if path:
            try:
                render_png(self.canvas,path)
            except Exception as e:
                messagebox.showerror("PNG export",str(e))

    def special(self,w,h):
        c=self.canvas
        if self.view=="Eye":
            if "baud" not in self.v:
                self.text(w/2,h/2,"Select a waveform with a symbol rate")
                return
            n=len(self.base)
            period=n/round(n*self.fs*1000/self.v["baud"])
            x=np.linspace(45,w-45,129)
            for k in range(9):
                xx=45+(w-90)*k/8
                c.create_line(xx,40,xx,h-35,fill="#284052")
            for i in range(5):
                y=40+(h-75)*i/4
                c.create_line(45,y,w-45,y,fill="#284052")
            t=np.linspace(-1,1,129)
            z=self.base*np.exp(-2j*np.pi*round(self.v["offset"]*n/(1000*self.fs))*np.arange(n)/n)
            for k in range(min(160,int(n/period))):
                y=np.interp((t+k)*period,np.arange(n+1),np.r_[z.real,z.real[0]])
                c.create_line(*np.column_stack((x,h/2-y*(h-75)/2)).ravel(),fill="#38bcb5")
            self.text(w/2,18,"I EYE    /    Two symbol periods    /    before matched filtering")
            self.text(w/2,h-14,"Symbol center")
        else:
            from PIL import Image,ImageTk
            n=min(512,len(self.x))
            segments=np.lib.stride_tricks.sliding_window_view(self.x,n)
            lines=segments[np.linspace(0,len(segments)-1,min(512,len(segments)),dtype=int)]
            duration=f"{len(self.x)/self.fs/1000:.5g} ms"
            if self.sequence:
                n=512
                ends=np.cumsum([t for _,t,_ in self.sequence])
                starts=np.r_[0,ends[:-1]]
                times=np.arange(512)/512*ends[-1]
                rows=[]
                for t in times:
                    i=np.searchsorted(ends,t,side="right")
                    args=self.sequence[i][2]
                    samples=args[3].real if args[1]["rf"] else args[3]
                    j=int((t-starts[i])*self.fs*1e6)
                    rows.append(samples[(j+np.arange(n))%len(samples)])
                lines=np.array(rows)
                duration=f"{ends[-1]:g} s sequence"
            window=np.hanning(n)
            mag=abs(np.fft.fftshift(np.fft.fft(lines*window),axes=1))/window.sum()
            data=np.clip((20*np.log10(mag+1e-10)+95)/95,0,1)
            colors=np.array([[7,15,28],[22,55,110],[19,168,178],[248,214,98],[255,90,50]])
            rgb=np.stack([np.interp(data,np.linspace(0,1,5),v) for v in colors.T],axis=-1)
            c.waterfall=Image.fromarray(rgb.astype("uint8")).resize((w-80,int(h-72)))
            self.photo=ImageTk.PhotoImage(c.waterfall,master=c)
            c.create_image(40,34,anchor="nw",image=self.photo)
            self.text(w/2,14,f"WATERFALL    /    0 to {duration} downward    /    -95 to 0 dBFS")
            for i in range(5):
                self.text(40+(w-80)*i/4,h-18,f"{self.center+self.fs*(i/4-.5):.5g} MHz")

def display_fft(x,opt):
    length=len(x) if opt["fft"]=="Buffer" else int(opt["fft"])
    count=int(opt["averaging"])
    segment=min(length,max(32,len(x)//count))
    win={"Hann":np.hanning,"Hamming":np.hamming,"Blackman":np.blackman,"Rectangular":np.ones}[opt["window"]](segment)
    real=np.isrealobj(x)
    energy=0
    for begin in np.linspace(0,len(x)-segment,count,dtype=int):
        block=x[begin:begin+segment]*win
        fft=np.fft.rfft(block,length) if real else np.fft.fftshift(np.fft.fft(block,length))
        energy+=abs(fft/win.sum())**2
    mag=np.sqrt(energy/count)
    if real:
        mag[1:len(mag)-(length%2==0)]*=2
    return length,20*np.log10(np.maximum(mag,1e-12))

