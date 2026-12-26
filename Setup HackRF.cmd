@echo off
setlocal
cd /d "%~dp0"
if not defined CONDA_PREFIX goto prompt
python -c "import sys; assert sys.version_info >= (3,10); import tkinter,numpy,PIL"
if errorlevel 1 (
    call mamba install numpy tk pillow
    if errorlevel 1 goto failed
)
python bench_check.py
if errorlevel 1 goto failed
echo To start here, run python studio.py
if not exist "%CONDA_PREFIX%\condabin\conda.bat" goto done
> "Launch HackRF.cmd" echo @echo off
>> "Launch HackRF.cmd" echo call "%CONDA_PREFIX%\condabin\conda.bat" activate "%CONDA_PREFIX%"
>> "Launch HackRF.cmd" echo if errorlevel 1 exit /b 1
>> "Launch HackRF.cmd" echo cd /d "%%~dp0"
>> "Launch HackRF.cmd" echo python studio.py
>> "Launch HackRF.cmd" echo if errorlevel 1 pause
echo Created Launch HackRF.cmd for future sessions.
:done
exit /b 0
:prompt
echo Open radioconda Prompt from Start, then run this script there.
:failed
echo Setup incomplete. See START HERE.txt.
pause
exit /b 1
