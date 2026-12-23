$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cs = [IO.File]::ReadAllText((Join-Path $root 'AtlasLive.cs'))
function Get-ClockSource([string]$begin,[string]$end){
 $start=$cs.IndexOf($begin,[StringComparison]::Ordinal)
 $finish=$cs.IndexOf($end,$start,[StringComparison]::Ordinal)
 if($start -lt 0 -or $finish -lt $start){throw "Missing block $begin"}
 return $cs.Substring($start,$finish-$start)
}
$clock=Get-ClockSource ' static string ClockDigits(' ' static string ReadCell('
$light=Get-ClockSource ' static int Light(Color c)' ' static Point NextButton('
$ocr=Get-ClockSource ' static string Recognize(Bitmap b,' ' static int ReadOCR()'
$csHeader=@'
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Text.RegularExpressions;
class ClockChecks {
 sealed class Word{public string t;public int x,y,w,h;}
 [ThreadStatic] static Windows.Media.Ocr.OcrEngine engine;
'@
$testcode=@'
 static int Main(){
  if(ClockDigits("OI O4 47")!="01:04:47"||ClockDigits("01 05 15")!="01:05:15")return 11;
  if(ClockDigits("021261")!=""||ClockDigits("240000")!=""||ClockDigits("X10447")!=""||ClockDigits("1201")!="")return 12;
  Console.WriteLine("PASS strict clock validation, separated digits and O/I");
  using(var b=new Bitmap(500,92))using(var g=Graphics.FromImage(b)){
   g.Clear(Color.White);
   var anchor=new Word{x=30,y=27,w=195,h=32};
   if(ReadClock(b,new Rectangle(0,0,b.Width,b.Height),anchor)!="")return 13;
   using(var f=new Font("Arial",32,FontStyle.Bold,GraphicsUnit.Pixel)){
    g.DrawString("2024-02-11 01:04:47",f,Brushes.Gray,30,22);
    g.Flush();
    var value=ReadClock(b,new Rectangle(0,0,b.Width,b.Height),anchor);
    if(value!="01:04:47"){Console.Error.WriteLine("ReadClock sample result: "+value);return 14;}
    Console.WriteLine("PASS ReadClock isolated sample 01:04:47");
   }
  }
  return 0;
 }
}
'@
$system = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$pf=[Environment]::GetFolderPath('ProgramFilesX86')
$winmd=Get-ChildItem -LiteralPath "$pf\Windows Kits\10\UnionMetadata" -Filter 'Windows.winmd' -File -Recurse | Where-Object { $_.Directory.Name -match '^10[.]0[.]\d+[.]\d+"$pf\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$rt=Join-Path $framework 'System.Runtime.WindowsRuntime.dll'
if(!(Test-Path -LiteralPath $rt)){$rt=Join-Path $system 'System.Runtime.WindowsRuntime.dll'}
if(!(Test-Path -LiteralPath $rt)){$rt=(Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Runtime.WindowsRuntime" -Filter 'System.Runtime.WindowsRuntime.dll' -Recurse | Select-Object -First 1).FullName}
if(!$rt){throw 'Windows SDK or WinRT OCR is unavailable'}
$source=($csHeader,$light,$clock,$ocr,$testcode) -join [Environment]::NewLine
$temp=Join-Path $env:RUNNER_TEMP 'WishClockTests'
New-Item -ItemType Directory -Force -Path $temp | Out-Null
[IO.File]::WriteAllText("$temp\ClockChecks.cs",$source)
$metadata=@("/reference:$($winmd.FullName)")
& "$system\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$temp\ClockChecks.exe" /reference:System.Drawing.dll "/reference:$rt" "/reference:$framework\Facades\System.Runtime.dll" "/reference:$framework\Facades\System.Runtime.InteropServices.WindowsRuntime.dll" @metadata "$temp\ClockChecks.cs"
if($LASTEXITCODE -ne 0){
 $metadata=@(Get-ChildItem -LiteralPath "$env:WINDIR\System32\WinMetadata" -Filter 'Windows.*.winmd' -File | ForEach-Object {"/reference:$($_.FullName)"})
 & "$system\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$temp\ClockChecks.exe" /reference:System.Drawing.dll "/reference:$rt" "/reference:$framework\Facades\System.Runtime.dll" "/reference:$framework\Facades\System.Runtime.InteropServices.WindowsRuntime.dll" @metadata "$temp\ClockChecks.cs"
}
if($LASTEXITCODE -ne 0){throw 'Failed to compile isolated clock tests'}
& "$temp\ClockChecks.exe"
if($LASTEXITCODE -ne 0){throw "Clock tests failed ($LASTEXITCODE)"}
 } | Sort-Object -Property Length -Descending | Select-Object -First 1
Write-Output $winmd.FullName
$framework="$pf\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$rt=Join-Path $framework 'System.Runtime.WindowsRuntime.dll'
if(!(Test-Path -LiteralPath $rt)){$rt=Join-Path $system 'System.Runtime.WindowsRuntime.dll'}
if(!(Test-Path -LiteralPath $rt)){$rt=(Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Runtime.WindowsRuntime" -Filter 'System.Runtime.WindowsRuntime.dll' -Recurse | Select-Object -First 1).FullName}
if(!$contract -or !$foundation -or !$rt){throw 'Windows SDK or WinRT OCR is unavailable'}
$source=($csHeader,$light,$clock,$ocr,$testcode) -join [Environment]::NewLine
$temp=Join-Path $env:RUNNER_TEMP 'WishClockTests'
New-Item -ItemType Directory -Force -Path $temp | Out-Null
[IO.File]::WriteAllText("$temp\ClockChecks.cs",$source)
& "$system\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$temp\ClockChecks.exe" /reference:System.Drawing.dll "/reference:$rt" "/reference:$framework\Facades\System.Runtime.dll" "/reference:$framework\Facades\System.Runtime.InteropServices.WindowsRuntime.dll" "/reference:$($contract.FullName)" "/reference:$($foundation.FullName)" "$temp\ClockChecks.cs"
if($LASTEXITCODE -ne 0){throw 'Failed to compile isolated clock tests'}
& "$temp\ClockChecks.exe"
if($LASTEXITCODE -ne 0){throw "Clock tests failed ($LASTEXITCODE)"}
