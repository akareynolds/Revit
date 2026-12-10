@echo off
set DEST=%APPDATA%\Autodesk\Revit\Addins\2025
if not exist "%DEST%\StudCounter" mkdir "%DEST%\StudCounter"
copy /Y "%~dp0StudCounter\StudCounter.dll" "%DEST%\StudCounter\" >nul
copy /Y "%~dp0StudCounter.addin" "%DEST%\" >nul
if not exist "%DEST%\CamberSize" mkdir "%DEST%\CamberSize"
copy /Y "%~dp0CamberSize\CamberSize.dll" "%DEST%\CamberSize\" >nul
copy /Y "%~dp0CamberSize.addin" "%DEST%\" >nul
if not exist "%DEST%\BeamBraceForce" mkdir "%DEST%\BeamBraceForce"
copy /Y "%~dp0BeamBraceForce\BeamBraceForce.dll" "%DEST%\BeamBraceForce\" >nul
copy /Y "%~dp0BeamBraceForce.addin" "%DEST%\" >nul
if not exist "%DEST%\BeamSupportCheck" mkdir "%DEST%\BeamSupportCheck"
copy /Y "%~dp0BeamSupportCheck\BeamSupportCheck.dll" "%DEST%\BeamSupportCheck\" >nul
copy /Y "%~dp0BeamSupportCheck.addin" "%DEST%\" >nul
if not exist "%DEST%\OpeningXLines" mkdir "%DEST%\OpeningXLines"
copy /Y "%~dp0OpeningXLines\OpeningXLines.dll" "%DEST%\OpeningXLines\" >nul
copy /Y "%~dp0OpeningXLines.addin" "%DEST%\" >nul
if not exist "%DEST%\OpeningFraming" mkdir "%DEST%\OpeningFraming"
copy /Y "%~dp0OpeningFraming\OpeningFraming.dll" "%DEST%\OpeningFraming\" >nul
copy /Y "%~dp0OpeningFraming.addin" "%DEST%\" >nul
echo Installed the SmithGroup structural add-ins for Revit 2025 to %DEST%
echo Open Revit and choose Always Load if prompted.
pause
