@echo off
rem Sequencer+ v4 test helper (SPTEST). Exits with the code given as the first argument, 0 if none.
rem Used by test LG-R01 (Repeat Until All Succeed) through NINA's External Script instruction.
if "%~1"=="" exit 0
exit %~1
