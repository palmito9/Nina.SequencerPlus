@echo off
rem Sequencer+ v4 test helper (SPTEST). Exits with the code given as the first argument, 0 if none.
rem A second argument is first written to the user environment variable NINAESRC (reg add: unlike setx it
rem broadcasts nothing), which Sequencer+'s External Script + then returns instead of the exit code.
rem Used by LG-R01 (Repeat Until All Succeed, through NINA's External Script) and LG-XS01..XS03 (External Script +).
if not "%~2"=="" reg add HKCU\Environment /v NINAESRC /t REG_SZ /d %~2 /f >nul
if "%~1"=="" exit 0
exit %~1
