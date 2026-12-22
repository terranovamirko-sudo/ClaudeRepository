# Compiles the program, which stays in memory, and starts it. Nothing is installed.
param([switch]$ConWindows, [switch]$Nascosto)
$ErrorActionPreference = 'Stop'
if (-not $Nascosto) {
    # Goes on in a second PowerShell without the black window
    $more = if ($ConWindows) { ' -ConWindows' }
    Start-Process powershell.exe -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Nascosto$more"
    exit
}
# Windows hides the first window of a program that was started like this: an empty one takes its place
Add-Type -AssemblyName System.Windows.Forms
$first = New-Object Windows.Forms.Form
$first.Show()
$first.Dispose()
try {
    Add-Type -LiteralPath (Get-ChildItem -LiteralPath $PSScriptRoot -Filter *.cs).FullName `
        -ReferencedAssemblies System, System.Core, System.Drawing, System.Windows.Forms, System.IO.Compression, System.IO.Compression.FileSystem
    [JwSync.Program]::Start((Split-Path -Parent $PSScriptRoot), $ConWindows)
}
catch {
    [Windows.Forms.MessageBox]::Show("Il programma non può partire:`n`n$_", 'Sincronizza JW Library') | Out-Null
}
