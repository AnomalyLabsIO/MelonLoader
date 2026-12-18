#requires -Version 7.0
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Build the win-x64 package on Windows.' }

$output = "$PSScriptRoot\Output"
$name = 'MelonLoader.win-x64.zip'
# Keep local installations, logs and stale builds out of the release.
$stage = New-Item -ItemType Directory -Path "$output\$([guid]::NewGuid().ToString('N'))"
$package = "$stage\$name"

Push-Location -LiteralPath $PSScriptRoot
try {
    # Reused MSBuild workers can keep the PortablePdbToMdb task DLL locked between builds.
    dotnet build MelonLoader.sln -c Release -p:Platform=x64 "-p:MLOutDir=$stage" --disable-build-servers --nologo -v:q
    if ($LASTEXITCODE) { throw "MelonLoader build failed with exit code $LASTEXITCODE" }

    $zip = [IO.Compression.ZipFile]::Open($package, 'Create')
    try {
        if ($env:GITHUB_ACTIONS -eq 'true') {
            if ($env:GITHUB_SHA -cnotmatch '^[0-9a-f]{40}$') { throw 'Expected a full GitHub commit SHA.' }
            $zip.Comment = $env:GITHUB_SHA
        }
        foreach ($file in Get-ChildItem -LiteralPath "$stage\MelonLoader" -File -Recurse) {
            if ($file.Extension -in '.pdb', '.mdb') { continue }
            $path = [IO.Path]::GetRelativePath($stage.FullName, $file.FullName).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $path)
        }
    }
    finally { $zip.Dispose() }

    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $generator = 'Dependencies/Il2CppAssemblyGenerator/Il2CppAssemblyGenerator'
        $required = @(
            'net35/MelonLoader.dll', 'net472/MelonLoader.dll', 'net6/MelonLoader.dll'
            'net6/MelonLoader.Bootstrap.dll', 'net6/MelonLoader.NativeHost.dll', 'net6/MelonLoader.runtimeconfig.json'
            'net6/Il2CppInterop.Runtime.dll', 'net6/MonoMod.RuntimeDetour.dll'
            'Dependencies/CompatibilityLayers/Northwood_SCPSL_Il2Cpp.dll'
            'Dependencies/SupportModules/Il2Cpp.dll', 'Dependencies/SupportModules/Mono.dll'
            "$generator.dll", "$generator.exe", "$generator.runtimeconfig.json", "$generator.deps.json"
            'Documentation/LICENSE.md', 'Documentation/NOTICE.txt'
        )
        foreach ($path in $required) {
            if (!$archive.GetEntry("MelonLoader/$path").Length) { throw "Missing or empty ZIP entry: MelonLoader/$path" }
        }
    }
    finally { $archive.Dispose() }

    $hash = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash
    "$hash  $name`n" | Set-Content -LiteralPath "$package.sha256" -Encoding ascii -NoNewline
    [IO.File]::Move($package, "$output\$name", $true)
    [IO.File]::Move("$package.sha256", "$output\$name.sha256", $true)
    Write-Host "$hash  $output\$name"
}
finally {
    Pop-Location
    if ($stage.Parent.FullName -eq $output) { Remove-Item -LiteralPath $stage.FullName -Recurse -Force }
}
