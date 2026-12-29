# MCsmpPLAY Launcher kurulumu (Windows)
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

    $release = Invoke-RestMethod 'https://api.github.com/repos/AAS4107/mcsmpplay/releases/latest'
    $asset = $release.assets | Where-Object { $_.name -like '*windows-x64.exe' } | Select-Object -First 1
    if (-not $asset) { throw 'Indirme dosyasi bulunamadi.' }

    $download = Join-Path $env:TEMP $asset.name
    Write-Host "Indiriliyor: $($asset.name)"
    Invoke-WebRequest $asset.browser_download_url -OutFile $download -UseBasicParsing

    $target = Join-Path $env:LOCALAPPDATA 'Programs\MCsmpPLAY'
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    New-Item -ItemType Directory -Path $target | Out-Null
    Move-Item $download (Join-Path $target 'McsmpPlayLauncher.exe')

    $exe = Join-Path $target 'McsmpPlayLauncher.exe'
    $shell = New-Object -ComObject WScript.Shell
    foreach ($folder in 'Desktop', 'Programs') {
        $link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath($folder)) 'MCsmpPLAY.lnk'))
        $link.TargetPath = $exe
        $link.WorkingDirectory = $target
        $link.Save()
    }
    Write-Host 'Kurulum tamam. Masaustundeki MCsmpPLAY kisayolunu ac.'
}
