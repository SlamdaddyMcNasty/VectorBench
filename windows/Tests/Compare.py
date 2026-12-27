"""Cross-check the Windows DLL against the preserved Python 1.4 implementation."""
from pathlib import Path
import ctypes as c
import sys
import numpy as np

windows=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(windows.parent))
from signals import generate, fields, H

dll=c.CDLL(str(windows/"Engine/bin/Release/Engine.dll"))
buf=np.ctypeslib.ndpointer(dtype=np.float32,flags="C_CONTIGUOUS")
dll.waveform.argtypes=[c.c_int,c.c_int]+[c.c_double]*8+[c.c_int,c.c_uint32,c.c_double,buf]
dll.spectrum.argtypes=[buf,buf]
for rate in (8,10,12.5,20):
    for kind,name in enumerate(["Idle","CW","QPSK","FM","Chirp","AM","PM","DSB-SC","USB","LSB","BPSK","16-QAM","64-QAM"]):
        data=np.empty(65536,np.complex64)
        args=dict(rate=rate,lo=915,gain=0.,level=.75,offset=123.4,**fields.get(name,{}))
        assert dll.waveform(kind,int(rate*1e6),123400,.75,250000,.35,20000,75000,.6,1000000,4,42,1,data.view("f4"))==0
        if name=="Idle":
            assert not data.any()
            continue
        ref,info,edge=generate(H,name,args)
        if kind not in (2,10,11,12):
            np.testing.assert_allclose(data,ref,atol=1e-6,rtol=1e-6,err_msg=name)
        else:
            # Digital test generators have different PRNGs and pulse shaping implementations.
            # Compare the occupied bandwidth of each realization instead of its exact bits.
            def occupied(z):
                power=abs(np.fft.fftshift(np.fft.fft(z.astype(complex))))**2
                cdf=np.cumsum(power)
                a,b=np.searchsorted(cdf,cdf[-1]*np.array([.005,.995]))
                return b-a+1
            assert abs(occupied(data)/occupied(ref)-1)<.08,(name,rate)
        db=np.empty(65536,np.float32)
        width=dll.spectrum(data.view("f4"),db)
        win=np.hanning(65536)
        expect=20*np.log10(np.maximum(1e-12,abs(np.fft.fftshift(np.fft.fft(data*win)))/win.sum()))
        np.testing.assert_allclose(np.maximum(-100,db),np.maximum(-100,expect),atol=.001)
    print(f"{rate} MS/s — analog IQ, digital bandwidth and Hann spectrum passed")
