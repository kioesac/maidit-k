param(
    [Parameter(Mandatory = $true)]
    [string]$OriginalDirectory,
    [string]$AppDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$ToolsDirectory = "$env:LOCALAPPDATA\maidit-k\tools",
    [switch]$Verify
)
$ErrorActionPreference = 'Stop'
$sourceDirectory = $PSScriptRoot
$appDirectory = (Resolve-Path -LiteralPath $AppDirectory).Path
$OriginalDirectory = (Resolve-Path -LiteralPath $OriginalDirectory).Path
$originalHashes = @{
    'MajdataEdit.dll' = '29580017985FAC05FFD6B30FC530C5578BE80AE80405BBB9C3EFD9216AA66C7D'
    'MajdataView_Data\Managed\Assembly-CSharp.dll' = '3C1969A32D7191367218D4CC20DA290EE5BEA88BFF9FA14EFBD12C544A8F4E6B'
}
foreach ($relative in $originalHashes.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $OriginalDirectory $relative) -Algorithm SHA256).Hash -ne $originalHashes[$relative]) {
        throw "Expected the unmodified Majdata v4.3.1 assembly: $relative"
    }
}
$managedDirectory = Join-Path $appDirectory 'MajdataView_Data\Managed'
$compiler = Join-Path $ToolsDirectory 'roslyn\tasks\net472\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw "Unpack Microsoft.Net.Compilers.Toolset 4.8.0 from NuGet into $ToolsDirectory\roslyn first."
}
$runtimeDirectory = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.NETCore.App\6.0.36'
$referenceArguments = @(Get-ChildItem -LiteralPath $runtimeDirectory -Filter '*.dll' | Where-Object {
    ($_.Name -like 'System*.dll' -and $_.Name -notlike '*.Native.dll') -or $_.Name -eq 'mscorlib.dll' -or $_.Name -eq 'netstandard.dll'
} | ForEach-Object { '/reference:' + $_.FullName })
$desktopDirectory = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App\6.0.36'
$desktopArguments = @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll','System.Xaml.dll') | ForEach-Object { '/reference:' + (Join-Path $desktopDirectory $_) }
& $compiler /nologo /target:library /nostdlib+ /optimize+ /nowarn:CS1701 "/out:$appDirectory\MajdataPreview.dll" @referenceArguments @desktopArguments "/reference:$appDirectory\System.Drawing.Common.dll" "/reference:$appDirectory\Bass.Net.dll" "/reference:$appDirectory\Newtonsoft.Json.dll" "/reference:$appDirectory\WPFLocalizeExtension.dll" "/reference:$appDirectory\XAMLMarkupExtensions.dll" @('SlidePath.cs','Autoplay.cs','PreviewBar.cs','EditorOptions.cs','EditorHooks.cs','ExportRange.cs','ExportProgress.cs','ExportSound.cs','EditorText.cs','SyntaxChecker.cs','MineToggle.cs','MineCheck.cs','Updater.cs' | ForEach-Object { Join-Path $sourceDirectory $_ })
if ($LASTEXITCODE -ne 0) { throw 'Preview bar compilation failed.' }
$dependencyPath = Join-Path $appDirectory 'MajdataEdit.deps.json'
$dependencies = Get-Content -LiteralPath $dependencyPath -Raw | ConvertFrom-Json
$target = $dependencies.targets.PSObject.Properties[$dependencies.runtimeTarget.name].Value
$target.'MajdataEdit/4.3.1'.dependencies | Add-Member -NotePropertyName MajdataPreview -NotePropertyValue '1.0.0' -Force
$target | Add-Member -NotePropertyName 'MajdataPreview/1.0.0' -NotePropertyValue ([pscustomobject]@{runtime=[pscustomobject]@{'MajdataPreview.dll'=[pscustomobject]@{}}}) -Force
$dependencies.libraries | Add-Member -NotePropertyName 'MajdataPreview/1.0.0' -NotePropertyValue ([pscustomobject]@{type='project';serviceable=$false;sha512=''}) -Force
$dependencies | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $dependencyPath -Encoding UTF8

