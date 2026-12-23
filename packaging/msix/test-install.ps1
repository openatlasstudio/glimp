<#
  Installeert het Store-pakket tijdelijk op deze pc om te testen. Vereist: ontwikkelaarsmodus in Windows
  (Instellingen > Systeem > Voor ontwikkelaars). Sluit eerst een draaiende Glimp af.
    .\packaging\msix\test-install.ps1            # installeren
    .\packaging\msix\test-install.ps1 -Remove    # weer verwijderen
#>
param([string]$Version = "1.1.1", [switch]$Remove)
$ErrorActionPreference = "Stop"
if ($Remove) { Get-AppxPackage "*.Glimp" | Remove-AppxPackage; return }
$out = Join-Path (Split-Path (Split-Path $PSScriptRoot)) "out"
$dir = Join-Path $out "msix-test"
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $out "Glimp-$Version.msix"), $dir)
Remove-Item -LiteralPath "$dir\AppxBlockMap.xml", "$dir\[Content_Types].xml"
Add-AppxPackage -Register "$dir\AppxManifest.xml"
Write-Host "Klaar: start Glimp via het Startmenu." -ForegroundColor Green
