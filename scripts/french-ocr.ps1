param([Parameter(Mandatory)][ValidateSet('Check', 'Collect', 'Restore')][string]$Action, [string]$Folder = 'french-ocr')

$ErrorActionPreference = 'Stop'
$places = @{
    'OCR'      = 'C:\Windows\OCR\fr-fr', '*'
    'System32' = 'C:\Windows\System32', 'NlsData000c.dll', 'NlsLexicons000c.dll'
}
$wordBreaker = 'HKLM\SYSTEM\CurrentControlSet\Control\ContentIndex\Language\French_French'
$classes = 'HKLM\SOFTWARE\Classes\CLSID'

function Copy-Place($from, $to, $files) {
    robocopy $from $to $files /B /R:1 /W:1 /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
}

function Invoke-Reg {
    & reg.exe @args
    if ($LASTEXITCODE) { throw "reg $args failed with exit code $LASTEXITCODE" }
}

function Save-WordBreaker($to) {
    $null = New-Item -ItemType Directory -Force $to
    $settings = Get-ItemProperty "Registry::$($wordBreaker -replace '^HKLM', 'HKEY_LOCAL_MACHINE')"
    Invoke-Reg export $wordBreaker "$to\language.reg" /y
    Invoke-Reg export "$classes\$($settings.WBreakerClass)" "$to\word-breaker.reg" /y
    Invoke-Reg export "$classes\$($settings.StemmerClass)" "$to\stemmer.reg" /y
}

function Restore-WordBreaker($from) {
    foreach ($name in 'language', 'word-breaker', 'stemmer') { Invoke-Reg import "$from\$name.reg" }
}

function Read-Text($text) {
    Add-Type -AssemblyName System.Drawing, System.Runtime.WindowsRuntime
    $null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]
    $null = [Windows.Globalization.Language, Windows.Foundation, ContentType = WindowsRuntime]
    $null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Foundation, ContentType = WindowsRuntime]
    $asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() |
        Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' }
    function Wait-For($operation, $type) { $asTask.MakeGenericMethod($type).Invoke($null, @($operation)).GetAwaiter().GetResult() }

    $languages = [Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages | ForEach-Object LanguageTag
    Write-Host "OCR languages: $($languages -join ', ')"
    if (-not ($languages -like 'fr*')) { throw 'French OCR is not available' }

    $bitmap = New-Object System.Drawing.Bitmap 900, 120
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear('White')
    $graphics.DrawString($text, (New-Object System.Drawing.Font 'Segoe UI', 32), [System.Drawing.Brushes]::Black, 20, 25)
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, 'Png')
    $stream.Position = 0
    $decoder = Wait-For ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync([System.IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($stream))) ([Windows.Graphics.Imaging.BitmapDecoder])
    $picture = Wait-For ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
    $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage([Windows.Globalization.Language]'fr-FR')
    (Wait-For ($engine.RecognizeAsync($picture)) ([Windows.Media.Ocr.OcrResult])).Text
}

switch ($Action) {
    'Collect' {
        foreach ($name in $places.Keys) { $from, $files = $places[$name]; Copy-Place $from "$Folder\$name" $files }
        Save-WordBreaker "$Folder\registry"
    }
    'Restore' {
        foreach ($name in $places.Keys) { $to, $files = $places[$name]; Copy-Place "$Folder\$name" $to $files }
        Restore-WordBreaker "$Folder\registry"
    }
    'Check' {
        $expected = "Bois de Fr$([char]0xEA)ne " + "coup$([char]0xE9)"
        $read = Read-Text $expected
        "Expected '$expected', read '$read'"
        if ($read -cne $expected) { throw 'French OCR does not read the sample' }
    }
}
exit 0
