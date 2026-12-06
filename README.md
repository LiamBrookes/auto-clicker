# Auto Clicker

A Windows desktop utility that repeats mouse clicks, moves the mouse horizontally for a slow camera spin, and repeats one or more keys.

| Shortcut | Feature |
| --- | --- |
| **F6** | Auto click with a configurable button, interval, and hold time |
| **F7** | Slow rightward spin with adjustable speed |
| **F8** | Key repeat with a configurable interval and comma-separated keys |

The three features can run together. Use the checkboxes or shortcuts to toggle them. The default repeat keys are **E** and **Space**. Focus the target app to use slow spin or key repeat.

## Build on Windows

From PowerShell in the repository directory, run the .NET Framework C# compiler and open the resulting executable.

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ '/out:Auto Clicker.exe' /reference:System.Windows.Forms.dll /reference:System.Drawing.dll AutoClicker.cs
```
