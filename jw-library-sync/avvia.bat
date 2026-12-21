@echo off
title JW Library (telefono)
if not exist "%~dp0jw-library-sync.ps1" (
  echo Estrai prima tutta la cartella dal file zip, poi riapri avvia.bat da li'.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0jw-library-sync.ps1"
