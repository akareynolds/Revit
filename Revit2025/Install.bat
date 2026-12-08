@echo off
set DEST=%APPDATA%\Autodesk\Revit\Addins\2025
if not exist "%DEST%\BeamSupportCheck" mkdir "%DEST%\BeamSupportCheck"
copy /Y "%~dp0BeamSupportCheck\BeamSupportCheck.dll" "%DEST%\BeamSupportCheck\" >nul
copy /Y "%~dp0BeamSupportCheck.addin" "%DEST%\" >nul
echo Installed Beam Support Check for Revit 2025 to %DEST%
echo Close and reopen Revit, then choose Always Load if prompted.
pause
