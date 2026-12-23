<#
  Bouwt alle varianten van Glimp op een Windows-pc of build-server.
  Glimp draait op .NET Framework 4.8, dat in Windows zit en via Windows Update wordt gepatcht.
  Bouwen vereist: .NET SDK (8 of nieuwer, alleen als bouwgereedschap). Voor MSIX en ondertekenen: Windows SDK,
  of anders haalt het script dat gereedschap zelf op via NuGet.

    .\build.ps1                                   # versie 1.1.1
    .\build.ps1 -Version 1.2.0                    # andere versie
    .\build.ps1 -SignThumbprint <thumbprint>      # exe, MSI en MSIX ondertekenen met een codesigning-certificaat
                                                  # uit Cert:\CurrentUser\My of Cert:\LocalMachine\My
    .\build.ps1 -SignCert pad\naar\test.pfx -SignPassword geheim   # ondertekenen met een pfx-bestand

  Resultaat in .\out:
    Glimp-<versie>-portable.zip   losse exe, zonder installatie
    Glimp-<versie>.msi            voor RDS-servers / Intune / GPO (per machine)
    Glimp-<versie>.msix           voor de Microsoft Store (upload in Partner Center)
#>
param(
  [string]$Version = "1.1.1",
  [string]$SignThumbprint = "",
  [string]$SignCert = "",
  [string]$SignPassword = "",
  [string]$TimestampUrl = "http://timestamp.digicert.com"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$out = Join-Path $root "out"
$proj = Join-Path $root "src\Glimp\Glimp.csproj"
New-Item $out -ItemType Directory -Force | Out-Null
# Alleen eigen uitvoer opruimen; andere bestanden in out\ blijven staan
foreach ($f in "publish", "msi", "pri", "msix-layout", "priconfig.xml", "Glimp-$Version-portable.zip", "Glimp-$Version.msi", "Glimp-$Version.msix") {
  if (Test-Path "$out\$f") { Remove-Item "$out\$f" -Recurse -Force }
}

$sign = [bool]($SignThumbprint -or $SignCert)
function Find-SdkTool($name) {
  $t = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\$name" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
  if (-not $t) {
    # Geen Windows SDK: gereedschap van Microsoft via NuGet
    $toolProj = Join-Path $root "packaging\sdk-tools\SdkTools.csproj"
    dotnet restore $toolProj | Out-Null
    $pkgs = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
    $t = Get-ChildItem (Join-Path $pkgs "microsoft.windows.sdk.buildtools\*\bin\*\x64\$name") -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
  }
  if (-not $t) { throw "$name niet gevonden: installeer de Windows SDK" }
  $t.FullName
}
function Sign-File($file) {
  if (-not $sign) { return }
  $signtool = Find-SdkTool "signtool.exe"
  $certArgs = if ($SignThumbprint) { @("/sha1", $SignThumbprint) } else { @("/f", $SignCert, "/p", $SignPassword) }
  & $signtool sign /fd SHA256 /tr $TimestampUrl /td SHA256 @certArgs $file
  if ($LASTEXITCODE) { throw "ondertekenen mislukt: $file" }
}

Write-Host "== Bouwen (.NET Framework 4.8)" -ForegroundColor Cyan
dotnet build $proj -c Release -p:Version=$Version -p:DebugType=none -o "$out\publish"
if ($LASTEXITCODE) { throw "bouwen mislukt" }
Copy-Item (Join-Path $root "LICENSE") "$out\publish\LICENSE.txt"
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.md") "$out\publish"
Sign-File "$out\publish\Glimp.exe"

Write-Host "== Portable zip" -ForegroundColor Cyan
Compress-Archive -Path "$out\publish\*" -DestinationPath "$out\Glimp-$Version-portable.zip"

Write-Host "== MSI" -ForegroundColor Cyan
dotnet build (Join-Path $root "installer\Glimp.Installer.wixproj") -c Release -p:PublishDir="$out\publish" -p:ProductVersion=$Version -o "$out\msi"
if ($LASTEXITCODE) { throw "MSI mislukt" }
Copy-Item "$out\msi\Glimp.msi" "$out\Glimp-$Version.msi"
Sign-File "$out\Glimp-$Version.msi"

Write-Host "== MSIX" -ForegroundColor Cyan
$layout = "$out\msix-layout"
Copy-Item "$out\publish" $layout -Recurse
Copy-Item (Join-Path $root "packaging\msix\Assets") "$layout\Assets" -Recurse -Force
$m = New-Object System.Xml.XmlDocument
$m.Load((Join-Path $root "packaging\msix\AppxManifest.xml"))
$m.Package.Identity.Version = "$Version.0"
$m.Save("$layout\AppxManifest.xml")
if ($m.Package.Identity.Name -like "VUL-IN*") { Write-Warning "Vul Identity in AppxManifest.xml in met de gegevens uit Partner Center voordat je dit MSIX uploadt." }

# Teksten per taal en icoonformaten indexeren (resources.pri)
$pri = "$out\pri"
New-Item $pri -ItemType Directory | Out-Null
Copy-Item (Join-Path $root "packaging\msix\Assets"), (Join-Path $root "packaging\msix\Strings") $pri -Recurse
$makepri = Find-SdkTool "makepri.exe"
& $makepri createconfig /cf "$out\priconfig.xml" /dq en-US /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE) { throw "makepri createconfig mislukt" }
# Eén resources.pri met alle talen (anders splitst makepri per taal, wat alleen in een bundle werkt)
$c = New-Object System.Xml.XmlDocument
$c.Load("$out\priconfig.xml")
$p = $c.SelectSingleNode("/resources/packaging"); if ($p) { [void]$p.ParentNode.RemoveChild($p) }
$c.Save("$out\priconfig.xml")
& $makepri new /pr $pri /cf "$out\priconfig.xml" /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o | Out-Null
if ($LASTEXITCODE) { throw "makepri mislukt" }
& (Find-SdkTool "makeappx.exe") pack /d $layout /p "$out\Glimp-$Version.msix" /o
if ($LASTEXITCODE) { throw "makeappx mislukt" }
Sign-File "$out\Glimp-$Version.msix"

Remove-Item "$out\msi", $layout, $pri, "$out\priconfig.xml" -Recurse -Force
Write-Host "`nKlaar:" -ForegroundColor Green
Get-ChildItem $out -File | ForEach-Object { "  {0,-34} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB) }
