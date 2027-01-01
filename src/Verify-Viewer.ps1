param(
    [switch]$Graphics,
    # The name of one group of graphics checks, to run it alone: touchslides, sensors, mines, fireworks, export or green.
    [string]$Only = '',
    [string]$AppDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$ToolsDirectory = "$env:LOCALAPPDATA\maidit-k\tools"
)
$ErrorActionPreference = 'Stop'
$sourceDirectory = $PSScriptRoot
$appDirectory = (Resolve-Path -LiteralPath $AppDirectory).Path
$probeDirectory = Join-Path $env:LOCALAPPDATA 'Temp\maidit-k\viewer-check'
$probeApp = Join-Path $probeDirectory 'maidit-k'
$managedDirectory = Join-Path $appDirectory 'MajdataView_Data\Managed'
$probeManaged = Join-Path $probeApp 'MajdataView_Data\Managed'
$compiler = Join-Path $ToolsDirectory 'roslyn\tasks\net472\csc.exe'
if (!(Test-Path -LiteralPath $probeApp)) {
    New-Item -ItemType Directory -Path $probeDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $probeApp -Force | Out-Null
    Get-ChildItem -LiteralPath $appDirectory -Force | Where-Object Name -notin @('.git','.autosave','dist','graphify-out','src') | Copy-Item -Destination $probeApp -Recurse
}
Copy-Item -LiteralPath (Join-Path $managedDirectory 'Assembly-CSharp.dll') -Destination $probeManaged -Force
Copy-Item -LiteralPath (Join-Path $managedDirectory 'MajdataMineRuntime.dll') -Destination $probeManaged -Force
Copy-Item -Path (Join-Path $appDirectory 'Skin\*') -Destination (Join-Path $probeApp 'Skin') -Force
& $compiler /nologo /target:library /optimize+ "/out:$probeManaged\VerifyViewer.dll" "/reference:$managedDirectory\Assembly-CSharp.dll" "/reference:$managedDirectory\MajdataMineRuntime.dll" "/reference:$managedDirectory\UnityEngine.CoreModule.dll" "/reference:$managedDirectory\UnityEngine.TextRenderingModule.dll" "/reference:$managedDirectory\UnityEngine.AnimationModule.dll" "/reference:$managedDirectory\UnityEngine.ParticleSystemModule.dll" "/reference:$managedDirectory\UnityEngine.ImageConversionModule.dll" "/reference:$managedDirectory\UnityEngine.SpriteMaskModule.dll" "/reference:$managedDirectory\UnityEngine.UI.dll" "/reference:$managedDirectory\UnityEngine.UIModule.dll" "/reference:$managedDirectory\UnityEngine.VideoModule.dll" "/reference:$managedDirectory\netstandard.dll" (Join-Path $sourceDirectory 'VerifyViewer.cs')
if ($LASTEXITCODE -ne 0) { throw 'Viewer verifier compilation failed.' }

