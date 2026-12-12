@echo off
cd /d "%~dp0"

echo Stopping running app and .NET build servers...
taskkill /f /im EdgeMusicBar.exe >nul 2>&1
dotnet build-server shutdown >nul 2>&1

if exist obj (
    attrib -r /s /d obj\*.* >nul 2>&1
    rmdir /s /q obj >nul 2>&1
)
if exist bin (
    attrib -r /s /d bin\*.* >nul 2>&1
    rmdir /s /q bin >nul 2>&1
)

if not exist app.ico (
  echo Generating app.ico...
  powershell -NoProfile -ExecutionPolicy Bypass -Command ^
    "Add-Type -AssemblyName System.Drawing; $b=New-Object System.Drawing.Bitmap 48,48; $g=[System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode='AntiAlias'; $g.Clear([System.Drawing.Color]::Transparent); $bg=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(245,16,18,24)); $g.FillEllipse($bg,2,2,44,44); $pen=New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(160,255,255,255),2); $g.DrawEllipse($pen,2,2,44,44); $gr=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(29,185,84)); $wh=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White); $g.FillRectangle($gr,12,20,5,15); $g.FillRectangle($wh,21,12,6,23); $g.FillRectangle($gr,31,17,5,18); $ms=New-Object System.IO.MemoryStream; $b.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png); $png=$ms.ToArray(); $fs=[System.IO.File]::Create('app.ico'); $bw=New-Object System.IO.BinaryWriter($fs); $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1); $bw.Write([byte]48); $bw.Write([byte]48); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$png.Length); $bw.Write([uint32]22); $bw.Write($png); $bw.Close(); $fs.Close(); $g.Dispose(); $b.Dispose()"
)

echo Building EdgeMusicBar.exe...
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true --disable-build-servers -m:1 -o .\dist
if errorlevel 1 (
    echo Build failed!
    pause
    exit /b 1
)

echo.
echo Done! Launching EdgeMusicBar.exe...
start "" "%~dp0dist\EdgeMusicBar.exe"
pause