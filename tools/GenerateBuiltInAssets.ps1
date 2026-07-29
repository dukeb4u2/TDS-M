param(
    [string] $ScreenshotRoot = (Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Screenshots')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$projectRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$assetRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'Assets\BuiltIn'))
$screenshotRoot = [System.IO.Path]::GetFullPath($ScreenshotRoot)
if (-not $assetRoot.StartsWith($projectRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'Unsafe asset output path.'
}
if (Test-Path -LiteralPath $assetRoot) {
    Remove-Item -LiteralPath $assetRoot -Recurse -Force
}
$uiRoot = New-Item -ItemType Directory -Path (Join-Path $assetRoot 'ui') -Force
$mapRoot = New-Item -ItemType Directory -Path (Join-Path $assetRoot 'maps') -Force

function Save-Crop {
    param(
        [Parameter(Mandatory)] [string] $Source,
        [Parameter(Mandatory)] [string] $Id,
        [Parameter(Mandatory)] [int] $X,
        [Parameter(Mandatory)] [int] $Y,
        [Parameter(Mandatory)] [int] $Width,
        [Parameter(Mandatory)] [int] $Height
    )
    $sourcePath = Join-Path $screenshotRoot $Source
    if (-not (Test-Path -LiteralPath $sourcePath)) {
        throw "Missing screenshot: $sourcePath"
    }
    $image = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $rect = [System.Drawing.Rectangle]::new($X, $Y, $Width, $Height)
        $crop = $image.Clone($rect, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $crop.Save((Join-Path $uiRoot "$Id.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $crop.Dispose()
        }
    }
    finally {
        $image.Dispose()
    }
}

function Save-CropWhiteToBlack {
    param(
        [Parameter(Mandatory)] [string] $Source,
        [Parameter(Mandatory)] [string] $Id,
        [Parameter(Mandatory)] [int] $X,
        [Parameter(Mandatory)] [int] $Y,
        [Parameter(Mandatory)] [int] $Width,
        [Parameter(Mandatory)] [int] $Height
    )
    $sourcePath = Join-Path $screenshotRoot $Source
    $image = [System.Drawing.Bitmap]::FromFile($sourcePath)
    try {
        $crop = $image.Clone([System.Drawing.Rectangle]::new($X, $Y, $Width, $Height),
            [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            for ($py = 0; $py -lt $crop.Height; $py++) {
                for ($px = 0; $px -lt $crop.Width; $px++) {
                    $color = $crop.GetPixel($px, $py)
                    if ($color.R -gt 238 -and $color.G -gt 238 -and $color.B -gt 238) {
                        $crop.SetPixel($px, $py, [System.Drawing.Color]::Black)
                    }
                }
            }
            $crop.Save((Join-Path $uiRoot "$Id.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $crop.Dispose()
        }
    }
    finally {
        $image.Dispose()
    }
}

$crops = @(
    @('main menu.png', 'tds_players_label', 1558, 96, 88, 30),
    @('main menu.png', 'play', 856, 886, 208, 60),
    @('Game mode selection screen.png', 'mode_hardcore', 397, 386, 170, 68),
    @('Game mode selection screen.png', 'mode_survival', 882, 386, 172, 68),
    @('Game mode selection screen.png', 'mode_special', 1100, 386, 198, 68),
    @('Hardcore difficulty.png', 'difficulty_hardcore', 757, 388, 183, 68),
    @('Survival selection screen.png', 'difficulty_easy', 307, 388, 113, 69),
    @('Survival selection screen.png', 'difficulty_casual', 540, 388, 124, 69),
    @('Survival selection screen.png', 'difficulty_intermediate', 745, 388, 193, 69),
    @('Survival selection screen.png', 'difficulty_molten', 1014, 388, 135, 69),
    @('Survival selection screen.png', 'difficulty_fallen', 1247, 388, 130, 69),
    @('Survival selection screen.png', 'difficulty_frost', 1475, 388, 105, 69),
    @('Squad size survival screen.png', 'squad_solo', 634, 523, 116, 57),
    @('Squad size survival screen.png', 'squad_duo', 989, 523, 111, 57),
    @('Squad size survival screen.png', 'squad_trio', 634, 720, 116, 60),
    @('Squad size survival screen.png', 'squad_quad', 989, 720, 116, 60),
    @('Special modes selection screen.png', 'special_badlands', 674, 624, 149, 59),
    @('Special modes selection screen.png', 'special_polluted', 900, 603, 158, 82),
    @('Special modes selection screen.png', 'special_pizza', 1109, 621, 150, 63),
    @('Survival map selection.png', 'vip_computer_survival', 1160, 210, 205, 205),
    @('Hardcore map selection.png', 'vip_computer_hardcore', 1180, 235, 205, 185),
    @('E popup.png', 'override_e_prompt', 928, 398, 98, 87),
    @('Override map popup.png', 'override_popup', 692, 230, 538, 35),
    @('Override map popup.png', 'filter_all', 688, 268, 75, 30),
    @('Override map popup.png', 'filter_easy', 768, 268, 51, 30),
    @('Override map popup.png', 'filter_normal', 823, 268, 70, 30),
    @('Override map popup.png', 'filter_hard', 897, 268, 54, 30),
    @('Override map popup.png', 'filter_insane', 955, 268, 61, 30),
    @('Hardcore map selection.png', 'modifiers_button', 20, 966, 82, 86),
    @('Modifiers.png', 'modifier_glass', 854, 333, 92, 94),
    @('Modifiers.png', 'modifier_limitation', 1076, 333, 94, 94),
    @('Modifiers.png', 'vote_modifiers', 1012, 897, 223, 52),
    @('Hardcore map selection.png', 'ready', 859, 881, 204, 61),
    @('Override map popup.png', 'hardcore_wretched_front', 697, 310, 100, 100),
    @('Override map popup.png', 'hardcore_outskirts_commune', 803, 310, 101, 100),
    @('Override map popup.png', 'hardcore_unknown_garden', 909, 310, 101, 100),
    @('Override map popup.png', 'hardcore_wrecked_battlefield', 1015, 310, 100, 100)
)
foreach ($crop in $crops) {
    Save-Crop -Source $crop[0] -Id $crop[1] -X $crop[2] -Y $crop[3] -Width $crop[4] -Height $crop[5]
}
Save-CropWhiteToBlack -Source 'Modifiers Icons.png' -Id 'modifier_committed' -X 31 -Y 235 -Width 74 -Height 78

$wikiUri = 'https://tds.fandom.com/api.php?action=parse&page=Maps&prop=wikitext&format=json&origin=*'
$wiki = Invoke-RestMethod -Uri $wikiUri -Headers @{ 'User-Agent' = 'TDSMacroStudio/0.2' } -TimeoutSec 30
$text = $wiki.parse.wikitext.'*'
$regularStart = $text.IndexOf('{{Header|Regular}}', [System.StringComparison]::OrdinalIgnoreCase)
$regularEnd = $text.IndexOf('{{Header|Community}}', $regularStart, [System.StringComparison]::OrdinalIgnoreCase)
if ($regularStart -lt 0 -or $regularEnd -lt 0) {
    throw 'Could not locate the Regular map section in the wiki source.'
}
$regular = $text.Substring($regularStart, $regularEnd - $regularStart)
$tablePattern = '(?ms)^!\s*\r?\n(?<icons>(?:\|\[\[File:[^\r\n]+\r?\n)+)\|-\s*\r?\n!Map\s*\r?\n(?<maps>(?:\|\[\[[^\r\n]+\r?\n)+)\|-\s*\r?\n!Difficulty\s*\r?\n(?<diffs>(?:\|\{\{Color\|[^\r\n]+\r?\n)+)'
$entries = [System.Collections.Generic.List[object]]::new()
foreach ($match in [regex]::Matches($regular, $tablePattern)) {
    $icons = @([regex]::Matches($match.Groups['icons'].Value, '\[\[File:(?<v>[^|\]]+)') |
        ForEach-Object { $_.Groups['v'].Value.Trim() })
    $maps = @([regex]::Matches($match.Groups['maps'].Value, '\[\[(?<v>[^\]|]+)(?:\|[^\]]+)?\]\]') |
        ForEach-Object { $_.Groups['v'].Value.Trim() })
    $diffs = @([regex]::Matches($match.Groups['diffs'].Value, '\{\{Color\|(?<v>[^}|]+)') |
        ForEach-Object { $_.Groups['v'].Value.Trim() })
    $count = [Math]::Min($icons.Count, [Math]::Min($maps.Count, $diffs.Count))
    for ($i = 0; $i -lt $count; $i++) {
        $safe = ($maps[$i] -replace '[^A-Za-z0-9]+', '_').Trim('_').ToLowerInvariant()
        $entries.Add([pscustomobject]@{
            Name = $maps[$i]
            Difficulty = $diffs[$i]
            WikiIcon = $icons[$i]
            Asset = "maps/$safe.png"
        })
    }
}
if ($entries.Count -lt 20) {
    throw "Parsed only $($entries.Count) regular maps; refusing to generate an incomplete catalog."
}

$hardcore = @(
    [pscustomobject]@{ Name = 'Outskirts Commune'; Difficulty = 'Normal'; Asset = 'ui/hardcore_outskirts_commune.png' },
    [pscustomobject]@{ Name = 'Unknown Garden'; Difficulty = 'Normal'; Asset = 'ui/hardcore_unknown_garden.png' },
    [pscustomobject]@{ Name = 'Wrecked Battlefield'; Difficulty = 'Normal'; Asset = 'ui/hardcore_wrecked_battlefield.png' },
    [pscustomobject]@{ Name = 'Wretched Front'; Difficulty = 'Easy'; Asset = 'ui/hardcore_wretched_front.png' }
)
$catalog = [pscustomobject]@{
    GeneratedUtc = [DateTime]::UtcNow.ToString('o')
    Source = 'https://tds.fandom.com/wiki/Maps'
    ReferenceClientWidth = 1920
    ReferenceClientHeight = 1057
    RegularMaps = $entries
    HardcoreMaps = $hardcore
}
$catalog | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $assetRoot 'maps.json') -Encoding utf8

Write-Output "Generated $($crops.Count) UI templates and $($entries.Count) regular map records."
Write-Output 'Run DownloadMapIcons.py with Python/Pillow to convert the wiki WebP thumbnails to PNG.'
