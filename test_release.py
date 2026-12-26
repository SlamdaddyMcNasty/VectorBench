import unittest,tempfile,time
from pathlib import Path
from unittest.mock import patch
import tkinter as tk
from threading import Event
import numpy as np
from studio import Studio
from radios import stream_blocks
from plots import render_png

class Release(unittest.TestCase):
    def setUp(self):
        self.w=tk.Tk()
        self.w.attributes("-alpha",0)
        self.errors=[]
        self.w.report_callback_exception=lambda t,e,b:self.errors.append(e)
        self.s=Studio(self.w)
        self.w.update()
        self.tmp=tempfile.TemporaryDirectory()
        self.path=Path(self.tmp.name)
    def tearDown(self):
        self.s.stop.set()
        for job in self.w.tk.call('after','info'):
            self.w.after_cancel(job)
        self.w.destroy()
        self.tmp.cleanup()
        self.assertFalse(self.errors,self.errors)
    def test_presets_and_playback(self):
        s=self.s
        s.tab.set("Sequence")
        s.switch()
        for m in ("QPSK","Pulse","Multitone"):
            s.mode.set(m)
            s.parameters()
            s.dwell.delete(0,"end")
            s.dwell.insert(0,"0.1")
            s.capture(False)
        s.toggle()
        s.track[0][2]["_gap"]=.025
        path=self.path/"test.json"
        s.config["count"]=1
        s.store(True,path)
        s.tracks={}
        s.read(True,path)
        s.preview()
        steps=s.compile_track()
        self.assertEqual([m for m,t,args in steps],["QPSK","Gap","Pulse"])
        stream=b"".join(stream_blocks(steps,8000000,Event(),lambda _:None,2))
        self.assertEqual(len(stream),7200000)
        self.assertFalse(any(stream[1600000:2000000]))
        s.expand("Waterfall")
        self.w.update()
        with patch("studio.sequence") as radio:
            s.transmit(True)
            end=time.monotonic()+1
            while time.monotonic()<end:
                self.w.update()
                time.sleep(.02)
            self.assertFalse(s.busy)
            radio.assert_not_called()
    def test_plots(self):
        s=self.s
        s.advanced.update(fft="4096",window="Blackman",averaging="4",unit="Hz",time="ms",hold="Peak hold")
        s.preview()
        for name in ("Waterfall","Eye","Spectrum","Time","Constellation"):
            s.expand(name)
            self.w.update()
            win=[x for x in self.w.winfo_children() if isinstance(x,tk.Toplevel)][-1]
            path=self.path/(name+".png")
            render_png(win.panel.canvas,path)
            self.assertGreater(path.stat().st_size,100)
            win.destroy()
    def test_data(self):
        s=self.s
        msg=self.path/"test.bin"
        msg.write_bytes(b"OK")
        vectors=[]
        for kind,value in [("ASCII","OK"),("Hex","4f4b"),("Binary file",str(msg)),("PRBS7","")]:
            s.extra.update(payload=kind,message=value)
            s.preview()
            vectors.append(s.data[3])
        for a in vectors[1:3]:
            np.testing.assert_allclose(vectors[0],a)
        self.assertFalse(np.allclose(vectors[-1],vectors[0]))
        s.extra.update(phase=4.,snr=20.,skew=2.,imbalance=1.,error=500.,dc_i=.1)
        s.preview()
        self.assertFalse(np.allclose(vectors[-1],s.data[3]))
        s.reset_extra()
        s.mode.set("IQ file")
        s.parameters()
        for ext,dtype in [("cs8","i1"),("cs16","<i2"),("cf32","<f4")]:
            path=self.path/("data."+ext)
            np.tile([1,1,-1,-1],512).astype(dtype).tofile(path)
            s.extra["iq"]=str(path)
            s.preview()
            self.assertEqual(len(s.data[3]),1024)

