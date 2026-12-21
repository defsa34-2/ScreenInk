[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'outputs')
)

$ErrorActionPreference = 'Stop'
$repo = $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ("ScreenInk-build-" + [Guid]::NewGuid().ToString('N'))
$vcpkg = Join-Path $work 'vcpkg'
$staging = Join-Path $work 'ScreenInk'
$ocr = Join-Path $staging 'ocr'
$data = Join-Path $ocr 'tessdata'
$licenses = Join-Path $ocr 'licenses'
$triplet = 'x86-windows-static'

function Assert-ExitCode([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed (exit $LASTEXITCODE)." }
}

try {
    New-Item -ItemType Directory -Path $data, $licenses -Force | Out-Null
    git clone --quiet --depth 1 --branch 2025.06.13 https://github.com/microsoft/vcpkg.git $vcpkg
    Assert-ExitCode 'vcpkg checkout'
    & (Join-Path $vcpkg 'bootstrap-vcpkg.bat') -disableMetrics
    Assert-ExitCode 'vcpkg bootstrap'

    # ScreenInk passes PNG bytes over stdin and uses unpacked language data.
    # Omit the optional archive and URL readers and their native dependencies.
    $port = Join-Path $vcpkg 'ports/tesseract'
    $manifestPath = Join-Path $port 'vcpkg.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $manifest.dependencies = @($manifest.dependencies | Where-Object {
        $name = if ($_ -is [string]) { $_ } else { $_.name }
        $name -notin 'curl', 'libarchive'
    })
    $manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding Ascii
    $portfilePath = Join-Path $port 'portfile.cmake'
    $portfile = Get-Content -LiteralPath $portfilePath -Raw
    Copy-Item -LiteralPath (Join-Path $repo 'build/tesseract-png-stdin.patch') -Destination $port
    $portfile = $portfile.Replace('        target-curl.diff', "        target-curl.diff`n        tesseract-png-stdin.patch")
    $portfile = $portfile.Replace('-DCMAKE_REQUIRE_FIND_PACKAGE_LibArchive=ON', '-DDISABLE_ARCHIVE=ON')
    $portfile = $portfile.Replace('-DCMAKE_REQUIRE_FIND_PACKAGE_CURL=ON', "-DDISABLE_CURL=ON`n        -DWIN32_MT_BUILD=ON")
    $portfile = $portfile.Replace('find_dependency(CURL)', '').Replace('find_dependency(LibArchive)', '')
    Set-Content -LiteralPath $portfilePath -Value $portfile -Encoding Ascii
    Add-Content -LiteralPath (Join-Path $vcpkg "triplets/community/$triplet.cmake") -Value "`nset(VCPKG_BUILD_TYPE release)" -Encoding Ascii

    & (Join-Path $vcpkg 'vcpkg.exe') install "tesseract:$triplet" --classic
    Assert-ExitCode 'Tesseract build'

    $installed = Join-Path $vcpkg "installed/$triplet"
    $engine = Join-Path $installed 'tools/tesseract/tesseract.exe'
    Copy-Item -LiteralPath $engine -Destination $ocr
    Get-ChildItem (Join-Path $installed 'share') -Directory | ForEach-Object {
        $copyright = Join-Path $_.FullName 'copyright'
        if (Test-Path -LiteralPath $copyright) {
            Copy-Item -LiteralPath $copyright -Destination (Join-Path $licenses ($_.Name + '.txt'))
        }
    }

    $models = @{
        jpn = '1f5de9236d2e85f5fdf4b3c500f2d4926f8d9449f28f5394472d9e8d83b91b4d'
        eng = '7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2'
    }
    $modelSource = 'https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/4.1.0'
    foreach ($language in $models.Keys) {
        $name = "$language.traineddata"
        $target = Join-Path $data $name
        Invoke-WebRequest -UseBasicParsing -Uri "$modelSource/$name" -OutFile $target
        if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $models[$language]) {
            throw "Unexpected hash for $name."
        }
    }
    Invoke-WebRequest -UseBasicParsing -Uri "$modelSource/LICENSE" -OutFile (Join-Path $licenses 'tessdata_fast.txt')

    msbuild (Join-Path $repo 'source/ScreenInk.csproj') /t:Rebuild /p:Configuration=Release "/p:OutDir=$staging/" /v:minimal
    Assert-ExitCode 'ScreenInk build'
    Copy-Item -LiteralPath (Join-Path $repo 'README.md') -Destination $staging
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $zip = Join-Path $OutputDirectory 'ScreenInk-Windows-OCR.zip'
    Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -Force
    Write-Output $zip
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
