param(
    # The check to run: a PowerShell script that starts Gumption, drives and audits it,
    # and stops it.
    [Parameter(Mandatory)] [string] $Script,
    # The script's arguments, each one whole: a path with spaces in it is one argument.
    [string[]] $Arguments = @(),
    [int] $TimeoutSeconds = 600
)

# Runs a check on a desktop of its own, one that is never shown. A window there cannot take
# the keyboard from whoever is using this computer, since Windows gives keys only to the
# desktop on the screen. A modal dialog, such as Stations or Settings, takes the foreground
# when it opens and keeps it while it is open, so a check of one run on the desktop in use
# sends that person's typing into it.
#
# The script's output, its errors included, is printed when it ends. Whatever it started
# that still has a window on that desktop is then stopped, since nobody could see it there
# to close it. The exit code is the script's, or 1 if it ran out of time.
$ErrorActionPreference = 'Stop'
if (-not ('UiDesktop' -as [type])) {
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class UiDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO {
        public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, uint flags, uint access, IntPtr sa);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool CloseDesktop(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desktop, EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags,
        IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetHandleInformation(IntPtr h, uint mask, uint flags);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] public static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] public static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

    public static IntPtr Make(string name) {
        // GENERIC_ALL, so this process can start programs there and list their windows.
        IntPtr d = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (d == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return d;
    }

    // Started on the desktop with no console window, writing to the file whose handle is given.
    public static PROCESS_INFORMATION Run(string exe, string cmd, string desktop, string dir, IntPtr output) {
        // HANDLE_FLAG_INHERIT, for this handle alone.
        if (!SetHandleInformation(output, 1, 1)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        var si = new STARTUPINFO();
        si.cb = Marshal.SizeOf(si);
        si.lpDesktop = desktop;
        si.dwFlags = 0x100; // STARTF_USESTDHANDLES
        si.hStdOutput = output;
        si.hStdError = output;
        PROCESS_INFORMATION pi;
        // CREATE_NO_WINDOW
        if (!CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, true, 0x08000000, IntPtr.Zero, dir, ref si, out pi))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return pi;
    }

    public static int[] WindowOwners(IntPtr desktop) {
        var pids = new HashSet<int>();
        EnumDesktopWindows(desktop, (h, l) => { int pid; GetWindowThreadProcessId(h, out pid); pids.Add(pid); return true; }, IntPtr.Zero);
        var list = new int[pids.Count];
        pids.CopyTo(list);
        return list;
    }
}
'@
}

# Whether the process was started by the one given, or by what that one started.
function Test-StartedBy([int] $id, [int] $by) {
    for ($i = 0; $i -lt 8 -and $id -gt 0; $i++) {
        $parent = (Get-CimInstance Win32_Process -Filter "ProcessId = $id" -ErrorAction SilentlyContinue).ParentProcessId
        if ($parent -eq $by) { return $true }
        $id = [int]$parent
    }
    return $false
}

# Quoted as CommandLineToArgvW reads it, so each argument arrives whole.
function ConvertTo-Argument([string] $value) {
    if ($value -and $value -notmatch '[\s"]') { return $value }
    $quoted = $value -replace '(\\*)"', '$1$1\"' -replace '(\\+)$', '$1$1'
    return "`"$quoted`""
}

$path = (Resolve-Path $Script).Path
$name = "GumptionUi-$PID"
$log = Join-Path ([IO.Path]::GetTempPath()) "$name.log"
$desktop = [UiDesktop]::Make($name)
$file = [IO.File]::Open($log, 'Create', 'Write', 'ReadWrite')
$code = 1
$started = $null
$said = @()
try {
    $pwsh = (Get-Process -Id $PID).Path
    $command = (@($pwsh, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $path) + $Arguments |
        ForEach-Object { ConvertTo-Argument $_ }) -join ' '
    $started = [UiDesktop]::Run($pwsh, $command, "WinSta0\$name", (Get-Location).Path, $file.SafeFileHandle.DangerousGetHandle())
    if ([UiDesktop]::WaitForSingleObject($started.hProcess, [uint32]($TimeoutSeconds * 1000)) -ne 0) {
        [void][UiDesktop]::TerminateProcess($started.hProcess, 1)
        [void][UiDesktop]::WaitForSingleObject($started.hProcess, 5000)
        $timedOut = $true
    }
    else {
        $exit = [uint32]0
        [void][UiDesktop]::GetExitCodeProcess($started.hProcess, [ref] $exit)
        $code = [int]$exit
    }
    [void][UiDesktop]::CloseHandle($started.hThread)
    [void][UiDesktop]::CloseHandle($started.hProcess)
}
finally {
    # Before the log is read: a program the script started may hold it open.
    foreach ($owner in [UiDesktop]::WindowOwners($desktop)) {
        $left = Get-Process -Id $owner -ErrorAction SilentlyContinue
        if (-not $left -or $owner -eq $PID) { continue }
        if ($started -and (Test-StartedBy $owner $started.dwProcessId)) {
            Stop-Process -Id $owner -Force
            $said += "stopped $($left.ProcessName) ($owner), which the check left running on its desktop"
        }
        else {
            $said += "$($left.ProcessName) ($owner) has a window on the check's desktop and was not started by it, so it is left alone"
        }
    }
    $file.Dispose()
    Get-Content $log
    Remove-Item $log -ErrorAction SilentlyContinue
    [void][UiDesktop]::CloseDesktop($desktop)
}
$said
if ($timedOut) { "the check ran out of time after $TimeoutSeconds s and was stopped" }
exit $code
