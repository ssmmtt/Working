param (
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]
    $OutputPath = '.\bin\Working',

    [Parameter()]
    [string]
    $Version = ''
)

$ErrorActionPreference = 'Stop'

Write-Host 'Building Working...'

if (Test-Path -Path $OutputPath) {
    Remove-Item -Path $OutputPath -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null

$targets = @(
    @{ Rid = 'win-x86'; Name = 'Working_x86.exe' },
    @{ Rid = 'win-x64'; Name = 'Working_x64.exe' }
)

foreach ($target in $targets) {
    $rid = $target.Rid
    $outName = $target.Name
    $stageDir = Join-Path $OutputPath "_stage_$rid"

    $publishArgs = @(
        '.\Working.csproj',
        '-c', 'Release',
        '-p:PublishSelfContained=false',
        '-p:PublishSingleFile=true',
        '-p:DebugType=none',
        '-p:DebugSymbols=false',
        '-p:IncludeSourceRevisionInInformationalVersion=false',
        '-r', $rid,
        '-o', $stageDir
    )

    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        $publishArgs += "-p:Version=$Version"
    }

    Write-Host "Publishing $rid with args: $($publishArgs -join ' ')"
    dotnet publish @publishArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Build failed for $rid with exit code: $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    $exePath = Join-Path $stageDir 'Working.exe'
    if (-not (Test-Path -Path $exePath)) {
        Write-Error "Expected output not found: $exePath"
        exit 1
    }

    $destPath = Join-Path $OutputPath $outName
    Move-Item -Path $exePath -Destination $destPath -Force
    Remove-Item -Path $stageDir -Recurse -Force

    $sizeMB = [math]::Round((Get-Item $destPath).Length / 1MB, 2)
    Write-Host "$rid build completed: $outName ($sizeMB MB)"
}

$checksumLines = foreach ($target in $targets) {
    $filePath = Join-Path $OutputPath $target.Name
    $hash = (Get-FileHash -Path $filePath -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($target.Name)"
}
$checksumPath = Join-Path $OutputPath 'SHA256SUMS.txt'
[System.IO.File]::WriteAllLines($checksumPath, $checksumLines, [System.Text.UTF8Encoding]::new($false))

Write-Host 'Build done'
Get-ChildItem -Path $OutputPath
exit 0
