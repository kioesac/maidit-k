param(
    [string]$AppDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$ToolsDirectory = "$env:LOCALAPPDATA\maidit-k\tools"
)
$ErrorActionPreference = 'Stop'
$sourceDirectory = $PSScriptRoot
$appDirectory = (Resolve-Path -LiteralPath $AppDirectory).Path
$probeDirectory = Join-Path $env:LOCALAPPDATA 'Temp\maidit-k\editor-ui-check'
$probeApp = Join-Path $probeDirectory 'maidit-k'
if (!(Test-Path -LiteralPath $probeApp)) {
    New-Item -ItemType Directory -Path $probeDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $probeApp -Force | Out-Null
    Get-ChildItem -LiteralPath $appDirectory -Force | Where-Object Name -notin @('.git','.autosave','dist','graphify-out','src') | Copy-Item -Destination $probeApp -Recurse
}
$editorSource = Join-Path $appDirectory 'MajdataEdit.dll'
Copy-Item -LiteralPath $editorSource -Destination (Join-Path $probeApp 'MajdataEdit.dll') -Force
Copy-Item -LiteralPath (Join-Path $appDirectory 'maidit-k.exe') -Destination $probeApp -Force
Copy-Item -LiteralPath (Join-Path $appDirectory 'MajdataPreview.dll') -Destination $probeApp -Force
Copy-Item -LiteralPath (Join-Path $appDirectory 'MajdataEdit.deps.json') -Destination (Join-Path $probeApp 'MajdataEdit.deps.json') -Force
$dependencyPath = Join-Path $probeApp 'MajdataEdit.deps.json'
$dependencies = Get-Content -LiteralPath $dependencyPath -Raw | ConvertFrom-Json
$target = $dependencies.targets.PSObject.Properties[$dependencies.runtimeTarget.name].Value
$target.'MajdataEdit/4.3.1'.dependencies | Add-Member -NotePropertyName VerifyEditorUi -NotePropertyValue '1.0.0'
$target | Add-Member -NotePropertyName 'VerifyEditorUi/1.0.0' -NotePropertyValue ([pscustomobject]@{runtime=[pscustomobject]@{'VerifyEditorUi.dll'=[pscustomobject]@{}}})
$dependencies.libraries | Add-Member -NotePropertyName 'VerifyEditorUi/1.0.0' -NotePropertyValue ([pscustomobject]@{type='project';serviceable=$false;sha512=''})
$dependencies | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $dependencyPath -Encoding UTF8
$runningFile = Join-Path $probeApp 'PROGRAM_RUNNING'
if (Test-Path -LiteralPath $runningFile) { Remove-Item -LiteralPath $runningFile }
$settingsPath = Join-Path $probeApp 'EditorSetting.json'
$settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
$settings.AutoCheckUpdate = $false
$settings | ConvertTo-Json | Set-Content -LiteralPath $settingsPath -Encoding UTF8

$ffmpeg = Join-Path $appDirectory 'MajdataView_Data\StreamingAssets\ffmpeg.exe'
# The mixed chart has 48000Hz music, which used to show a warning. The mine chart has an .mp3 file
# with a changing bitrate and no length tag, so its length and jumps are only right after a full scan.
$tone = 'sine=frequency=440:duration=16:sample_rate='
$tracks = @{
    ordinary = 'ogg',"${tone}44100",@('-c:a','libvorbis')
    mines = 'mp3','aevalsrc=if(lt(t\,8)\,0\,random(0)-0.5):duration=16:sample_rate=44100',@('-c:a','libmp3lame','-write_xing','0')
    mixed = 'ogg',"${tone}48000",@('-c:a','libvorbis')
}
foreach ($name in $tracks.Keys) {
    $extension,$sound,$codec = $tracks[$name]
    $audio = Join-Path $probeDirectory "fixture-$name.$extension"
    if (Test-Path -LiteralPath $audio) { continue }
    & $ffmpeg -hide_banner -loglevel error -f lavfi -i $sound -ac 2 @codec -q:a 2 $audio
    if ($LASTEXITCODE -ne 0) { throw 'Could not generate fixture audio.' }
}
$fixtures = @{
    ordinary = '(120){8}1,2b,3x,4h[4:1],A1,C,Ch[4:1],1-5[4:1],2p6[4:1],3w7[4:1],1/5,2/6,7^6s2^3[8:3],1-3[8:1]-7[120#1.25],,,E'
    mines = '(120){8}1m,2bm,3$m,4mh[4:1],A1m,Cm,Ch[4:1]m,1m-5m[4:1],2-6[4:1]m,3mw7m[4:1],1m/5m,2m/6m,7m^6s2^3m[8:3],1-3m[8:1]-7[120#1.25],,,E'
    mixed = '(120){8}1m/5,2/6m,3x/7m,4mh[4:1],A1m/B2,Cm/Ch[4:1],1m-5[4:1],2-6m[4:1],3w7[4:1]m,1m/5b,2h[4:1]/6mh[4:1],,7^6s2^3[8:3],1m-3[8:1]-7[120#1.25]m,,,E'
}
foreach ($name in $fixtures.Keys) {
    $fixtureDirectory = Join-Path $probeDirectory $name
    New-Item -ItemType Directory -Path $fixtureDirectory -Force | Out-Null
    # The editor opens a chart where the last run left it, which moves closer to the end of the song each time.
    $lastPosition = Join-Path $fixtureDirectory 'majSetting.json'
    if (Test-Path -LiteralPath $lastPosition) { Remove-Item -LiteralPath $lastPosition }
    $extension = $tracks[$name][0]
    Copy-Item -LiteralPath (Join-Path $probeDirectory "fixture-$name.$extension") -Destination (Join-Path $fixtureDirectory "track.$extension") -Force
    $content = "&title=Mine Update $name`r`n&artist=Verification`r`n&des=Verification`r`n&first=0`r`n&lv_1=1`r`n&lv_5=1`r`n&inote_1=" + $fixtures[$name] + "`r`n&inote_5=" + $fixtures[$name] + "`r`n"
    [System.IO.File]::WriteAllText((Join-Path $fixtureDirectory 'maidata.txt'),$content)
}