Add-Type -Path (Join-Path $sourceDirectory 'Mono.Cecil.dll')
$reader = New-Object Mono.Cecil.ReaderParameters
$reader.InMemory = $true
$viewPath = Join-Path $probeManaged 'Assembly-CSharp.dll'
$view = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($viewPath,$reader)
$checks = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $probeManaged 'VerifyViewer.dll'))
$hookDefinition = ($checks.MainModule.Types | Where-Object Name -eq 'VerifyViewer').Methods | Where-Object Name -eq 'Tick'
$hook = $view.MainModule.ImportReference($hookDefinition)
$update = ($view.MainModule.Types | Where-Object Name -eq 'AudioTimeProvider').Methods | Where-Object Name -eq 'Update'
$update.Body.GetILProcessor().InsertBefore($update.Body.Instructions[0],[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hook))
$hit = ($view.MainModule.Types | Where-Object Name -eq 'NoteEffectManager').Methods | Where-Object Name -eq 'PlayEffect'
$hitHook = $view.MainModule.ImportReference((($checks.MainModule.Types | Where-Object Name -eq 'VerifyViewer').Methods | Where-Object Name -eq 'RecordHit'))
$hitProcessor = $hit.Body.GetILProcessor()
$hitFirst = $hit.Body.Instructions[0]
$hitProcessor.InsertBefore($hitFirst,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
$hitProcessor.InsertBefore($hitFirst,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_2))
$hitProcessor.InsertBefore($hitFirst,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hitHook))
$runtimePath = Join-Path $probeManaged 'MajdataMineRuntime.dll'
$runtime = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($runtimePath,$reader)
$touch = ($runtime.MainModule.Types | Where-Object Name -eq 'MajdataMineRuntime').Methods | Where-Object Name -eq 'PlayTouchEffect'
$touchHook = $runtime.MainModule.ImportReference((($checks.MainModule.Types | Where-Object Name -eq 'VerifyViewer').Methods | Where-Object Name -eq 'RecordTouch'))
$touchProcessor = $touch.Body.GetILProcessor()
$touchFirst = $touch.Body.Instructions[0]
$touchProcessor.InsertBefore($touchFirst,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
$touchProcessor.InsertBefore($touchFirst,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$touchHook))
$runtime.Write($runtimePath)
$runtime.Dispose()
$view.Write($viewPath)
$view.Dispose()
$checks.Dispose()
if ($Graphics) {
    # One far-away note keeps the picture free of notes.
    $chart = Get-Content -LiteralPath (Join-Path $probeDirectory 'chart.json') -Raw | ConvertFrom-Json
    $chart.timingList = @($chart.timingList[0])
    $chart.timingList[0].time = 600
    $chart.timingList[0].noteList = @($chart.timingList[0].noteList[0])
    $touchHolds = $chart | ConvertTo-Json -Depth 9 | ConvertFrom-Json
    $touchHolds.timingList[0].time = 1
    $touchHolds.timingList[0].noteList = @(1,2 | ForEach-Object {
        $note = $touchHolds.timingList[0].noteList[0] | ConvertTo-Json | ConvertFrom-Json
        $note.noteType = 4; $note.touchArea = 'B'; $note.startPosition = $_; $note.holdTime = 4 * $_
        $note.isMine = $note.isBreak = $note.isEx = $note.isForceStar = $false
        $note
    })
    $ffmpeg = Join-Path $probeApp 'MajdataView_Data\StreamingAssets\ffmpeg.exe'
    $ramps = "geq=lum='if(lt(Y,H/2),255*X/W,255*Y/H)'"
    # Every note type as a mine, then the same notes without mines, slower and Ex, faster, and backward.
    $all = Get-Content -LiteralPath (Join-Path $probeDirectory 'chart.json') -Raw | ConvertFrom-Json
    $mines = $all.timingList
    foreach ($copy in @(10,1,$false),@(20,0.4,$true),@(30,2.5,$false),@(40,-1,$false),@(52,1000000,$false)) {
        foreach ($point in ($mines | ConvertTo-Json -Depth 9 | ConvertFrom-Json)) {
            $point.time += $copy[0]; $point.HSpeed = $copy[1]
            foreach ($note in $point.noteList) {
                $note.isMine = $note.isSlideMine = $false; $note.isEx = $copy[2]
                if ($note.noteType -eq 1) { $note.slideStartTime += $copy[0] }
                # In a play, the original viewer never ends a backward hold that has reached the middle.
                if ($note.noteType -eq 2 -and $copy[1] -lt 0) { $note.holdTime = 0.4 }
            }
            # In a play, the original viewer fails on backward touches, and backward slides cover the whole chart.
            $point.noteList = @($point.noteList | Where-Object { $copy[1] -gt 0 -or $_.noteType -lt 3 -and $point.time -lt 44 })
            if ($point.noteList) { $all.timingList += $point }
        }
    }
    # Two slides from one button, and touches on top of each other.
    $double = $all.timingList | Where-Object { $_.time -eq 15 } | ConvertTo-Json -Depth 9 | ConvertFrom-Json
    $double.time = 18; $double.noteList[0].slideStartTime += 3; $double.noteList += $double.noteList[0] | ConvertTo-Json | ConvertFrom-Json
    $double.noteList[1].noteContent = $double.noteList[1].noteContent -replace '-\d','-7'; $double.noteList[1].isSlideBreak = $true
    $touch = $all.timingList | Where-Object { [Math]::Abs($_.time - 12.2) -lt 0.001 }
    $all.timingList += $double
    foreach ($time in 12.3,12.4) { $again = $touch | ConvertTo-Json -Depth 9 | ConvertFrom-Json; $again.time = $time; $all.timingList += $again }
    $all.timingList = @($all.timingList | Sort-Object { $_.time })
    foreach ($song in 'scrub','empty','broken') { New-Item -ItemType Directory -Path (Join-Path $probeDirectory $song) -Force | Out-Null }
    [IO.File]::WriteAllText((Join-Path $probeDirectory 'scrub\chart.json'),($all | ConvertTo-Json -Depth 9))
    $all.timingList = @($all.timingList | Where-Object { $_.time -eq 13 })
    $tap = $all.timingList[0].noteList[0] | ConvertTo-Json | ConvertFrom-Json
    $tap.noteType = 0; $tap.startPosition = 8
    $all.timingList[0].time = 3; $all.timingList[0].HSpeed = 1
    $all.timingList[0].noteList = @($tap,$all.timingList[0].noteList[0])
    $all.timingList[0].noteList[1].noteContent = '1-1[4:1]'
    $all.timingList[0].noteList[1].slideStartTime = 3.5
    [IO.File]::WriteAllText((Join-Path $probeDirectory 'broken\chart.json'),($all | ConvertTo-Json -Depth 9))
    $all.timingList = @()
    [IO.File]::WriteAllText((Join-Path $probeDirectory 'empty\chart.json'),($all | ConvertTo-Json -Depth 9))
    foreach ($song in 'video','image','both') {
        $songDirectory = Join-Path $probeDirectory $song
        New-Item -ItemType Directory -Path $songDirectory -Force | Out-Null
        [IO.File]::WriteAllText((Join-Path $songDirectory 'chart.json'),($chart | ConvertTo-Json -Depth 9))
    }
    New-Item -ItemType Directory -Path (Join-Path $probeDirectory 'touchholds') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $probeDirectory 'touchholds\chart.json'),($touchHolds | ConvertTo-Json -Depth 9))
    & $ffmpeg -v error -y -f lavfi -i "nullsrc=s=640x360:r=30:d=30,format=gray,$ramps" -pix_fmt yuv420p -c:v libx264 (Join-Path $probeDirectory 'video\pv.mp4')
    if ($LASTEXITCODE -ne 0) { throw 'Test video could not be made.' }
    & $ffmpeg -v error -y -f lavfi -i "nullsrc=s=600x800:d=1,format=gray,$ramps" -frames:v 1 (Join-Path $probeDirectory 'image\bg.png')
    if ($LASTEXITCODE -ne 0) { throw 'Test image could not be made.' }
    Copy-Item -LiteralPath (Join-Path $probeDirectory 'video\pv.mp4'),(Join-Path $probeDirectory 'image\bg.png') -Destination (Join-Path $probeDirectory 'both') -Force
    Copy-Item -LiteralPath (Join-Path $probeDirectory 'image\bg.png') -Destination (Join-Path $probeDirectory 'fireworks') -Force
    & $ffmpeg -v error -y -f lavfi -i 'anullsrc=r=44100:cl=stereo' -t 40 (Join-Path $probeDirectory 'fireworks\out.wav')
    & $ffmpeg -v error -y -f lavfi -i 'anullsrc=r=44100:cl=stereo' -t 40 (Join-Path $probeDirectory 'long\out.wav')
    if ($LASTEXITCODE -ne 0) { throw 'Test sound could not be made.' }
}
$env:MAJDATA_MINE_VERIFY_DIR = $probeDirectory
$env:MAJDATA_MINE_ONLY = $Only
$env:MAJDATA_MINE_CAPTURE = if ($Graphics) { '1' } else { '0' }
$log = Join-Path $probeDirectory $(if ($Graphics) { 'viewer-graphics.log' } else { 'viewer.log' })
$result = Join-Path $probeDirectory 'result.txt'
if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result }
$playerArguments = @('-batchmode','-logFile',('"' + $log + '"'))
$playerArguments += if ($Graphics) { @('-force-d3d11','-screen-fullscreen','0','-screen-width','1000','-screen-height','1000') } else { @('-nographics') }
$process = Start-Process -FilePath (Join-Path $probeApp 'MajdataView.exe') -ArgumentList $playerArguments -WorkingDirectory $probeApp -PassThru
if (!$process.WaitForExit($(if ($Graphics) { 600000 } else { 30000 }))) {
    $process.Kill()
    throw 'Verification player timed out.'
}
if (!(Test-Path -LiteralPath $result)) { throw "Verification did not finish. Read $log" }
$text = Get-Content -LiteralPath $result -Raw
Write-Output $text
if (!$text.StartsWith('PASS:')) { throw 'Viewer checks failed.' }
$exceptions = Select-String -LiteralPath $log -Pattern 'Exception:'
if ($exceptions) { $exceptions | ForEach-Object { Write-Output $_.Line }; throw 'Viewer logged an exception.' }
