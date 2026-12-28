# Unzips a packaged release the way a tester would, opens the app from it and checks that its window comes up with the
# right version. Saves a picture of the screen beside the zip.
#
#   powershell -ExecutionPolicy Bypass -File tools\check-release.ps1 -Folder <folder holding the zip>

param([Parameter(Mandatory)][string]$Folder)

$ErrorActionPreference = "Stop"
$zip = Get-ChildItem -Path $Folder -Filter "CourseDesignerStudio-*-win-x64.zip" | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $zip) { throw "No release zip in $Folder" }
$version = $zip.Name -replace '^CourseDesignerStudio-(.+)-win-x64\.zip$', '$1'

$unzipped = Join-Path ([IO.Path]::GetTempPath()) "studio-check-$([guid]::NewGuid())"
Expand-Archive -LiteralPath $zip.FullName -DestinationPath $unzipped
$app = Join-Path $unzipped $zip.BaseName
foreach ($part in "CourseDesignerStudio.exe", "README.txt", "fonts", "estimate") {
    if (-not (Test-Path -LiteralPath (Join-Path $app $part))) { throw "$part is missing from the zip" }
}

$studio = Start-Process (Join-Path $app "CourseDesignerStudio.exe") -PassThru
try {
    $title = ""
    foreach ($second in 1..90) {
        Start-Sleep -Seconds 1
        $studio.Refresh()
        if ($studio.HasExited) { throw "The app closed by itself (exit code $($studio.ExitCode))" }
        $title = $studio.MainWindowTitle
        if ($title) { break }
    }
    Start-Sleep -Seconds 5

    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $picture = New-Object Drawing.Bitmap $screen.Width, $screen.Height
    [Drawing.Graphics]::FromImage($picture).CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
    $picture.Save((Join-Path (Resolve-Path $Folder) "window.png"))

    $studio.Refresh()
    if ($studio.HasExited) { throw "The app closed by itself (exit code $($studio.ExitCode))" }
    if ($title -ne "Course Designer Studio $version") { throw "Expected the window 'Course Designer Studio $version', found '$title'" }
    "Opened: $title"
}
finally {
    if (-not $studio.HasExited) { $studio.Kill() }
}
