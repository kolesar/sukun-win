param(
    [string]$Root = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\Sukun.App'),
    [string]$Catalog = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\Sukun.Core\Localization\strings.en.json')
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($true)

function Decode-Entities([string]$value) {
    $decoded = $value
    $decoded = $decoded.Replace('&amp;', '&')
    $decoded = $decoded.Replace('&quot;', '"')
    $decoded = $decoded.Replace('&apos;', "'")
    $decoded = $decoded.Replace('&lt;', '<')
    $decoded = $decoded.Replace('&gt;', '>')
    return $decoded
}

$json = [System.IO.File]::ReadAllText($Catalog, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
$reverse = @{}
foreach ($property in $json.PSObject.Properties) {
    $value = [string]$property.Value
    if (-not $reverse.ContainsKey($value)) { $reverse[$value] = $property.Name }
}

$files = Get-ChildItem $Root -Recurse -Include *.xaml | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
$unmatched = New-Object System.Collections.Generic.List[string]
$replacedCount = 0

foreach ($file in $files) {
    $text = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)

    # 1. namespace for the Tr extension
    if (-not $text.Contains('clr-namespace:Sukun.App.Localization')) {
        $text = $text.Replace(
            'xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"',
            'xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"' + "`r`n" +
            '                    xmlns:loc="clr-namespace:Sukun.App.Localization"')
    }

    # 2. font resources must be dynamic so a language switch can swap them
    $text = $text.Replace('{StaticResource Font.UI}', '{DynamicResource Font.UI}')
    $text = $text.Replace('{StaticResource Font.Display}', '{DynamicResource Font.Display}')

    # 3. replace literal attributes with catalog bindings
    $pattern = '(?<![A-Za-z])(Text|Content|ToolTip|Header)="([^"{][^"]*)"'
    $text = [regex]::Replace($text, $pattern, {
        param($match)
        $attribute = $match.Groups[1].Value
        $raw = $match.Groups[2].Value
        if ($raw.StartsWith('&#')) { return $match.Value }
        if ($raw -match '^\s*$') { return $match.Value }
        $decoded = Decode-Entities $raw
        if ($reverse.ContainsKey($decoded)) {
            $script:replacedCount++
            return ('{0}="{{loc:Tr {1}}}"' -f $attribute, $reverse[$decoded])
        }
        if ($decoded -match '^[0-9]+$' -or $decoded -match '^[0-9.]+[smh]?$') { return $match.Value }
        $script:unmatched.Add(("{0}: {1}={2}" -f $file.Name, $attribute, $decoded))
        return $match.Value
    })

    [System.IO.File]::WriteAllText($file.FullName, $text, $utf8)
}

"replaced attributes: $replacedCount"
"unmatched literals: $($unmatched.Count)"
$unmatched | Sort-Object -Unique | ForEach-Object { "  $_" }
