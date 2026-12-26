from unittest.mock import MagicMock,patch
import unittest
import tkinter as tk
from studio import Studio, profiles, fields, np, H,R,play,generate
from radios import stream_blocks,sequence
from threading import Event
import sys
from radios import windows_transfer

class Bench(unittest.TestCase):
    def test_analyzer(self):
        from types import SimpleNamespace
        w=tk.Tk()
        w.withdraw()
        self.addCleanup(w.destroy)
        self.addCleanup(lambda:[w.after_cancel(job) for job in w.tk.call('after','info')])
        s=Studio(w)
        a=s.analyzer
        a.canvas.winfo_width=lambda:820
        a.canvas.winfo_height=lambda:500
        s.vars["baud"].set("500")
        s.preview()
        self.assertEqual(a.center,915)
        self.assertEqual(len(np.unique(a.points.round(4))),4)
        lo,hi=a.band
        self.assertAlmostEqual((hi-lo+1)*8000/65536,583,delta=1)
        a.fit()
        self.assertLess(a.hi-a.lo,10000)
        event=SimpleNamespace(x=410,y=310,delta=120)
        width=a.hi-a.lo
        a.zoom(event)
        self.assertEqual(a.hi-a.lo,round(width/2))
        a.place(event)
        event.x=530
        a.place(event)
        self.assertEqual(len(a.marks),2)
        self.assertTrue(a.canvas.find_withtag("marks"))
        a.clear_marks()
        self.assertFalse(a.marks)
        event.y=80
        a.place(event)
        self.assertEqual(a.domain,"t")
        a.absolute.set(False)
        a.iq.set(True)
        a.draw()
        self.assertEqual(a.center,0)
        self.assertNotIn("t",a.boxes)
        for mode,n in [("16-QAM",16),("OFDM-QPSK",4),("OFDM-16QAM",16)]:
            s.mode.set(mode)
            s.parameters()
            s.preview()
            self.assertEqual(len(np.unique(a.points.round(4))),n)

    @unittest.skipUnless(sys.platform=="win32","Windows HackRF arguments")
    def test_amp(self):
        w=tk.Tk()
        w.withdraw()
        self.addCleanup(w.destroy)
        self.addCleanup(lambda:[w.after_cancel(job) for job in w.tk.call('after','info')])
        s=Studio(w)
        self.assertFalse(s.amp.get())
        s.capture(False)
        with patch("radios.shutil.which",return_value="mock"),patch("radios.windows_transfer") as pipe:
            for enabled in (True,False):
                s.amp.set(enabled)
                s.preview()
                play(*s.data,Event(),lambda msg:None)
                sequence(s.compile_track(),Event(),lambda msg:None)
                for call in pipe.call_args_list[-2:]:
                    cmd=call.args[0]
                    self.assertEqual(cmd[cmd.index("-a")+1],str(int(enabled)))
                    self.assertEqual(cmd[cmd.index("-p")+1],"0")

    @unittest.skipUnless(sys.platform=="win32","Windows binary pipe")
    def test_binary_pipe(self):
        reader="""import sys
with open(sys.argv[1],"rb") as pipe:
    for i in range(32):
        assert pipe.read(131072)==bytes(range(256))*512
    assert pipe.read(3)==b'end'
    assert pipe.read(262144)==bytes(262144)
    assert pipe.read(1)==b''
"""
        def chunks():
            for _ in range(32):
                yield bytes(range(256))*512
            yield b'end'
            yield bytes(262144)
        done=Event()
        windows_transfer([sys.executable,"-c",reader,"-"],chunks(),done,print)
        with self.assertRaisesRegex(RuntimeError,"exit 7"):
            windows_transfer([sys.executable,"-c","import sys;sys.exit(7)","-"],chunks(),done,print)
        def stopped():
            yield bytes(131072)
            done.set()
            yield bytes(131072)
        windows_transfer([sys.executable,"-c","import sys; assert len(open(sys.argv[1],'rb').read())==131072","-"],stopped(),done,print)

    def test_sequence(self):
        w=tk.Tk()
        w.withdraw()
        self.addCleanup(w.destroy)
        self.addCleanup(lambda:[w.after_cancel(job) for job in w.tk.call('after','info')])
        s=Studio(w)
        s.tab.set("Sequence")
        s.switch()
        for d in profiles:
            s.device.set(d)
            s.setup()
            self.assertFalse(s.track)
            s.dwell.delete(0,"end")
            s.dwell.insert(0,"2")
            for name in ("FM","QPSK"):
                s.mode.set(name)
                s.parameters()
                s.capture(False)
            s.move(-1)
            s.dwell.delete(0,"end")
            s.dwell.insert(0,"0.01")
            s.capture(True)
            s.select(1)
            self.assertEqual(s.mode.get(),"FM")
            s.preview()
            steps=s.compile_track()
            self.assertEqual([(m,t) for m,t,_ in steps],[("QPSK",.01),("FM",2)])
            s.lock(True)
            s.lock(False)
            stop=Event()
            if d==H:
                chunks=stream_blocks(steps,1000,stop,lambda _:None)
                a,b,c=next(chunks),next(chunks),next(chunks)
                self.assertEqual((len(a),len(b)),(20,4000))
                self.assertEqual(a,c)
                stop.set()
                self.assertEqual(list(chunks),[])
            else:
                calls=[]
                def fake(*args,duration):
                    calls.append(duration)
                    if len(calls)==3:
                        stop.set()
                with patch("radios.play",fake):
                    sequence(steps,stop,lambda _:None)
                self.assertEqual(calls,[.01,2,.01])
            if d==R:
                s.vars["offset"].set("3000")
                s.capture(False)
                s.select(0)
                s.vars["rate"].set("5")
                s.preview()
                with self.assertRaisesRegex(ValueError,"Step 3"):
                    s.compile_track()
            s.move(0)
            self.assertEqual(len(s.track),2 if d==R else 1)

    def test_routes(self):
        w=tk.Tk()
        w.withdraw()
        self.addCleanup(w.destroy)
        self.addCleanup(lambda:[w.after_cancel(job) for job in w.tk.call('after','info')])
        s=Studio(w)
        s.device.set(R)
        s.setup()
        s.mode.set("CW")
        s.parameters()
        stop=MagicMock()
        stop.is_set.return_value=False
        for route,suffix,channels in [("OUT1","1",[1]),("OUT2","2",[2]),("Both","",[1,2]),("Split I/Q","",[1,2])]:
            s.route.set(route)
            s.routing()
            s.preview()
            with patch("radios.socket.create_connection") as conn:
                play(*s.data,stop,lambda msg:None)
                cmds=[c.args[0].decode().strip() for c in conn.return_value.__enter__.return_value.sendall.call_args_list]
            self.assertIn(f"OUTPUT{suffix}:STATE ON",cmds)
            self.assertIn(f"SOUR{suffix}:TRig:INT",cmds)
            tables=[c for c in cmds if "TRAC" in c]
            self.assertEqual([int(c[4]) for c in tables],channels)
            for i,c in zip(channels,tables):
                samples=np.fromstring(c.split()[1],sep=",")
                if route=="Split I/Q":
                    np.testing.assert_allclose(samples,.75 if i==1 else 0)
                else:
                    np.testing.assert_allclose(samples,.75*np.cos(np.arange(16384)*np.pi/2),atol=1e-6)
        s.route.set("Both")
        s.routing()
        s.vars["offset"].set("0")
        s.preview()
        self.assertIsNone(s.data)

    def test_profiles(self):
        w=tk.Tk()
        w.withdraw()
        self.addCleanup(w.destroy)
        self.addCleanup(lambda:[w.after_cancel(job) for job in w.tk.call('after','info')])
        s=Studio(w)
        s.scope.winfo_width=lambda:800
        s.scope.winfo_height=lambda:600
        for d in profiles:
            s.device.set(d)
            s.setup()
            for m in fields:
                with self.subTest(device=d,mode=m):
                    s.mode.set(m)
                    s.parameters()
                    s.preview()
                    self.assertIsNotNone(s.data,s.msg["text"])
                    _,v,addr,z,edge=s.data
                    self.assertAlmostEqual(float(np.max(abs(z))),.75,places=5)
                    self.assertGreater(len(s.scope.find_all()),40)
                    with self.assertRaises(ValueError):
                        generate(d,m,dict(v,rate=0))
                    with self.assertRaises(ValueError):
                        generate(d,m,dict(v,offset=5000))
            stop=MagicMock()
            stop.is_set.return_value=False
            if d==H:
                stop.is_set.side_effect=[False,False,True]
            stop.wait.return_value=True
            adi=MagicMock()
            with patch.dict("sys.modules",adi=adi), patch("radios.socket.create_connection") as conn, patch("radios.shutil.which",return_value="mock"), patch("radios.subprocess.Popen") as proc:
                with patch("radios.windows_transfer") as pipe:
                    play(*s.data,stop,lambda msg:None)
                if d==H:
                    if sys.platform=="win32":
                        self.assertEqual(len(next(pipe.call_args.args[1])),2*len(z))
                    else:
                        self.assertEqual(len(proc.return_value.stdin.write.call_args.args[0]),2*len(z))
                elif d==R:
                    sent=[c.args[0] for c in conn.return_value.__enter__.return_value.sendall.call_args_list]
                    self.assertEqual(sent[-2],b"OUTPUT:STATE OFF\r\n")
                    self.assertEqual(sent[1].count(b","),16383)
                else:
                    adi.ad9361.return_value.tx.assert_called_once()
                    adi.ad9361.return_value.tx_destroy_buffer.assert_called_once()
