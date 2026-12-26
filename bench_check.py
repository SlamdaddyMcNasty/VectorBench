"""Non-transmitting preflight for the Windows HackRF bench."""
import shutil
import subprocess
import sys
from pathlib import Path


def main():
    print("Python", sys.version, sys.executable, flush=True)
    if sys.version_info < (3, 10):
        print("Use Python 3.10 or newer.")
        return 1
    tests = subprocess.run([sys.executable, "-m", "unittest", "-v", "test_bench"],
                           cwd=Path(__file__).resolve().parent)
    if tests.returncode:
        return 1
    for command in ("hackrf_transfer", "hackrf_info"):
        path = shutil.which(command)
        if not path:
            print("Missing", command, "- check the radioconda Prompt and installation.")
            return 1
        print(command, path)
    try:
        info = subprocess.run([shutil.which("hackrf_info")], capture_output=True,
                              text=True, errors="replace", timeout=15)
    except (OSError, subprocess.TimeoutExpired) as exc:
        print(exc)
        return 1
    report = info.stdout + info.stderr
    print(report)
    if info.returncode or report.lower().count("serial number:") != 1 or "hackrf one" not in report.lower():
        print("Could not verify exactly one HackRF One. Check USB, WinUSB and other SDR apps.")
        return 1
    print("Offline tests passed and one HackRF One detected. No RF stream was started.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