& $compiler /nologo /target:library /optimize+ "/out:$managedDirectory\MajdataMineRuntime.dll" "/reference:$managedDirectory\Assembly-CSharp.dll" "/reference:$managedDirectory\UnityEngine.CoreModule.dll" "/reference:$managedDirectory\UnityEngine.AnimationModule.dll" "/reference:$managedDirectory\UnityEngine.ParticleSystemModule.dll" "/reference:$managedDirectory\UnityEngine.UI.dll" "/reference:$managedDirectory\UnityEngine.UIModule.dll" "/reference:$managedDirectory\UnityEngine.TextRenderingModule.dll" "/reference:$managedDirectory\UnityEngine.SpriteMaskModule.dll" "/reference:$managedDirectory\UnityEngine.VideoModule.dll" "/reference:$managedDirectory\UnityEngine.ScreenCaptureModule.dll" "/reference:$managedDirectory\Newtonsoft.Json.dll" "/reference:$managedDirectory\netstandard.dll" (Join-Path $sourceDirectory 'SlidePath.cs') (Join-Path $sourceDirectory 'Autoplay.cs') (Join-Path $sourceDirectory 'ViewerAutoplay.cs') (Join-Path $sourceDirectory 'MineRuntime.cs') (Join-Path $sourceDirectory 'ViewerBackground.cs') (Join-Path $sourceDirectory 'ViewerScrub.cs') (Join-Path $sourceDirectory 'ViewerTouchSlide.cs') (Join-Path $sourceDirectory 'ViewerIdle.cs') (Join-Path $sourceDirectory 'ViewerExport.cs') (Join-Path $sourceDirectory 'ViewerSensors.cs') (Join-Path $sourceDirectory 'ViewerFirework.cs') (Join-Path $sourceDirectory 'ViewerHanabi.cs')
if ($LASTEXITCODE -ne 0) { throw 'Runtime compilation failed.' }
& $compiler /nologo /target:exe /optimize+ "/out:$sourceDirectory\PatchMajdata.exe" "/reference:$sourceDirectory\Mono.Cecil.dll" (Join-Path $sourceDirectory 'PatchMajdata.cs')
if ($LASTEXITCODE -ne 0) { throw 'Patcher compilation failed.' }
& (Join-Path $sourceDirectory 'PatchMajdata.exe') $OriginalDirectory $appDirectory (Join-Path $managedDirectory 'MajdataMineRuntime.dll')
if ($LASTEXITCODE -ne 0) { throw 'Patching failed.' }
# Majdata used the preset fast. This one needs almost half the time, and the crf value makes up for its lower quality.
# Number 5 is where the sound of the exported part starts, and number 6 is the pictures per second.
[IO.File]::WriteAllText((Join-Path $appDirectory 'MajdataView_Data\StreamingAssets\ffarguments.txt'), '-hide_banner -y -f rawvideo -vcodec rawvideo -pix_fmt rgba -s "{0}x{1}" -r {6} -i \\.\pipe\majdataRec -ss "{5:0.0000}" -i "{2}" -vf "vflip" -c:v libx264 -preset veryfast -crf 21 -pix_fmt yuv420p -t "{4:0.0000}" -b:a 320k -c:a aac "{3}"')

if ($Verify) {
    & $compiler /nologo /target:exe /nostdlib+ /optimize+ "/out:$sourceDirectory\VerifyEditor.dll" @referenceArguments (Join-Path $sourceDirectory 'VerifyEditor.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Verifier compilation failed.' }
    Copy-Item -LiteralPath (Join-Path $appDirectory 'MajdataEdit.runtimeconfig.json') -Destination (Join-Path $sourceDirectory 'VerifyEditor.runtimeconfig.json') -Force
    $verificationDirectory = Join-Path $env:LOCALAPPDATA 'Temp\maidit-k\viewer-check'
    New-Item -ItemType Directory -Path $verificationDirectory -Force | Out-Null
    & dotnet (Join-Path $sourceDirectory 'VerifyEditor.dll') $appDirectory (Join-Path $OriginalDirectory 'MajdataEdit.dll') (Join-Path $verificationDirectory 'chart.json')
    if ($LASTEXITCODE -ne 0) { throw 'Editor verification failed.' }
    foreach ($name in 'VerifyMineToggle','VerifySyntax','VerifyUpdater') {
        & $compiler /nologo /target:exe /nostdlib+ /optimize+ "/out:$sourceDirectory\$name.dll" @referenceArguments @desktopArguments "/reference:$runtimeDirectory\Microsoft.CSharp.dll" (Join-Path $sourceDirectory "$name.cs") $(if ($name -eq 'VerifySyntax') { (Join-Path $sourceDirectory 'SyntaxChecker.cs'),(Join-Path $sourceDirectory 'SlidePath.cs') })
        if ($LASTEXITCODE -ne 0) { throw "$name compilation failed." }
        Copy-Item -LiteralPath (Join-Path $appDirectory 'MajdataEdit.runtimeconfig.json') -Destination (Join-Path $sourceDirectory "$name.runtimeconfig.json") -Force
        & dotnet (Join-Path $sourceDirectory "$name.dll") $appDirectory
        if ($LASTEXITCODE -ne 0) { throw "$name failed." }
    }
}
