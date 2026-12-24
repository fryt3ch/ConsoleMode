param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $true)]
    [string]$InstallerUrl,

    [Parameter(Mandatory = $true)]
    [string]$InstallerSha256,

    [string]$RepositoryUrl = 'https://github.com/fryt3ch/ConsoleModeSwitcher-win',

    [string]$OutputDir = 'winget-manifests'
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$templateDir = Join-Path $repoRoot 'packaging\winget'
$manifestDir = Join-Path $OutputDir "manifests\f\frytech\ConsoleMode\$Version"

New-Item -ItemType Directory -Path $manifestDir -Force | Out-Null

$tokens = @{
    '{{VERSION}}' = $Version
    '{{INSTALLER_URL}}' = $InstallerUrl
    '{{INSTALLER_SHA256}}' = $InstallerSha256
    '{{REPOSITORY_URL}}' = $RepositoryUrl.TrimEnd('/')
}

$files = @(
    @{ Template = 'version.yaml.template'; Output = "frytech.ConsoleMode.yaml" },
    @{ Template = 'installer.yaml.template'; Output = "frytech.ConsoleMode.installer.yaml" },
    @{ Template = 'locale.en-US.yaml.template'; Output = "frytech.ConsoleMode.locale.en-US.yaml" }
)

$utf8 = [System.Text.UTF8Encoding]::new($false)

foreach ($file in $files) {
    $templatePath = Join-Path $templateDir $file.Template
    $content = Get-Content -LiteralPath $templatePath -Raw

    foreach ($token in $tokens.GetEnumerator()) {
        $content = $content.Replace($token.Key, $token.Value)
    }

    $outputPath = Join-Path $manifestDir $file.Output
    [System.IO.File]::WriteAllText($outputPath, $content, $utf8)
    Write-Host "Generated $outputPath"
}
