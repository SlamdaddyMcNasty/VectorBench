import os,sys,shutil,subprocess
from pathlib import Path

folder=""

def locate(tool):
    if folder and (Path(folder)/(tool+".exe")).is_file():
        return str(Path(folder)/(tool+".exe"))
    found=shutil.which(tool)
    if found:
        return found
    roots=[Path.home()/"radioconda",Path(os.getenv("ProgramData","C:/ProgramData"))/"radioconda"]
    for root in roots:
        path=root/"Library"/"bin"/(tool+".exe")
        if path.is_file():
            return str(path)

def diagnostic():
    path=locate("hackrf_info")
    if not path:
        return "HackRF tools missing. Start from radioconda Prompt or install radioconda."
    result=subprocess.run([path],capture_output=True,text=True,errors="replace",timeout=10,
                          creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
    return f"{path}\nTransfer utility: {locate('hackrf_transfer')}\n"+result.stdout+result.stderr