$runtimeDirectory = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.NETCore.App\6.0.36'
$desktopDirectory = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App\6.0.36'
$referenceArguments = @(Get-ChildItem -LiteralPath $runtimeDirectory -Filter '*.dll' | Where-Object {
    ($_.Name -like 'System*.dll' -and $_.Name -notlike '*.Native.dll') -or $_.Name -eq 'mscorlib.dll' -or $_.Name -eq 'netstandard.dll'
} | ForEach-Object { '/reference:' + $_.FullName })
$referenceArguments += @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll','System.Xaml.dll') | ForEach-Object { '/reference:' + (Join-Path $desktopDirectory $_) }
& (Join-Path $toolsDirectory 'roslyn\tasks\net472\csc.exe') /nologo /target:library /nostdlib+ /optimize+ "/out:$probeApp\VerifyEditorUi.dll" @referenceArguments "/reference:$probeApp\Bass.Net.dll" (Join-Path $sourceDirectory 'VerifyEditorUi.cs')
if ($LASTEXITCODE -ne 0) { throw 'Editor UI verifier compilation failed.' }

Add-Type -Path (Join-Path $sourceDirectory 'Mono.Cecil.dll')
$reader = New-Object Mono.Cecil.ReaderParameters
$reader.InMemory = $true
$editorPath = Join-Path $probeApp 'MajdataEdit.dll'
$editor = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($editorPath,$reader)
$checks = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $probeApp 'VerifyEditorUi.dll'))
$checkType = $checks.MainModule.Types | Where-Object Name -eq 'VerifyEditorUi'
$hook = $editor.MainModule.ImportReference(($checkType.Methods | Where-Object Name -eq 'Schedule'))
$startViewer = ($editor.MainModule.Types | Where-Object Name -eq 'MainWindow').Methods | Where-Object Name -eq 'CheckAndStartView'
$startViewer.Body.Instructions.Clear()
$startViewer.Body.ExceptionHandlers.Clear()
$processor = $startViewer.Body.GetILProcessor()
$processor.Append([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0))
$processor.Append([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret))
$loaded = ($editor.MainModule.Types | Where-Object Name -eq 'MainWindow').Methods | Where-Object Name -eq 'Window_Loaded'
$return = $loaded.Body.Instructions | Where-Object OpCode -eq ([Mono.Cecil.Cil.OpCodes]::Ret) | Select-Object -Last 1
$processor = $loaded.Body.GetILProcessor()
$processor.InsertBefore($return,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
$processor.InsertBefore($return,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hook))
$unhandled = ($editor.MainModule.Types | Where-Object Name -eq 'App').Methods | Where-Object Name -eq 'Application_DispatcherUnhandledException'
$unhandled.Body.Instructions.Clear()
$unhandled.Body.ExceptionHandlers.Clear()
$processor = $unhandled.Body.GetILProcessor()
$handler = $editor.MainModule.ImportReference(($checkType.Methods | Where-Object Name -eq 'Unhandled'))
$processor.Append([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
$processor.Append([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_2))
$processor.Append([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$handler))
$processor.Append([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret))
$editor.Write($editorPath)
$editor.Dispose()
$checks.Dispose()
$env:MAJDATA_MINE_EDITOR_VERIFY_DIR = $probeDirectory
$result = Join-Path $probeDirectory 'result.txt'
if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result }
$process = Start-Process -FilePath (Join-Path $probeApp 'maidit-k.exe') -WorkingDirectory $probeApp -PassThru
if (!$process.WaitForExit(60000)) {
    $process.Kill()
    throw 'Editor UI verification timed out.'
}
if (!(Test-Path -LiteralPath $result)) { throw 'Editor UI verifier did not report a result.' }
$text = Get-Content -LiteralPath $result -Raw
Write-Output $text
if (!$text.StartsWith('PASS:')) { throw 'Editor UI verification failed.' }
