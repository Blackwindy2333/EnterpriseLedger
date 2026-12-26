@echo off
rem ===========================================================================
rem  EnterpriseLedger - one-click build (double-click this file)
rem  Builds Release x86 and verifies the green-folder output.
rem  Usage:
rem    build.cmd                 compile and pause at the end (double-click)
rem    build.cmd -NoPause        compile without waiting for a key (CLI / CI)
rem    build.cmd -NoMirror       restore from nuget.org instead of the mirror
rem  Details: scripts\build-release.ps1 and README.md section 3.1
rem ===========================================================================
setlocal
title EnterpriseLedger Build (Release x86)

powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build-release.ps1" %*
set "EXITCODE=%ERRORLEVEL%"
exit /b %EXITCODE%
