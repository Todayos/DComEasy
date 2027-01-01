param([string]$ValidationRoot = (Join-Path $PSScriptRoot '..'), [switch]$FullSuite,
    [ValidateSet('monitoring-storage-only', 'monitoring-report-only', 'monitoring-report-queue-only', 'monitoring-ui-only', 'monitoring-lifecycle-only', 'monitoring-visual-only', 'opc-nodes-only', 'release-screenshots', 'tool-layout-only', 'config-preview-only', 'text-overflow-only', 'dialog-scroll-only', 'report-only')]
    [string]$OnlyCheck, [string]$ScreenshotDirectory = '', [switch]$MonitoringDemoOnly,
    [ValidateSet('zh-CN', 'en-US')][string]$ScreenshotLanguage = 'zh-CN')
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetTempPath()
if ($ScreenshotDirectory) { $ScreenshotDirectory = [IO.Path]::GetFullPath($ScreenshotDirectory) }
$executable = Join-Path $ValidationRoot 'tests\DComEasy.App.UiTests\bin\Debug\net10.0-windows\win-x86\DComEasy.App.UiTests.exe'
if (-not (Test-Path $executable)) { throw "Validation executable not found: $executable" }
$logs = Join-Path $ValidationRoot 'monitoring-validation'
New-Item -ItemType Directory -Force $logs | Out-Null
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class MonitoringIsolatedDesktop {
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct StartupInfo {
  public int cb; public string reserved,desktop,title;
  public int x,y,xSize,ySize,xCount,yCount,fill,flags;
  public short show,reservedSize; public IntPtr reservedBytes,input,output,error;
 }
 [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public IntPtr process,thread; public uint processId,threadId; }
 [StructLayout(LayoutKind.Sequential)] struct BasicLimits {
  public long processTime,jobTime; public uint flags; public UIntPtr minWorking,maxWorking;
  public uint activeProcesses; public UIntPtr affinity; public uint priority,scheduling;
 }
 [StructLayout(LayoutKind.Sequential)] struct IoCounters { public ulong readOps,writeOps,otherOps,readBytes,writeBytes,otherBytes; }
 [StructLayout(LayoutKind.Sequential)] struct JobLimits {
  public BasicLimits basic; public IoCounters io; public UIntPtr processMemory,jobMemory,peakProcess,peakJob;
 }
 [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr sa,string name);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int kind,ref JobLimits limits,uint size);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll",SetLastError=true)] static extern uint ResumeThread(IntPtr thread);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr sa);
 [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcess(string app,StringBuilder command,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref StartupInfo si,out ProcessInfo pi);
 [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
 [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr handle,out uint code);
 [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr handle,uint code);
 [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
 public static int Run(string executable,string arguments,string log) {
  var desktop=CreateDesktop("DComEasy.SidebarValidation",IntPtr.Zero,IntPtr.Zero,0,0x01ff,IntPtr.Zero);
  if(desktop==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
  try {
   var job=CreateJobObject(IntPtr.Zero,null);
   if(job==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
   try {
   var limits=new JobLimits(); limits.basic.flags=0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
   if(!SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(JobLimits)))) throw new System.ComponentModel.Win32Exception();
   var si=new StartupInfo { cb=Marshal.SizeOf(typeof(StartupInfo)), desktop="DComEasy.SidebarValidation" };
   ProcessInfo pi;
   var cmd=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"cmd.exe");
   var command=new StringBuilder("\""+cmd+"\" /d /s /c \"\""+executable+"\" "+arguments+" > \""+log+"\" 2>&1\"");
   if(!CreateProcess(cmd,command,IntPtr.Zero,IntPtr.Zero,false,0x08000004,IntPtr.Zero,System.IO.Path.GetDirectoryName(executable),ref si,out pi)) throw new System.ComponentModel.Win32Exception();
   try {
    if(!AssignProcessToJobObject(job,pi.process)) { TerminateProcess(pi.process,2); throw new System.ComponentModel.Win32Exception(); }
    if(ResumeThread(pi.thread)==0xffffffff) throw new System.ComponentModel.Win32Exception();
    if(WaitForSingleObject(pi.process,120000)!=0) {
     // The process belongs exclusively to this validation invocation.
     TerminateProcess(pi.process,2);
     throw new TimeoutException("Isolated monitoring validation timed out; inspect its log.");
    }
    uint code; if(!GetExitCodeProcess(pi.process,out code)) throw new System.ComponentModel.Win32Exception();
    return (int)code;
   } finally { CloseHandle(pi.thread); CloseHandle(pi.process); }
   } finally { CloseHandle(job); } // Owns and cleans up the entire validation process tree.
  } finally { CloseDesktop(desktop); }
 }
}
'@
$checks = @('monitoring-storage-only', 'monitoring-report-only', 'monitoring-report-queue-only', 'monitoring-ui-only', 'monitoring-lifecycle-only', 'monitoring-visual-only')
if ($FullSuite) { $checks = @('full-ui') }
elseif ($OnlyCheck) { $checks = @($OnlyCheck) }
foreach ($check in $checks) {
    $arguments = if ($check -eq 'full-ui') { '' }
        elseif (@('tool-layout-only', 'text-overflow-only', 'dialog-scroll-only') -contains $check -and $ScreenshotDirectory) {
            if (-not $ScreenshotDirectory.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Layout screenshots must be saved under the system temporary directory.'
            }
            '--' + $check + ' "' + $ScreenshotDirectory + '"'
        }
        elseif ($check -eq 'release-screenshots') {
            if (-not $ScreenshotDirectory.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Release screenshots must be saved under the system temporary directory.'
            }
            if ($MonitoringDemoOnly) { $env:DCOMEASY_CAPTURE_MONITORING_ONLY = '1' }
            '--release-screenshots "' + $ScreenshotDirectory + '" ' + $ScreenshotLanguage
        }
        else { '--' + $check }
    $log = Join-Path $logs ($check + '.log')
    $code = [MonitoringIsolatedDesktop]::Run($executable, $arguments, $log)
    if (Test-Path $log) { Get-Content $log }
    Write-Output "$check exit code: $code"
    if ($code -ne 0) { exit $code }
}
exit 0
