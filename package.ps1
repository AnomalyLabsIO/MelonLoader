#requires -Version 7.0
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Build the win-x64 package on Windows.' }

$output = "$PSScriptRoot\Output"
function New-MelonBundle([string]$name, [string[]]$required, [switch]$Sdk) {
    $package = "$stage\$name"
    $zip = [IO.Compression.ZipFile]::Open($package, 'Create')
    try {
        if ($env:GITHUB_ACTIONS -eq 'true') {
            if ($env:GITHUB_SHA -cnotmatch '^[0-9a-f]{40}$') { throw 'Expected a full GitHub commit SHA.' }
            $zip.Comment = $env:GITHUB_SHA
        }
        foreach ($file in Get-ChildItem -LiteralPath "$stage\MelonLoader" -File -Recurse) {
            if ($file.Extension -in '.pdb', '.mdb') { continue }
            $path = [IO.Path]::GetRelativePath("$stage\MelonLoader", $file.FullName).Replace('\', '/')
            if ($Sdk) {
                if ($path -notin $required) { continue }
            } elseif ($path.StartsWith('build/')) { continue }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, "MelonLoader/$path")
        }
    }
    finally { $zip.Dispose() }

    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        foreach ($path in $required) {
            if (!$archive.GetEntry("MelonLoader/$path").Length) { throw "Missing or empty ZIP entry: MelonLoader/$path" }
        }
    }
    finally { $archive.Dispose() }

    $hash = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash
    "$hash  $name`n" | Set-Content -LiteralPath "$package.sha256" -Encoding ascii -NoNewline
    Write-Host "$hash  $output\$name"
}

# Keep local installations, logs and stale builds out of the release.
$stage = New-Item -ItemType Directory -Path "$output\$([guid]::NewGuid().ToString('N'))"

Push-Location -LiteralPath $PSScriptRoot
try {
    # Reused MSBuild workers can keep the PortablePdbToMdb task DLL locked between builds.
    dotnet build MelonLoader.sln -c Release -p:Platform=x64 -p:NoDotnetDownload=true "-p:MLOutDir=$stage" --disable-build-servers --nologo -v:q
    if ($LASTEXITCODE) { throw "MelonLoader build failed with exit code $LASTEXITCODE" }

    $generator = 'Dependencies/Il2CppAssemblyGenerator/Il2CppAssemblyGenerator'
    New-MelonBundle 'MelonLoader.win-x64.zip' @(
        'net35/MelonLoader.dll', 'net472/MelonLoader.dll', 'net6/MelonLoader.dll'
        'net6/MelonLoader.Bootstrap.dll', 'net6/MelonLoader.NativeHost.dll', 'net6/MelonLoader.runtimeconfig.json'
        'net6/Il2CppInterop.Runtime.dll', 'net6/MonoMod.RuntimeDetour.dll'
        'Dependencies/CompatibilityLayers/Northwood_SCPSL_Il2Cpp.dll'
        'Dependencies/SupportModules/Il2Cpp.dll', 'Dependencies/SupportModules/Mono.dll'
        "$generator.dll", "$generator.exe", "$generator.runtimeconfig.json", "$generator.deps.json"
        'Documentation/LICENSE.md', 'Documentation/NOTICE.txt', 'Documentation/OptionalIntegrations.md'
    )
    # ModLaunch only accepts runtime paths. Give mod authors a self-contained reference and build task.
    New-MelonBundle 'MelonLoader.Integrations.zip' @(
        'build/MelonLoader.Integrations.dll', 'build/MelonLoader.Integrations.targets'
        'net6/MelonLoader.dll', 'net6/MelonLoader.xml', 'net6/0Harmony.dll', 'Documentation/HarmonyX-LICENSE.txt'
        'Documentation/LICENSE.md', 'Documentation/NOTICE.txt', 'Documentation/OptionalIntegrations.md'
    ) -Sdk
    foreach ($name in 'MelonLoader.win-x64.zip', 'MelonLoader.Integrations.zip') {
        [IO.File]::Move("$stage\$name", "$output\$name", $true)
        [IO.File]::Move("$stage\$name.sha256", "$output\$name.sha256", $true)
    }
}
finally {
    Pop-Location
    if ($stage.Parent.FullName -eq $output) { Remove-Item -LiteralPath $stage.FullName -Recurse -Force }
}
