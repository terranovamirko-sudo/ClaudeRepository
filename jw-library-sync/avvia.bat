@echo off
title Sincronizza JW Library
if not exist "%~dp0programma\avvio.ps1" (
  echo Estrai prima tutta la cartella dal file zip, poi riapri avvia.bat da li'.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0programma\avvio.ps1" %1
