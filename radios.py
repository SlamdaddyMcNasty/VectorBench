import socket
import subprocess
import tempfile
import shutil
import sys
import time
import uuid
from signals import H,R,P,np

def sequence(steps,stop,status,repeats=0):
    # Each step contains the label, dwell in seconds and validated playback arguments.
    if steps[0][2][0]==H:
        play(*steps[0][2],stop,status,playlist=steps,repeats=repeats)
        return
    cycle=0
    while not stop.is_set() and (not repeats or cycle<repeats):
        cycle+=1
        for i,(name,seconds,args) in enumerate(steps,1):
            if stop.is_set():
                return
            status(f"Loading {i}/{len(steps)} · {name}")
            if name=="Gap":
                status("Gap")
                stop.wait(seconds)
                continue
            play(*args,stop,lambda _:status(f"TX {i}/{len(steps)} · {name}"),duration=seconds)

def stream_blocks(steps,fs,stop,status,repeats=0):
    blocks=[(name,round(seconds*fs),np.rint(args[3].view("<f4")*127).astype("i1").tobytes())
            for name,seconds,args in steps]
    cycle=0
    while not stop.is_set() and (not repeats or cycle<repeats):
        cycle+=1
        for i,(name,count,block) in enumerate(blocks,1):
            status(f"Streaming {i}/{len(blocks)} · {name}")
            remaining=count*2
            while remaining:
                if stop.is_set():
                    return
                yield block[:remaining]
                remaining-=min(remaining,len(block))

def windows_transfer(cmd,chunks,stop,status):
    """Pass a filename so hackrf_transfer uses fopen(..., "rb") on Windows."""
    import _winapi as win
    name=r"\\.\pipe\VectorBench-"+uuid.uuid4().hex
    cmd=[name if arg=="-" else arg for arg in cmd]
    def complete(op,proc):
        deadline=time.monotonic()+5
        try:
            while win.WaitForSingleObject(op.event,50)==win.WAIT_TIMEOUT:
                if stop.is_set():
                    return 0
                if proc.poll() is not None or time.monotonic()>deadline:
                    raise OSError("IQ pipe stalled or reader exited")
            size,error=op.GetOverlappedResult(True)
            if error:
                raise OSError(f"Windows pipe error {error}")
            return size
        finally:
            if win.WaitForSingleObject(op.event,0)==win.WAIT_TIMEOUT:
                op.cancel()
                op.GetOverlappedResult(True)

    with tempfile.TemporaryFile() as log:
        # Outbound byte pipe, reject remote clients, one local reader.
        handle=win.CreateNamedPipe(name,2|win.FILE_FLAG_OVERLAPPED,8,1,262144,0,0,0)
        proc=None
        failure=None
        try:
            proc=subprocess.Popen(cmd,stdin=subprocess.DEVNULL,stdout=log,stderr=log,
                                  creationflags=subprocess.CREATE_NO_WINDOW)
            complete(win.ConnectNamedPipe(handle,overlapped=True),proc)
            last=time.monotonic()
            sent=0
            for chunk in chunks:
                if stop.is_set():
                    break
                op,_=win.WriteFile(handle,chunk,overlapped=True)
                if complete(op,proc)!=len(chunk) and not stop.is_set():
                    raise OSError("Incomplete IQ write")
                sent+=len(chunk)
                now=time.monotonic()
                if now-last>=.5:
                    status(("rate",sent/(now-last)/1e6))
                    sent=0
                    last=now
        except OSError as err:
            if proc is None:
                raise
            failure=err
        finally:
            win.CloseHandle(handle)
            if proc is not None:
                try:
                    code=proc.wait(timeout=4)
                except subprocess.TimeoutExpired:
                    proc.kill()
                    proc.wait()
                    raise RuntimeError("HackRF transfer stalled. Verify RF output is off.")
        if code or (failure and not stop.is_set()):
            log.seek(0)
            detail=log.read().decode(errors="replace")
            raise RuntimeError(f"HackRF exit {code}. {failure or ''}\n{detail[:850]}\n{detail[850:][-450:]}")

def play(d,v,addr,z,edge,stop,status,duration=None,playlist=None,repeats=0):
    fs=round(v["rate"]*1e6)
    lo=round(v["lo"]*1e6)
    gain=v["gain"]
    def hold():
        status("TX requested • repeating buffer")
        stop.wait(duration)
    if stop.is_set():
        return
    if d==H:
        from benchtools import locate
        tool=locate("hackrf_transfer")
        if not tool:
            raise RuntimeError("Install HackRF tools and add hackrf_transfer to PATH")
        block=np.rint(z.view("<f4")*127).astype("i1").tobytes()
        cmd=[tool,"-t","-","-s",str(fs),"-f",str(lo),"-x",str(int(gain)),"-a","1" if v.get("amp") else "0","-p","0"]
        if sys.platform=="win32":
            from itertools import repeat
            chunks=stream_blocks(playlist,fs,stop,status,repeats) if playlist else repeat(block)
            status("HackRF · binary stream")
            return windows_transfer(cmd,chunks,stop,status)
        with tempfile.TemporaryFile() as log:
            proc=subprocess.Popen(cmd,stdin=subprocess.PIPE,stdout=log,stderr=log,
                                  creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
            try:
                status("HackRF transfer running")
                if playlist:
                    for chunk in stream_blocks(playlist,fs,stop,status,repeats):
                        proc.stdin.write(chunk)
                else:
                    while not stop.is_set():
                        proc.stdin.write(block)
            except OSError:
                if not stop.is_set():
                    log.seek(0)
                    raise RuntimeError("Transfer ended | "+log.read().decode(errors="replace")[-400:])
            finally:
                try:
                    proc.stdin.close()
                finally:
                    try:
                        proc.wait(timeout=3)
                    except subprocess.TimeoutExpired:
                        proc.terminate()
                        proc.wait()
                        raise RuntimeError("HackRF did not exit cleanly")
    elif d==R:
        route=v["route"]
        channels={"OUT1":(1,), "OUT2":(2,), "Both":(1,2), "Split I/Q":(1,2)}[route]
        suffix="" if len(channels)==2 else str(channels[0])
        with socket.create_connection((addr,5000),timeout=5) as sock:
            def send(msg):
                sock.sendall((msg+"\r\n").encode())
            send("GEN:RST")
            try:
                for i in channels:
                    data=z.imag if route=="Split I/Q" and i==2 else z.real
                    if stop.is_set():
                        return
                    src=f"SOUR{i}:"
                    send(src+"TRAC:DATA:DATA "+",".join("%.7f"%a for a in data))
                    send(src+"FUNC ARBITRARY")
                    send(src+f"FREQ:FIX {fs/len(z):.9f}")
                    send(src+f"VOLT {gain}")
                    send(src+"VOLT:OFFS 0")
                if not stop.is_set():
                    send(f"OUTPUT{suffix}:STATE ON")
                    send(f"SOUR{suffix}:TRig:INT")
                    hold()
            finally:
                send("OUTPUT:STATE OFF")
                send("GEN:RST")
    else:
        import adi
        radio=adi.ad9361(uri=addr)
        radio.tx_enabled_channels=[0]
        radio.sample_rate=fs
        radio.tx_lo=lo
        radio.tx_rf_bandwidth=int(min(20e6 if d==P else 56e6,max(1e6,edge*2400)))
        radio.tx_hardwaregain_chan0=gain
        radio.tx_cyclic_buffer=True
        if not stop.is_set():
            try:
                radio.tx(z*16383)
                hold()
            finally:
                radio.tx_destroy_buffer()
