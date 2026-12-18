$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$hostTree = Join-Path $repo '.build/dnSpy'
$revision = '2b6dcfaf602fb8ca6462b8b6237fdfc0c74ad994'
if (!(Test-Path "$hostTree/.git")) {
    git clone --depth 1 --branch v6.1.8 https://github.com/dnSpy/dnSpy.git $hostTree
    if ($LASTEXITCODE) { throw 'Could not clone dnSpy' }
}
if ((git -C $hostTree rev-parse HEAD) -ne $revision) { throw 'Unexpected dnSpy checkout' }
$name = 'dnSpy.Extension.MCP'
$dest = Join-Path $hostTree "Extensions/$name"
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$repo/src/$name/*" $dest -Recurse -Force
dotnet build "$dest/$name.csproj" -c Release --nologo
if ($LASTEXITCODE) { throw 'Build failed' }
$out = Join-Path $repo 'artifacts/bin'
New-Item -ItemType Directory -Force $out | Out-Null
foreach ($suffix in 'dll','deps.json') {
    Copy-Item "$dest/bin/Release/net5.0-windows/$name.x.$suffix" $out -Force
}
$assets = Get-Content "$dest/obj/project.assets.json" -Raw | ConvertFrom-Json
$cache = $assets.packageFolders.PSObject.Properties.Name | Select-Object -First 1
Copy-Item (Join-Path $cache 'newtonsoft.json/13.0.3/lib/netstandard2.0/Newtonsoft.Json.dll') $out -Force
Write-Host "Extension staged at $out"
