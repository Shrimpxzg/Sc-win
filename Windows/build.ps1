param([switch]$Test, [switch]$Portable)
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $null = New-Item -ItemType Directory -Force -Path bin,.build
    $zip = Join-Path $PSScriptRoot '.build\NAudio.zip'
    if (!(Test-Path $zip)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/naudio/1.10.0/naudio.1.10.0.nupkg' -OutFile "$zip.part"
        Move-Item -LiteralPath "$zip.part" -Destination $zip
    }
    if ((Get-FileHash $zip).Hash -ne 'E4A80EED41DAD794695F9C114432DE4667D20BDFA80825AA94D159708CF29217') { throw 'NAudio package hash mismatch' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry('lib/net35/NAudio.dll'), "$PSScriptRoot\bin\NAudio.dll", $true)
    } finally { $archive.Dispose() }
    foreach ($tool in 'ffmpeg.exe','ffprobe.exe') {
        $path = (Get-Command $tool -ErrorAction SilentlyContinue).Source
        if ($path -and $Portable) { Copy-Item -LiteralPath $path -Destination "bin\$tool" -Force }
        if (!$path -and !(Test-Path "bin\$tool")) { throw "Missing $tool. Install FFmpeg with libx264 and gdigrab." }
    }
    $ffmpeg = if (Test-Path bin\ffmpeg.exe) { '.\bin\ffmpeg.exe' } else { 'ffmpeg.exe' }
    & $ffmpeg -v error -y -i ..\Resources\AppIconMaster.png -vf scale=128:128 -frames:v 1 .build\DogSC.ico
    if ($LASTEXITCODE) { throw 'Icon conversion failed' }
    $null = New-Item -ItemType Directory -Force -Path bin\Soundtrack
    Copy-Item -Path '..\Resources\Support\Soundtrack\*.m4a' -Destination 'bin\Soundtrack' -Force
    $null = New-Item -ItemType Directory -Force -Path bin\Fonts
    Copy-Item -Path '..\Resources\Fonts\AlibabaPuHuiTi-3-*.otf' -Destination 'bin\Fonts' -Force
    Copy-Item -Path '..\Resources\Fonts\LICENSE.txt' -Destination 'bin\Fonts\LICENSE.txt' -Force
    $refs = 'PresentationFramework','PresentationCore','WindowsBase','System.Speech' | ForEach-Object { "/r:$fx\WPF\$_.dll" }
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:app.manifest /win32icon:.build\DogSC.ico /out:bin\DogSC.exe @refs /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:bin\NAudio.dll /resource:..\Resources\AppIconMaster.png,icon.png /resource:Studio.xaml,Studio.xaml *.cs 2>&1 | Tee-Object -FilePath .build\compile.log | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    Write-Host "Built $PSScriptRoot\bin\DogSC.exe"
    if ($Test) {
        $proc = Start-Process -FilePath "$PSScriptRoot\bin\DogSC.exe" -ArgumentList '--test' -Wait -PassThru -WindowStyle Hidden
        Get-Content -LiteralPath .build\test.log -Encoding UTF8
        if ($proc.ExitCode) { throw 'Tests failed' }
    }
} finally { Pop-Location }
