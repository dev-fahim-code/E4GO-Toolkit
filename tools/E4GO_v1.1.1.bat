@echo off
setlocal EnableDelayedExpansion
title E4GO - all-in-one toolkit

:: ============================================================
::  E4GO v1.1.1   (all-in-one Windows toolkit)
::  v1.1.1: adds confirmations and prevents report overwrite.
::  Three toolkits in one file:
::    - BetterCMD (MIT)   Windows toolkit menu
::    - Game Crash Fix    fixes for games that crash or lag
::    - Intrusion Check   read-only check for signs of a break-in
::  Usage : Right-click and choose "Run as administrator"
::          for full functionality (or press E in the menu).
:: ============================================================

set "VER=1.1.1"
set "SELF=%~f0"
set "DATA=%APPDATA%\E4GO"
if not exist "%DATA%" mkdir "%DATA%" >nul 2>&1
set "CFG=%DATA%\settings.ini"
set "FAV=%DATA%\favorites.txt"
set "LOGFILE=%DATA%\glowup.log"

:: ---- Load settings (defaults first) ------------------------
set "CFG_THEME=ocean"
set "CFG_LOGGING=on"
if exist "%CFG%" for /f "usebackq tokens=1,* delims==" %%a in ("%CFG%") do set "CFG_%%a=%%b"

set "ISADMIN=0"
net session >nul 2>&1 && set "ISADMIN=1"

:: ---- Create the ESC character for ANSI colors --------------
set "ESC="
for /f "tokens=1,2 delims=#" %%a in ('"prompt #$H#$E# & echo on & for %%b in (1) do rem"') do set "ESC=%%b"
if not defined ESC set "CFG_THEME=classic"
call :SETTHEME

if not exist "%CFG%" call :SAVECFG
call :LOG "Session started v%VER% admin=%ISADMIN%"

:: ============================================================
:MAIN
cls
call :HEADER
echo   %Y%[1]%R%  System Information          %D%the specs, no cap%R%
echo   %Y%[2]%R%  Network Tools               %D%wifi, ping, ports%R%
echo   %Y%[3]%R%  Updates ^& Package Managers  %D%stay current%R%
echo   %Y%[4]%R%  System Repair               %D%fix the glitch%R%
echo   %Y%[5]%R%  Cleanup ^& Optimization      %D%declutter era%R%
echo   %Y%[6]%R%  Processes ^& Services        %D%who is eating your RAM%R%
echo   %Y%[7]%R%  Disk ^& Storage              %D%space check%R%
echo   %Y%[8]%R%  Security ^& Defender         %D%lock it down%R%
echo   %Y%[9]%R%  Files ^& Folders             %D%find and move stuff%R%
echo   %Y%[10]%R% Quick Launch Windows Tools  %D%shortcuts%R%
echo   %Y%[11]%R% Power ^& Shutdown            %D%sleep, restart, boot menu%R%
echo   %Y%[12]%R% Game Crash Fix              %D%no more L's mid-match%R%
echo   %Y%[13]%R% Intrusion Check             %D%is someone in my PC%R%
echo.
echo   %A%--- TOOLS ---%R%
echo   %Y%[F]%R%  Favorites - your own commands
echo   %Y%[A]%R%  UPDATE EVERYTHING - one click
echo   %Y%[T]%R%  Settings ^& themes
echo   %Y%[L]%R%  View action log
echo   %Y%[E]%R%  Restart as Administrator
echo   %Y%[0]%R%  Exit
echo.
set "ch="
set /p "ch=  Select an option: "
if "!ch!"=="1"  goto SYSINFO
if "!ch!"=="2"  goto NETWORK
if "!ch!"=="3"  goto UPDATES
if "!ch!"=="4"  goto REPAIR
if "!ch!"=="5"  goto CLEANUP
if "!ch!"=="6"  goto PROCS
if "!ch!"=="7"  goto DISK
if "!ch!"=="8"  goto SECURITY
if "!ch!"=="9"  goto FILES
if "!ch!"=="10" goto LAUNCH
if "!ch!"=="11" goto POWER
if "!ch!"=="12" goto GAMEFIX
if "!ch!"=="13" goto INTRUSION
if /i "!ch!"=="F" goto FAVS
if /i "!ch!"=="A" goto UPDATEALL
if /i "!ch!"=="T" goto SETTINGS
if /i "!ch!"=="L" goto VIEWLOG
if /i "!ch!"=="E" goto ELEVATE
if "!ch!"=="0"  goto EXIT
goto MAIN

:EXIT
call :LOG "Session ended"
color
echo.%R%
exit /b

:: ------------------------------------------------------------
:HEADER
if "%ISADMIN%"=="1" (set "ADM=%G%Administrator%R%") else (set "ADM=%E%Standard user%R% %D%- some commands need admin%R%")
echo %A%============================================================%R%
echo %A%                P C   G L O W   U P%R%  %D%v%VER%  no cap%R%
echo %A%============================================================%R%
echo   User: %USERNAME%   PC: %COMPUTERNAME%   Mode: %ADM%
echo %A%============================================================%R%
echo.
exit /b

:: ------------------------------------------------------------
:: Helpers
:: REQADMIN: returns 1 (after printing a hint) when not running as Administrator
:REQADMIN
if "%ISADMIN%"=="1" exit /b 0
echo   %E%This option needs Administrator rights.%R%
echo   Go back to the main menu and press E to restart as Administrator.
exit /b 1

:: GETDESK: sets DESK to the real Desktop folder (works when the Desktop is on OneDrive)
:GETDESK
set "DESK="
for /f "usebackq delims=" %%d in (`powershell -NoProfile -Command "[Environment]::GetFolderPath('Desktop')"`) do set "DESK=%%d"
if not defined DESK set "DESK=%USERPROFILE%\Desktop"
exit /b

:: UNQ: removes double quotes from the variable named in %1 (paths pasted with "Copy as path")
:UNQ
if defined %1 set "%1=!%1:"=!"
exit /b

:ELEVATE
if "%ISADMIN%"=="1" (
    echo Already running as Administrator.
    pause
    goto MAIN
)
call :LOG "Restart as administrator"
set "SELFQ=%SELF:'=''%"
powershell -NoProfile -Command "try{Start-Process -FilePath '%SELFQ%' -Verb RunAs -ErrorAction Stop}catch{exit 1}"
if errorlevel 1 goto ELEV_FAIL
exit /b
:ELEV_FAIL
echo   The administrator prompt was cancelled or failed.
pause
goto MAIN

:: ------------------------------------------------------------
:: Logging: appends a timestamped line when logging is on
:LOG
if /i not "%CFG_LOGGING%"=="on" exit /b
set "LMSG=%~1"
>>"%LOGFILE%" echo [%date% %time:~0,8%] !LMSG!
exit /b

:VIEWLOG
cls
call :HEADER
echo %A%  --- ACTION LOG - last 40 entries ---%R%
echo   %D%%LOGFILE%%R%
echo.
powershell -NoProfile -Command "$f=$env:LOGFILE; if(Test-Path $f){Get-Content $f -Tail 40}else{'No log yet.'}"
echo.
pause
goto MAIN

:: ------------------------------------------------------------
:: Settings storage
:SAVECFG
>"%CFG%" echo THEME=%CFG_THEME%
>>"%CFG%" echo LOGGING=%CFG_LOGGING%
:: READONLY belongs to the desktop app. It was loaded above like every key; write it back so saving a theme
:: or the logging switch here does not silently turn the app's read-only mode off.
if defined CFG_READONLY (>>"%CFG%" echo READONLY=%CFG_READONLY%)
exit /b

:: ------------------------------------------------------------
:: Themes: sets the color variables used by every menu
:SETTHEME
set "A=" & set "Y=" & set "G=" & set "E=" & set "D=" & set "R="
if /i "%CFG_THEME%"=="classic" (
    color 0A
    exit /b
)
color 07
set "R=%ESC%[0m"
set "Y=%ESC%[93m"
set "G=%ESC%[92m"
set "E=%ESC%[91m"
set "D=%ESC%[90m"
if /i "%CFG_THEME%"=="ocean"  set "A=%ESC%[96m"
if /i "%CFG_THEME%"=="matrix" set "A=%ESC%[92m"
if /i "%CFG_THEME%"=="sunset" set "A=%ESC%[38;5;208m"
if /i "%CFG_THEME%"=="violet" set "A=%ESC%[95m"
if not defined A set "A=%ESC%[96m"
exit /b

:SETTINGS
cls
call :HEADER
echo %A%  --- SETTINGS ^& THEMES ---%R%
echo   %Y%[1]%R%  Change color theme     %D%current: %CFG_THEME%%R%
echo   %Y%[2]%R%  Action logging         %D%current: %CFG_LOGGING%%R%
echo   %Y%[3]%R%  Open log in Notepad
echo   %Y%[4]%R%  Clear log
echo   %Y%[5]%R%  Open data folder
echo   %Y%[0]%R%  Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" goto THEMEPICK
if "!c!"=="2" goto SET_LOGGING
if "!c!"=="3" (
    start "" notepad "%LOGFILE%" & goto SETTINGS
)
if "!c!"=="4" (
    del /q "%LOGFILE%" >nul 2>&1 & echo Log cleared. & echo. & pause & goto SETTINGS
)
if "!c!"=="5" (
    start "" explorer "%DATA%" & goto SETTINGS
)
if "!c!"=="0" goto MAIN
goto SETTINGS

:SET_LOGGING
if /i "%CFG_LOGGING%"=="on" (set "CFG_LOGGING=off") else (set "CFG_LOGGING=on")
call :SAVECFG
goto SETTINGS

:THEMEPICK
cls
call :HEADER
echo %A%  --- CHOOSE A THEME ---%R%
echo   %Y%[1]%R%  %ESC%[96mOcean%R%    cyan
echo   %Y%[2]%R%  %ESC%[92mMatrix%R%   green
echo   %Y%[3]%R%  %ESC%[38;5;208mSunset%R%   orange
echo   %Y%[4]%R%  %ESC%[95mViolet%R%   purple
echo   %Y%[5]%R%  Classic  green text, no ANSI colors - use this if colors look broken
echo   %Y%[0]%R%  Back
echo.
set "tc="
set /p "tc=  Select: "
if not defined tc goto SETTINGS
if "!tc!"=="0" goto SETTINGS
if "!tc!"=="1" set "CFG_THEME=ocean"
if "!tc!"=="2" set "CFG_THEME=matrix"
if "!tc!"=="3" set "CFG_THEME=sunset"
if "!tc!"=="4" set "CFG_THEME=violet"
if "!tc!"=="5" set "CFG_THEME=classic"
call :SETTHEME
call :SAVECFG
call :LOG "Theme set > %CFG_THEME%"
goto SETTINGS

:: ============================================================
:: FAVORITES - your own commands, stored in favorites.txt as
::   Name|command
:FAV_INIT
if exist "%FAV%" exit /b
>"%FAV%" echo Update all apps^|winget upgrade --all --silent --accept-package-agreements --accept-source-agreements
>>"%FAV%" echo Flush DNS^|ipconfig /flushdns
>>"%FAV%" echo Show IPv4 address^|ipconfig ^| findstr /i "IPv4"
>>"%FAV%" echo List open ports^|netstat -ano
exit /b

:FAVS
cls
call :HEADER
call :FAV_INIT
echo   %D%Favorites are commands you create. Run only commands you understand.%R%
if "%ISADMIN%"=="1" echo   %E%Warning: favorites run with Administrator rights in this session.%R%
echo %A%  --- FAVORITES ---%R%
set /a "fi=0"
for /f "usebackq tokens=1,* delims=|" %%a in ("%FAV%") do (
    set /a fi+=1
    echo   %Y%[!fi!]%R% %%a  %D%- %%b%R%
)
if %fi%==0 echo   No favorites yet - press A to add one.
echo.
echo   %Y%[A]%R% Add   %Y%[R]%R% Remove   %Y%[E]%R% Edit in Notepad   %Y%[0]%R% Back
echo   Type a number to run that favorite.
echo.
set "fsel="
set /p "fsel=  Select: "
if not defined fsel goto FAVS
if "!fsel!"=="0" goto MAIN
if /i "!fsel!"=="A" goto FAV_ADD
if /i "!fsel!"=="R" goto FAV_DEL
if /i "!fsel!"=="E" (
    start /wait "" notepad "%FAV%" & goto FAVS
)
goto FAV_RUN

:FAV_RUN
set "FCMD="
set "FNAME="
set /a "fj=0"
for /f "usebackq tokens=1,* delims=|" %%a in ("%FAV%") do (
    set /a fj+=1
    if "!fj!"=="!fsel!" (
        set "FNAME=%%a"
        set "FCMD=%%b"
    )
)
if not defined FCMD (
    echo   Invalid selection.
    pause
    goto FAVS
)
echo.
echo   %A%Running:%R% !FCMD!
echo.
call :LOG "Favorite run > !FNAME!"
cmd /v:off /c "!FCMD!"
echo.
pause
goto FAVS

:FAV_ADD
set "fn="
set "fcm="
set /p "fn=  Name (e.g. Flush DNS): "
set /p "fcm=  Command (e.g. ipconfig /flushdns): "
if not defined fn goto FAVS
if not defined fcm goto FAVS
set "fn=!fn:|=-!"
>>"%FAV%" echo !fn!^|!fcm!
call :LOG "Favorite added > !fn!"
goto FAVS

:FAV_DEL
set "dn="
set /p "dn=  Number to remove: "
if not defined dn goto FAVS
set "dnbad="
for /f "delims=0123456789" %%x in ("!dn!") do set "dnbad=1"
if defined dnbad (echo   Enter a favorite number using digits only. & goto FAVS)
set /a "fk=0"
>"%FAV%.tmp" (
    for /f "usebackq delims=" %%L in ("%FAV%") do (
        set /a fk+=1
        if "!fk!" neq "!dn!" echo %%L
    )
)
move /y "%FAV%.tmp" "%FAV%" >nul
call :LOG "Favorite removed > #!dn!"
goto FAVS

:: ============================================================
:SYSINFO
cls
call :HEADER
echo %A%  --- SYSTEM INFORMATION ---%R%
echo   %Y%[1]%R% Full system info
echo   %Y%[2]%R% Windows version
echo   %Y%[3]%R% CPU, RAM and BIOS summary
echo   %Y%[4]%R% Installed drivers
echo   %Y%[5]%R% Installed programs
echo   %Y%[6]%R% Installed Windows patches
echo   %Y%[7]%R% Windows activation status
echo   %Y%[8]%R% Environment variables
echo   %Y%[9]%R% Battery report (laptops)
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "System Information > Full system info"
if "!c!"=="1" (
    systeminfo & goto SYSINFO_B
)
if "!c!"=="2" call :LOG "System Information > Windows version"
if "!c!"=="2" (
    ver & powershell -NoProfile -Command "(Get-CimInstance Win32_OperatingSystem) | Select Caption,Version,BuildNumber,OSArchitecture | Format-List" & goto SYSINFO_B
)
if "!c!"=="3" call :LOG "System Information > CPU, RAM and BIOS summary"
if "!c!"=="3" (
    powershell -NoProfile -Command "Get-CimInstance Win32_Processor | Select Name,NumberOfCores,NumberOfLogicalProcessors | Format-List; Get-CimInstance Win32_ComputerSystem | Select Manufacturer,Model,@{n='RAM_GB';e={[math]::Round($_.TotalPhysicalMemory/1GB,1)}} | Format-List; Get-CimInstance Win32_BIOS | Select SMBIOSBIOSVersion,ReleaseDate | Format-List" & goto SYSINFO_B
)
if "!c!"=="4" call :LOG "System Information > Installed drivers"
if "!c!"=="4" (
    driverquery /v | more & goto SYSINFO_B
)
if "!c!"=="5" call :LOG "System Information > Installed programs"
if "!c!"=="5" (
    winget list & goto SYSINFO_B
)
if "!c!"=="6" call :LOG "System Information > Installed Windows patches"
if "!c!"=="6" (
    powershell -NoProfile -Command "Get-HotFix | Sort InstalledOn -Descending | Format-Table -AutoSize" & goto SYSINFO_B
)
if "!c!"=="7" call :LOG "System Information > Windows activation status"
if "!c!"=="7" (
    cscript //nologo %windir%\system32\slmgr.vbs /xpr & goto SYSINFO_B
)
if "!c!"=="8" call :LOG "System Information > Environment variables"
if "!c!"=="8" (
    set | more & goto SYSINFO_B
)
if "!c!"=="9" call :LOG "System Information > Battery report (laptops)"
if "!c!"=="9" goto SYS_BATT
if "!c!"=="0" goto MAIN
goto SYSINFO
:SYS_BATT
call :GETDESK
for /f "usebackq delims=" %%d in (`powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"`) do set "BATTSTAMP=%%d"
if not defined BATTSTAMP set "BATTSTAMP=%RANDOM%"
set "BATTREPORT=!DESK!\battery-report-!BATTSTAMP!.html"
powercfg /batteryreport /output "!BATTREPORT!"
if exist "!BATTREPORT!" echo Saved to "!BATTREPORT!"
if not exist "!BATTREPORT!" echo No battery report was created. This PC may not have a battery.
goto SYSINFO_B
:SYSINFO_B
echo.
pause
goto SYSINFO

:: ============================================================
:NETWORK
cls
call :HEADER
echo %A%  --- NETWORK TOOLS ---%R%
echo   %Y%[1]%R%  Show IP configuration
echo   %Y%[2]%R%  Show public IP address
echo   %Y%[3]%R%  Ping a host
echo   %Y%[4]%R%  Trace route to a host
echo   %Y%[5]%R%  DNS lookup
echo   %Y%[6]%R%  Flush DNS cache
echo   %Y%[7]%R%  Release and renew IP
echo   %Y%[8]%R%  Active connections and ports
echo   %Y%[9]%R%  Saved Wi-Fi networks
echo   %Y%[10]%R% Show password of a saved Wi-Fi
echo   %Y%[11]%R% Available Wi-Fi networks nearby
echo   %Y%[12]%R% Reset network stack (admin, restart needed)
echo   %Y%[13]%R% Show MAC addresses
echo   %Y%[14]%R% ARP table
echo   %Y%[15]%R% Internet connection check (ping Google/Cloudflare)
echo   %Y%[0]%R%  Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Network Tools > Show IP configuration"
if "!c!"=="1" (
    ipconfig /all & goto NET_B
)
if "!c!"=="2" call :LOG "Network Tools > Show public IP address"
if "!c!"=="2" (
    powershell -NoProfile -Command "try{(Invoke-RestMethod https://api.ipify.org)}catch{'Could not reach the internet'}" & goto NET_B
)
if "!c!"=="3" call :LOG "Network Tools > Ping a host"
if "!c!"=="3"  goto NET_PING
if "!c!"=="4" call :LOG "Network Tools > Trace route to a host"
if "!c!"=="4"  goto NET_TRACE
if "!c!"=="5" call :LOG "Network Tools > DNS lookup"
if "!c!"=="5"  goto NET_DNS
if "!c!"=="6" call :LOG "Network Tools > Flush DNS cache"
if "!c!"=="6" (
    ipconfig /flushdns & goto NET_B
)
if "!c!"=="7" call :LOG "Network Tools > Release and renew IP"
if "!c!"=="7" (
    ipconfig /release & ipconfig /renew & goto NET_B
)
if "!c!"=="8" call :LOG "Network Tools > Active connections and ports"
if "!c!"=="8" (
    netstat -ano | more & goto NET_B
)
if "!c!"=="9" call :LOG "Network Tools > Saved Wi-Fi networks"
if "!c!"=="9" (
    netsh wlan show profiles & goto NET_B
)
if "!c!"=="10" call :LOG "Network Tools > Show password of a saved Wi-Fi"
if "!c!"=="10" goto NET_WIFIPASS
if "!c!"=="11" call :LOG "Network Tools > Available Wi-Fi networks nearby"
if "!c!"=="11" (
    netsh wlan show networks mode=bssid | more & goto NET_B
)
if "!c!"=="12" call :LOG "Network Tools > Reset network stack (admin, restart needed)"
if "!c!"=="12" goto NET_RESET
if "!c!"=="13" call :LOG "Network Tools > Show MAC addresses"
if "!c!"=="13" (
    getmac /v & goto NET_B
)
if "!c!"=="14" call :LOG "Network Tools > ARP table"
if "!c!"=="14" (
    arp -a & goto NET_B
)
if "!c!"=="15" call :LOG "Network Tools > Internet connection check (ping Google/Cloudflare)"
if "!c!"=="15" (
    ping -n 4 8.8.8.8 & ping -n 4 1.1.1.1 & goto NET_B
)
if "!c!"=="0"  goto MAIN
goto NETWORK
:NET_PING
set "h="
set /p "h=  Host or IP to ping: "
if defined h ping "!h!"
goto NET_B
:NET_TRACE
set "h="
set /p "h=  Host or IP to trace: "
if defined h tracert "!h!"
goto NET_B
:NET_DNS
set "h="
set /p "h=  Domain to look up: "
if defined h nslookup "!h!"
goto NET_B
:NET_WIFIPASS
set "w="
set /p "w=  Wi-Fi profile name: "
if not defined w goto NET_B
echo   This displays the saved Wi-Fi password in plain text. Keep it private.
set "wyn="
set /p "wyn=Continue? (Y/N): "
if /i "!wyn!"=="Y" netsh wlan show profile name="!w!" key=clear | findstr /i "SSID Authentication Key"
if /i not "!wyn!"=="Y" echo   Cancelled.
goto NET_B
:NET_RESET
call :REQADMIN || goto NET_B
echo This resets Winsock, TCP/IP and DNS. A restart is required afterward.
set "yn="
set /p "yn=  Continue? (Y/N): "
if /i not "!yn!"=="Y" goto NETWORK
netsh winsock reset
netsh int ip reset
ipconfig /flushdns
echo Done. Please restart your PC.
goto NET_B
:NET_B
echo.
pause
goto NETWORK

:: ============================================================
:UPDATES
cls
call :HEADER
echo %A%  --- UPDATES ^& PACKAGE MANAGERS ---%R%
echo   %Y%[1]%R%  winget: list available upgrades
echo   %Y%[2]%R%  winget: upgrade ALL apps
echo   %Y%[3]%R%  winget: upgrade ALL (include unknown versions)
echo   %Y%[4]%R%  winget: search an app
echo   %Y%[5]%R%  winget: install an app by name or ID
echo   %Y%[6]%R%  winget: uninstall an app
echo   %Y%[7]%R%  winget: export installed apps to Desktop
echo   %Y%[8]%R%  winget: import apps from Desktop list
echo   %Y%[9]%R%  Chocolatey: upgrade all
echo   %Y%[10]%R% Scoop: update all
echo   %Y%[11]%R% npm: update global packages
echo   %Y%[12]%R% pip: upgrade pip
echo   %Y%[13]%R% Windows Update: scan and install
echo   %Y%[14]%R% Open Windows Update settings
echo   %Y%[0]%R%  Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Updates And Package Managers > winget: list available upgrades"
if "!c!"=="1" (
    winget upgrade & goto UPD_B
)
if "!c!"=="2" call :LOG "Updates And Package Managers > winget: upgrade ALL apps"
if "!c!"=="2" (
    winget upgrade --all --silent --accept-package-agreements --accept-source-agreements & goto UPD_B
)
if "!c!"=="3" call :LOG "Updates And Package Managers > winget: upgrade ALL (include unknown versions)"
if "!c!"=="3" (
    winget upgrade --all --include-unknown --silent --accept-package-agreements --accept-source-agreements & goto UPD_B
)
if "!c!"=="4" call :LOG "Updates And Package Managers > winget: search an app"
if "!c!"=="4"  goto UPD_SEARCH
if "!c!"=="5" call :LOG "Updates And Package Managers > winget: install an app by name or ID"
if "!c!"=="5"  goto UPD_INSTALL
if "!c!"=="6" call :LOG "Updates And Package Managers > winget: uninstall an app"
if "!c!"=="6"  goto UPD_UNINSTALL
if "!c!"=="7" call :LOG "Updates And Package Managers > winget: export installed apps to Desktop"
if "!c!"=="7" (
    call :GETDESK & winget export -o "!DESK!\apps.json" & goto UPD_B
)
if "!c!"=="8" call :LOG "Updates And Package Managers > winget: import apps from Desktop list"
if "!c!"=="8" (
    call :GETDESK & winget import -i "!DESK!\apps.json" --accept-package-agreements --accept-source-agreements & goto UPD_B
)
if "!c!"=="9" call :LOG "Updates And Package Managers > Chocolatey: upgrade all"
if "!c!"=="9" (
    call :RUNIF choco "choco upgrade all -y" & goto UPD_B
)
if "!c!"=="10" call :LOG "Updates And Package Managers > Scoop: update all"
if "!c!"=="10" (
    call :RUNIF scoop "scoop update *" & goto UPD_B
)
if "!c!"=="11" call :LOG "Updates And Package Managers > npm: update global packages"
if "!c!"=="11" (
    call :RUNIF npm "npm update -g" & goto UPD_B
)
if "!c!"=="12" call :LOG "Updates And Package Managers > pip: upgrade pip"
if "!c!"=="12" (
    call :RUNIF python "python -m pip install --upgrade pip" & goto UPD_B
)
if "!c!"=="13" call :LOG "Updates And Package Managers > Windows Update: scan and install"
if "!c!"=="13" (
    usoclient StartScan & usoclient StartDownload & usoclient StartInstall & echo Windows Update commands sent. Open Windows Update in Settings to see progress. & goto UPD_B
)
if "!c!"=="14" call :LOG "Updates And Package Managers > Open Windows Update settings"
if "!c!"=="14" (
    start ms-settings:windowsupdate & goto UPDATES
)
if "!c!"=="0"  goto MAIN
goto UPDATES
:UPD_SEARCH
set "app="
set /p "app=  App name to search: "
if defined app winget search "!app!"
goto UPD_B
:UPD_INSTALL
set "app="
set /p "app=  App name or ID to install: "
if defined app winget install "!app!" --accept-package-agreements --accept-source-agreements
goto UPD_B
:UPD_UNINSTALL
set "app="
set /p "app=  App name or ID to uninstall: "
if defined app winget uninstall "!app!"
goto UPD_B
:UPD_B
echo.
pause
goto UPDATES

:: helper: run a command only if the tool exists
:RUNIF
where %~1 >nul 2>&1
if errorlevel 1 (
    echo [skipped] %~1 is not installed.
) else (
    call %~2
)
exit /b

:: ============================================================
:UPDATEALL
cls
call :HEADER
echo %A%  --- UPDATING EVERYTHING ---%R%
echo   This can install or upgrade software and start Windows Update.
set "uconfirm="
set /p "uconfirm=Continue with all update steps? (Y/N): "
if /i not "!uconfirm!"=="Y" goto MAIN
call :LOG "Update everything started"
echo.
echo %Y%[1/7]%R% winget
call :LOG "Update everything step 1/7 > winget"
call :RUNIF winget "winget upgrade --all --silent --accept-package-agreements --accept-source-agreements"
echo.
echo %Y%[2/7]%R% Chocolatey
call :LOG "Update everything step 2/7 > Chocolatey"
call :RUNIF choco "choco upgrade all -y"
echo.
echo %Y%[3/7]%R% Scoop
call :LOG "Update everything step 3/7 > Scoop"
call :RUNIF scoop "scoop update *"
echo.
echo %Y%[4/7]%R% npm global packages
call :LOG "Update everything step 4/7 > npm global packages"
call :RUNIF npm "npm update -g"
echo.
echo %Y%[5/7]%R% pip
call :LOG "Update everything step 5/7 > pip"
call :RUNIF python "python -m pip install --upgrade pip"
echo.
echo %Y%[6/7]%R% Microsoft Defender definitions
call :LOG "Update everything step 6/7 > Microsoft Defender definitions"
if exist "%ProgramFiles%\Windows Defender\MpCmdRun.exe" "%ProgramFiles%\Windows Defender\MpCmdRun.exe" -SignatureUpdate
echo.
echo %Y%[7/7]%R% Windows Update
call :LOG "Update everything step 7/7 > Windows Update"
usoclient StartScan
usoclient StartDownload
usoclient StartInstall
echo   Windows Update commands sent. Open Windows Update in Settings to see progress.
call :LOG "Update everything finished"
echo.
echo %G%All done.%R% Log: %LOGFILE%
echo.
pause
goto MAIN

:: ============================================================
:REPAIR
cls
call :HEADER
echo %A%  --- SYSTEM REPAIR (admin required) ---%R%
call :REQADMIN || goto MAIN
echo   %Y%[1]%R% SFC: scan and repair system files
echo   %Y%[2]%R% DISM: check image health
echo   %Y%[3]%R% DISM: scan image health
echo   %Y%[4]%R% DISM: restore image health
echo   %Y%[5]%R% CHKDSK: scan C: drive (read-only)
echo   %Y%[6]%R% CHKDSK: fix C: on next restart
echo   %Y%[7]%R% Re-register all Store apps
echo   %Y%[8]%R% Rebuild icon cache
echo   %Y%[9]%R% Reset Windows Update components
echo   %Y%[10]%R% Create a system restore point
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "System Repair > SFC: scan and repair system files"
if "!c!"=="1" (
    sfc /scannow & goto REP_B
)
if "!c!"=="2" call :LOG "System Repair > DISM: check image health"
if "!c!"=="2" (
    DISM /Online /Cleanup-Image /CheckHealth & goto REP_B
)
if "!c!"=="3" call :LOG "System Repair > DISM: scan image health"
if "!c!"=="3" (
    DISM /Online /Cleanup-Image /ScanHealth & goto REP_B
)
if "!c!"=="4" call :LOG "System Repair > DISM: restore image health"
if "!c!"=="4" (
    DISM /Online /Cleanup-Image /RestoreHealth & goto REP_B
)
if "!c!"=="5" call :LOG "System Repair > CHKDSK: scan C: drive (read-only)"
if "!c!"=="5" (
    chkdsk C: & goto REP_B
)
if "!c!"=="6" call :LOG "System Repair > CHKDSK: fix C: on next restart"
if "!c!"=="6" (
    chkdsk C: /f /r & goto REP_B
)
if "!c!"=="7" call :LOG "System Repair > Re-register all Store apps"
if "!c!"=="7" (
    powershell -NoProfile -Command "Get-AppxPackage -AllUsers | ForEach-Object {Add-AppxPackage -DisableDevelopmentMode -Register \"$($_.InstallLocation)\AppXManifest.xml\" -ErrorAction SilentlyContinue}" & goto REP_B
)
if "!c!"=="8" call :LOG "System Repair > Rebuild icon cache"
if "!c!"=="8"  goto REP_ICON
if "!c!"=="9" call :LOG "System Repair > Reset Windows Update components"
if "!c!"=="9"  goto REP_WU
if "!c!"=="10" call :LOG "System Repair > Create a system restore point"
if "!c!"=="10" (
    powershell -NoProfile -Command "Enable-ComputerRestore -Drive 'C:\'; Checkpoint-Computer -Description 'E4GO restore point' -RestorePointType MODIFY_SETTINGS" & goto REP_B
)
if "!c!"=="0"  goto MAIN
goto REPAIR
:REP_ICON
taskkill /f /im explorer.exe >nul 2>&1
del /a /q "%localappdata%\IconCache.db" >nul 2>&1
del /a /f /q "%localappdata%\Microsoft\Windows\Explorer\iconcache*" >nul 2>&1
start explorer.exe
echo Icon cache rebuilt.
goto REP_B
:REP_WU
call :REQADMIN || goto REP_B
echo This resets Windows Update download and catalog caches.
set "wuyan="
set /p "wuyan=Continue? (Y/N): "
if /i not "!wuyan!"=="Y" (echo Cancelled. & goto REP_B)
net stop wuauserv >nul 2>&1
net stop bits >nul 2>&1
net stop cryptsvc >nul 2>&1
rd /s /q "%windir%\SoftwareDistribution" >nul 2>&1
rd /s /q "%windir%\System32\catroot2" >nul 2>&1
net start cryptsvc >nul 2>&1
net start bits >nul 2>&1
net start wuauserv >nul 2>&1
echo Windows Update components reset.
goto REP_B
:REP_B
echo.
pause
goto REPAIR

:: ============================================================
:CLEANUP
cls
call :HEADER
echo %A%  --- CLEANUP ^& OPTIMIZATION ---%R%
echo   %Y%[1]%R% Delete user temp files
echo   %Y%[2]%R% Delete Windows temp files (admin)
echo   %Y%[3]%R% Empty Recycle Bin
echo   %Y%[4]%R% Clean superseded Windows components (admin)
echo   %Y%[5]%R% Open Disk Cleanup
echo   %Y%[6]%R% Open Storage Settings
echo   %Y%[7]%R% Clear DNS cache
echo   %Y%[8]%R% Show startup programs
echo   %Y%[9]%R% Quick cleanup (user temp, Recycle Bin, DNS)
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Cleanup And Optimization > Delete user temp files"
if "!c!"=="1" (
    call :CLEAN_USERTEMP & goto CLN_B
)
if "!c!"=="2" call :LOG "Cleanup And Optimization > Delete Windows temp files (admin)"
if "!c!"=="2" (
    call :CLEAN_WINTEMP & goto CLN_B
)
if "!c!"=="3" call :LOG "Cleanup And Optimization > Empty Recycle Bin"
if "!c!"=="3" (
    call :EMPTY_BIN & goto CLN_B
)
if "!c!"=="4" call :LOG "Cleanup And Optimization > Clean superseded Windows components (admin)"
if "!c!"=="4" (
    call :CLEAN_WU & goto CLN_B
)
if "!c!"=="5" call :LOG "Cleanup And Optimization > Open Disk Cleanup"
if "!c!"=="5" (
    start cleanmgr & goto CLEANUP
)
if "!c!"=="6" call :LOG "Cleanup And Optimization > Open Storage Settings"
if "!c!"=="6" (
    start ms-settings:storagesense & goto CLEANUP
)
if "!c!"=="7" call :LOG "Cleanup And Optimization > Clear DNS cache"
if "!c!"=="7" (
    ipconfig /flushdns & goto CLN_B
)
if "!c!"=="8" call :LOG "Cleanup And Optimization > Show startup programs"
if "!c!"=="8" (
    powershell -NoProfile -Command "Get-CimInstance Win32_StartupCommand | Select Name,Command,Location | Format-Table -AutoSize" & goto CLN_B
)
if "!c!"=="9" call :LOG "Cleanup And Optimization > Run ALL safe cleanups (1, 3, 7)"
if "!c!"=="9" (
    call :CLEAN_USERTEMP & call :EMPTY_BIN & ipconfig /flushdns & goto CLN_B
)
if "!c!"=="0" goto MAIN
goto CLEANUP
:CLEAN_USERTEMP
echo This permanently deletes files in your user TEMP folder.
set "cyn="
set /p "cyn=Continue? (Y/N): "
if /i not "!cyn!"=="Y" (echo Cancelled. & exit /b 0)
del /q /f /s "%TEMP%\*" >nul 2>&1
for /d %%i in ("%TEMP%\*") do rd /s /q "%%i" >nul 2>&1
echo User temp files deleted.
exit /b
:EMPTY_BIN
set "cyn="
set /p "cyn=Empty the Recycle Bin permanently? (Y/N): "
if /i not "!cyn!"=="Y" (echo Cancelled. & exit /b 0)
powershell -NoProfile -Command "Clear-RecycleBin -Force -ErrorAction SilentlyContinue"
echo Recycle Bin cleanup command completed.
exit /b

:CLEAN_WU
call :REQADMIN || exit /b 1
echo This runs Windows component cleanup and may take several minutes.
set "cyn="
set /p "cyn=Continue? (Y/N): "
if /i not "!cyn!"=="Y" (echo Cancelled. & exit /b 0)
DISM /Online /Cleanup-Image /StartComponentCleanup
exit /b

:CLEAN_WINTEMP
call :REQADMIN || exit /b 1
echo This permanently deletes files in the Windows TEMP folder.
set "cyn="
set /p "cyn=Continue? (Y/N): "
if /i not "!cyn!"=="Y" (echo Cancelled. & exit /b 0)
del /q /f /s "%windir%\Temp\*" >nul 2>&1
for /d %%i in ("%windir%\Temp\*") do rd /s /q "%%i" >nul 2>&1
echo Windows temp files deleted.
exit /b
:CLN_B
echo.
pause
goto CLEANUP

:: ============================================================
:PROCS
cls
call :HEADER
echo %A%  --- PROCESSES ^& SERVICES ---%R%
echo   %Y%[1]%R% List running processes
echo   %Y%[2]%R% Find a process by name
echo   %Y%[3]%R% Kill a process by name
echo   %Y%[4]%R% Kill a process by PID
echo   %Y%[5]%R% Top 10 processes by memory
echo   %Y%[6]%R% List running services
echo   %Y%[7]%R% Start a service
echo   %Y%[8]%R% Stop a service
echo   %Y%[9]%R% Restart a service
echo   %Y%[10]%R% Open Task Manager
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Processes And Services > List running processes"
if "!c!"=="1" (
    tasklist | more & goto PRC_B
)
if "!c!"=="2" call :LOG "Processes And Services > Find a process by name"
if "!c!"=="2"  goto PRC_FIND
if "!c!"=="3" call :LOG "Processes And Services > Kill a process by name"
if "!c!"=="3"  goto PRC_KILLN
if "!c!"=="4" call :LOG "Processes And Services > Kill a process by PID"
if "!c!"=="4"  goto PRC_KILLP
if "!c!"=="5" call :LOG "Processes And Services > Top 10 processes by memory"
if "!c!"=="5" (
    powershell -NoProfile -Command "Get-Process | Sort WorkingSet -Descending | Select -First 10 Name,Id,@{n='MemMB';e={[math]::Round($_.WorkingSet/1MB)}} | Format-Table -AutoSize" & goto PRC_B
)
if "!c!"=="6" call :LOG "Processes And Services > List running services"
if "!c!"=="6" (
    net start | more & goto PRC_B
)
if "!c!"=="7" call :LOG "Processes And Services > Start a service"
if "!c!"=="7"  goto SVC_START
if "!c!"=="8" call :LOG "Processes And Services > Stop a service"
if "!c!"=="8"  goto SVC_STOP
if "!c!"=="9" call :LOG "Processes And Services > Restart a service"
if "!c!"=="9"  goto SVC_RESTART
if "!c!"=="10" call :LOG "Processes And Services > Open Task Manager"
if "!c!"=="10" (
    start taskmgr & goto PROCS
)
if "!c!"=="0"  goto MAIN
goto PROCS
:PRC_FIND
set "p="
set /p "p=  Process name (e.g. chrome): "
if defined p tasklist | findstr /i "!p!"
goto PRC_B
:PRC_KILLN
set "p="
set /p "p=  Process image name (e.g. notepad.exe): "
if defined p taskkill /f /im "!p!"
goto PRC_B
:PRC_KILLP
set "p="
set /p "p=  PID: "
if not defined p goto PRC_B
set "pbad="
for /f "delims=0123456789" %%x in ("!p!") do set "pbad=1"
if defined pbad (echo   Invalid PID. Use digits only. & goto PRC_B)
if not "!p:~10!"=="" (echo   PID is too long. & goto PRC_B)
taskkill /f /pid !p!
goto PRC_B
:SVC_START
set "s="
set /p "s=  Service name: "
if defined s net start "!s!"
goto PRC_B
:SVC_STOP
set "s="
set /p "s=  Service name: "
if defined s net stop "!s!"
goto PRC_B
:SVC_RESTART
set "s="
set /p "s=  Service name: "
if defined s (net stop "!s!" & net start "!s!")
goto PRC_B
:PRC_B
echo.
pause
goto PROCS

:: ============================================================
:DISK
cls
call :HEADER
echo %A%  --- DISK ^& STORAGE ---%R%
echo   %Y%[1]%R% Show drives and free space
echo   %Y%[2]%R% Physical disk health
echo   %Y%[3]%R% Optimize / TRIM drive C:
echo   %Y%[4]%R% Show largest folders in user profile
echo   %Y%[5]%R% Show folder size
echo   %Y%[6]%R% Open Disk Management
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Disk And Storage > Show drives and free space"
if "!c!"=="1" (
    powershell -NoProfile -Command "Get-Volume | Where DriveLetter | Select DriveLetter,FileSystemLabel,@{n='SizeGB';e={[math]::Round($_.Size/1GB,1)}},@{n='FreeGB';e={[math]::Round($_.SizeRemaining/1GB,1)}} | Format-Table -AutoSize" & goto DSK_B
)
if "!c!"=="2" call :LOG "Disk And Storage > Physical disk health"
if "!c!"=="2" (
    powershell -NoProfile -Command "Get-PhysicalDisk | Select FriendlyName,MediaType,HealthStatus,OperationalStatus,@{n='SizeGB';e={[math]::Round($_.Size/1GB)}} | Format-Table -AutoSize" & goto DSK_B
)
if "!c!"=="3" call :LOG "Disk And Storage > Optimize / TRIM drive C:"
if "!c!"=="3" (
    defrag C: /O /U /V & goto DSK_B
)
if "!c!"=="4" call :LOG "Disk And Storage > Show largest folders in user profile"
if "!c!"=="4" (
    powershell -NoProfile -Command "Get-ChildItem $env:USERPROFILE -Directory | ForEach-Object {$s=(Get-ChildItem $_.FullName -Recurse -File -ErrorAction SilentlyContinue | Measure Length -Sum).Sum; [pscustomobject]@{Folder=$_.Name;SizeGB=[math]::Round($s/1GB,2)}} | Sort SizeGB -Descending | Format-Table -AutoSize" & goto DSK_B
)
if "!c!"=="5" call :LOG "Disk And Storage > Show folder size"
if "!c!"=="5" goto DSK_SIZE
if "!c!"=="6" call :LOG "Disk And Storage > Open Disk Management"
if "!c!"=="6" (
    start diskmgmt.msc & goto DISK
)
if "!c!"=="0" goto MAIN
goto DISK
:DSK_SIZE
set "f="
set /p "f=  Folder path: "
if not defined f goto DSK_B
call :UNQ f
set "fq=!f:'=''!"
powershell -NoProfile -Command "$s=(Get-ChildItem -LiteralPath '!fq!' -Recurse -File -ErrorAction SilentlyContinue | Measure Length -Sum).Sum; '{0:N2} GB' -f ($s/1GB)"
goto DSK_B
:DSK_B
echo.
pause
goto DISK

:: ============================================================
:SECURITY
cls
call :HEADER
echo %A%  --- SECURITY ^& DEFENDER ---%R%
echo   %Y%[1]%R% Update Defender definitions
echo   %Y%[2]%R% Quick scan
echo   %Y%[3]%R% Full scan
echo   %Y%[4]%R% Defender status
echo   %Y%[5]%R% Firewall status
echo   %Y%[6]%R% List local user accounts
echo   %Y%[7]%R% Show logged-in users
echo   %Y%[8]%R% Open Windows Security
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Security And Defender > Update Defender definitions"
if "!c!"=="1" (
    powershell -NoProfile -Command "Update-MpSignature" & goto SEC_B
)
if "!c!"=="2" call :LOG "Security And Defender > Quick scan"
if "!c!"=="2" (
    powershell -NoProfile -Command "Start-MpScan -ScanType QuickScan" & goto SEC_B
)
if "!c!"=="3" call :LOG "Security And Defender > Full scan"
if "!c!"=="3" (
    powershell -NoProfile -Command "Start-MpScan -ScanType FullScan" & goto SEC_B
)
if "!c!"=="4" call :LOG "Security And Defender > Defender status"
if "!c!"=="4" (
    powershell -NoProfile -Command "Get-MpComputerStatus | Select AntivirusEnabled,RealTimeProtectionEnabled,AntivirusSignatureLastUpdated,QuickScanEndTime | Format-List" & goto SEC_B
)
if "!c!"=="5" call :LOG "Security And Defender > Firewall status"
if "!c!"=="5" (
    netsh advfirewall show allprofiles state & goto SEC_B
)
if "!c!"=="6" call :LOG "Security And Defender > List local user accounts"
if "!c!"=="6" (
    net user & goto SEC_B
)
if "!c!"=="7" call :LOG "Security And Defender > Show logged-in users"
if "!c!"=="7" (
    powershell -NoProfile -Command "Get-CimInstance Win32_LogonSession | Where-Object {$_.LogonType -in 2,10,11} | ForEach-Object {$u=Get-CimAssociatedInstance -InputObject $_ -Association Win32_LoggedOnUser; [pscustomobject]@{User=($u.Domain+'\'+$u.Name);LogonType=$_.LogonType;Started=$_.StartTime}} | Format-Table -AutoSize" & goto SEC_B
)
if "!c!"=="8" call :LOG "Security And Defender > Open Windows Security"
if "!c!"=="8" (
    start windowsdefender: & goto SECURITY
)
if "!c!"=="0" goto MAIN
goto SECURITY
:SEC_B
echo.
pause
goto SECURITY

:: ============================================================
:FILES
cls
call :HEADER
echo %A%  --- FILES ^& FOLDERS ---%R%
echo   %Y%[1]%R% List files in a folder
echo   %Y%[2]%R% Folder tree
echo   %Y%[3]%R% Search for a file by name
echo   %Y%[4]%R% Search text inside files
echo   %Y%[5]%R% Show file contents
echo   %Y%[6]%R% Compare two files
echo   %Y%[7]%R% Copy folder (robocopy)
echo   %Y%[8]%R% Show hidden files in a folder
echo   %Y%[9]%R% Open a folder in Explorer
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Files And Folders > List files in a folder"
if "!c!"=="1" goto F_LIST
if "!c!"=="2" call :LOG "Files And Folders > Folder tree"
if "!c!"=="2" goto F_TREE
if "!c!"=="3" call :LOG "Files And Folders > Search for a file by name"
if "!c!"=="3" goto F_FIND
if "!c!"=="4" call :LOG "Files And Folders > Search text inside files"
if "!c!"=="4" goto F_GREP
if "!c!"=="5" call :LOG "Files And Folders > Show file contents"
if "!c!"=="5" goto F_TYPE
if "!c!"=="6" call :LOG "Files And Folders > Compare two files"
if "!c!"=="6" goto F_FC
if "!c!"=="7" call :LOG "Files And Folders > Copy folder (robocopy)"
if "!c!"=="7" goto F_COPY
if "!c!"=="8" call :LOG "Files And Folders > Show hidden files in a folder"
if "!c!"=="8" goto F_HIDDEN
if "!c!"=="9" call :LOG "Files And Folders > Open a folder in Explorer"
if "!c!"=="9" goto F_OPEN
if "!c!"=="0" goto MAIN
goto FILES
:F_LIST
set "f="
set /p "f=  Folder path: "
call :UNQ f
if defined f dir "!f!"
goto F_B
:F_TREE
set "f="
set /p "f=  Folder path: "
call :UNQ f
if defined f tree "!f!" /f | more
goto F_B
:F_FIND
set "f="
set "n="
set /p "f=  Start folder (e.g. C:\): "
set /p "n=  File name or pattern (e.g. *.pdf): "
call :UNQ f
if defined f if defined n dir "!f!\!n!" /s /b
goto F_B
:F_GREP
set "f="
set "t="
set /p "f=  Folder path: "
set /p "t=  Text to find: "
call :UNQ f
if defined f if defined t findstr /s /i /n /c:"!t!" "!f!\*.*"
goto F_B
:F_TYPE
set "f="
set /p "f=  File path: "
call :UNQ f
if defined f type "!f!" | more
goto F_B
:F_FC
set "f1="
set "f2="
set /p "f1=  First file: "
set /p "f2=  Second file: "
call :UNQ f1
call :UNQ f2
if defined f1 if defined f2 fc "!f1!" "!f2!"
goto F_B
:F_COPY
set "src="
set "dst="
set /p "src=  Source folder: "
set /p "dst=  Destination folder: "
call :UNQ src
call :UNQ dst
if defined src if defined dst robocopy "!src!" "!dst!" /E /R:1 /W:1
goto F_B
:F_HIDDEN
set "f="
set /p "f=  Folder path: "
call :UNQ f
if defined f dir "!f!" /a:h
goto F_B
:F_OPEN
set "f="
set /p "f=  Folder path: "
call :UNQ f
if defined f start "" explorer "!f!"
goto FILES
:F_B
echo.
pause
goto FILES

:: ============================================================
:LAUNCH
cls
call :HEADER
echo %A%  --- QUICK LAUNCH ---%R%
echo   %Y%[1]%R%  Task Manager          %Y%[8]%R%  Registry Editor
echo   %Y%[2]%R%  Control Panel         %Y%[9]%R%  Programs and Features
echo   %Y%[3]%R%  Device Manager        %Y%[10]%R% Network Connections
echo   %Y%[4]%R%  Disk Management       %Y%[11]%R% System Properties
echo   %Y%[5]%R%  Services              %Y%[12]%R% Event Viewer
echo   %Y%[6]%R%  System Configuration  %Y%[13]%R% Resource Monitor
echo   %Y%[7]%R%  Windows Settings      %Y%[14]%R% Windows Terminal
echo   %Y%[0]%R%  Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" call :LOG "Quick Launch > Task Manager"
if "!c!"=="1"  start taskmgr
if "!c!"=="2" call :LOG "Quick Launch > Control Panel"
if "!c!"=="2"  start control
if "!c!"=="3" call :LOG "Quick Launch > Device Manager"
if "!c!"=="3"  start devmgmt.msc
if "!c!"=="4" call :LOG "Quick Launch > Disk Management"
if "!c!"=="4"  start diskmgmt.msc
if "!c!"=="5" call :LOG "Quick Launch > Services"
if "!c!"=="5"  start services.msc
if "!c!"=="6" call :LOG "Quick Launch > System Configuration"
if "!c!"=="6"  start msconfig
if "!c!"=="7" call :LOG "Quick Launch > Windows Settings"
if "!c!"=="7"  start ms-settings:
if "!c!"=="8" call :LOG "Quick Launch > Registry Editor"
if "!c!"=="8"  start regedit
if "!c!"=="9" call :LOG "Quick Launch > Programs and Features"
if "!c!"=="9"  start appwiz.cpl
if "!c!"=="10" call :LOG "Quick Launch > Network Connections"
if "!c!"=="10" start ncpa.cpl
if "!c!"=="11" call :LOG "Quick Launch > System Properties"
if "!c!"=="11" start sysdm.cpl
if "!c!"=="12" call :LOG "Quick Launch > Event Viewer"
if "!c!"=="12" start eventvwr.msc
if "!c!"=="13" call :LOG "Quick Launch > Resource Monitor"
if "!c!"=="13" start resmon
if "!c!"=="14" call :LOG "Quick Launch > Windows Terminal"
if "!c!"=="14" start wt
if "!c!"=="0"  goto MAIN
goto LAUNCH

:: ============================================================
:POWER
cls
call :HEADER
echo %A%  --- POWER ^& SHUTDOWN ---%R%
echo   %Y%[1]%R% Shut down now
echo   %Y%[2]%R% Restart now
echo   %Y%[3]%R% Shut down in X minutes
echo   %Y%[4]%R% Cancel scheduled shutdown
echo   %Y%[5]%R% Log off
echo   %Y%[6]%R% Sleep
echo   %Y%[7]%R% Restart into Advanced Startup / BIOS menu
echo   %Y%[8]%R% Show power plans
echo   %Y%[9]%R% Set High Performance plan
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" (
    set "pyn="
    set /p "pyn=Shut down this PC now? Save your work first. (Y/N): "
    if /i "!pyn!"=="Y" (call :LOG "Power And Shutdown > Shut down confirmed" & shutdown /s /t 0) else echo   Cancelled.
    goto PWR_B
)
if "!c!"=="2" (
    set "pyn="
    set /p "pyn=Restart this PC now? Save your work first. (Y/N): "
    if /i "!pyn!"=="Y" (call :LOG "Power And Shutdown > Restart confirmed" & shutdown /r /t 0) else echo   Cancelled.
    goto PWR_B
)
if "!c!"=="3" call :LOG "Power And Shutdown > Shut down in X minutes"
if "!c!"=="3" goto PWR_TIMER
if "!c!"=="4" call :LOG "Power And Shutdown > Cancel scheduled shutdown"
if "!c!"=="4" (
    shutdown /a & goto PWR_B
)
if "!c!"=="5" call :LOG "Power And Shutdown > Log off"
if "!c!"=="5" shutdown /l
if "!c!"=="6" call :LOG "Power And Shutdown > Sleep"
if "!c!"=="6" rundll32.exe powrprof.dll,SetSuspendState 0,1,0
if "!c!"=="7" (
    set "pyn="
    set /p "pyn=Restart into Advanced Startup now? Save your work first. (Y/N): "
    if /i "!pyn!"=="Y" (call :LOG "Power And Shutdown > Advanced Startup confirmed" & shutdown /r /o /t 0) else echo   Cancelled.
    goto PWR_B
)
if "!c!"=="8" call :LOG "Power And Shutdown > Show power plans"
if "!c!"=="8" (
    powercfg /list & goto PWR_B
)
if "!c!"=="9" call :LOG "Power And Shutdown > Set High Performance plan"
if "!c!"=="9" powercfg /setactive SCHEME_MIN && (echo High Performance plan set.) || (echo This PC has no High Performance plan. Use option 8 to see the plans you can use.)
if "!c!"=="9" goto PWR_B
if "!c!"=="0" goto MAIN
goto POWER
:PWR_TIMER
set "m="
set /p "m=  Minutes until shutdown: "
if not defined m goto POWER
set "mbad="
for /f "delims=0123456789" %%x in ("!m!") do set "mbad=1"
if defined mbad goto PWR_TBAD
for /f "tokens=* delims=0" %%x in ("!m!") do set "m=%%x"
if not defined m goto PWR_TBAD
if not "!m:~4!"=="" goto PWR_TBAD
set /a secs=!m!*60
if %secs% LSS 60 goto PWR_TBAD
shutdown /s /t %secs%
echo   Shutdown scheduled in !m! minute(s). Use option 4 to cancel it.
goto PWR_B
:PWR_TBAD
echo   %E%Enter a whole number of minutes from 1 to 9999.%R%
goto PWR_B
:PWR_B
echo.
pause
goto POWER

:: ============================================================
:: GAME CRASH FIX  (ported from Game Crash Fix Toolkit)
:: All labels here start with GF_ so they never clash.
:: ============================================================
:GAMEFIX
cls
call :HEADER
echo %A%  --- GAME CRASH FIX ---%R%
echo   %Y%[1]%R%  Open the correct GPU driver download page
echo   %Y%[2]%R%  Install or repair Visual C++ + DirectX  %D%needs winget%R%
echo   %Y%[3]%R%  Windows Memory Diagnostic  %D%restarts PC%R%
echo   %Y%[4]%R%  Clear shader caches
echo   %Y%[5]%R%  Show recent game and app crashes
echo   %Y%[6]%R%  Check CPU temperature  %D%if supported%R%
echo   %Y%[7]%R%  Verify Steam game files  %D%needs Steam AppID%R%
echo   %Y%[8]%R%  Open DDU download  %D%clean GPU driver removal%R%
echo   %Y%[9]%R%  Show overlay and background apps
echo   %Y%[A]%R%  Run diagnostic checks  %D%GPU info, disk space, crashes%R%
echo   %Y%[0]%R%  Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" (
    call :LOG "Game Fix > GPU driver download page" & goto GF_GPUDRIVER
)
if "!c!"=="2" (
    call :LOG "Game Fix > Install or repair VC++ and DirectX" & goto GF_REDIST
)
if "!c!"=="3" (
    call :LOG "Game Fix > Windows Memory Diagnostic" & goto GF_MEMTEST
)
if "!c!"=="4" (
    call :LOG "Game Fix > Clear shader caches" & goto GF_CLEAN
)
if "!c!"=="5" (
    call :LOG "Game Fix > Recent crashes" & goto GF_EVENTS
)
if "!c!"=="6" (
    call :LOG "Game Fix > CPU temperature" & goto GF_TEMPS
)
if "!c!"=="7" (
    call :LOG "Game Fix > Verify Steam game files" & goto GF_STEAM
)
if "!c!"=="8" (
    call :LOG "Game Fix > DDU download" & goto GF_DDU
)
if "!c!"=="9" (
    call :LOG "Game Fix > Overlay and background apps" & goto GF_OVERLAYS
)
if /i "!c!"=="A" (
    call :LOG "Game Fix > Diagnostic checks" & goto GF_AUTO
)
if "!c!"=="0" goto MAIN
goto GAMEFIX

:GF_B
echo.
pause
goto GAMEFIX

:: GF_REPORTPATH: sets GFREPORT to the Desktop report file (works with OneDrive Desktop)
:GF_REPORTPATH
call :GETDESK
for /f "usebackq delims=" %%d in (`powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"`) do set "GFSTAMP=%%d"
if not defined GFSTAMP set "GFSTAMP=%RANDOM%"
set "GFREPORT=%DESK%\GameFix_Report-!GFSTAMP!.txt"
exit /b

:: ------------------------------------------------------------
:GF_GPUDRIVER
cls
echo === OPENING GPU DRIVER PAGE ===
echo.
powershell -NoProfile -Command "(Get-CimInstance Win32_VideoController).Name" > "%TEMP%\glowup_gpu.txt"
type "%TEMP%\glowup_gpu.txt"
echo.
set "OPENED=0"
findstr /i "nvidia geforce rtx gtx" "%TEMP%\glowup_gpu.txt" >nul && (
    echo Found NVIDIA GPU. Opening NVIDIA driver page...
    start "" "https://www.nvidia.com/Download/index.aspx"
    set "OPENED=1"
)
findstr /i "amd radeon" "%TEMP%\glowup_gpu.txt" >nul && (
    echo Found AMD GPU. Opening AMD driver page...
    start "" "https://www.amd.com/en/support/download/drivers.html"
    set "OPENED=1"
)
findstr /i "intel uhd iris arc" "%TEMP%\glowup_gpu.txt" >nul && (
    echo Found Intel GPU. Opening Intel driver page...
    start "" "https://www.intel.com/content/www/us/en/support/detect.html"
    set "OPENED=1"
)
if "%OPENED%"=="0" echo Could not detect GPU vendor. Check Device Manager manually.
del "%TEMP%\glowup_gpu.txt" >nul 2>&1
echo.
echo Laptop with 2 GPUs? Update BOTH (Intel/AMD integrated + dedicated).
echo Also get the CHIPSET driver from your motherboard or laptop maker.
goto GF_B

:: ------------------------------------------------------------
:GF_REDIST
cls
echo === INSTALL / REPAIR VISUAL C++ AND DIRECTX ===
echo.
where winget >nul 2>&1
if errorlevel 1 goto GF_REDIST_NOWINGET
echo This will install or repair the Visual C++ and DirectX packages below.
set "rdy="
set /p "rdy=Continue? (Y/N): "
if /i not "!rdy!"=="Y" (echo Cancelled. & goto GF_B)
echo Installing Visual C++ 2015-2022 (x64)...
winget install --id Microsoft.VCRedist.2015+.x64 -e --accept-source-agreements --accept-package-agreements
echo.
echo Installing Visual C++ 2015-2022 (x86)...
winget install --id Microsoft.VCRedist.2015+.x86 -e --accept-source-agreements --accept-package-agreements
echo.
echo Installing DirectX End-User Runtime...
winget install --id Microsoft.DirectX -e --accept-source-agreements --accept-package-agreements
echo.
echo Done. If it says "already installed", that is fine.
goto GF_B
:GF_REDIST_NOWINGET
echo [X] winget not found. Install "App Installer" from the Microsoft Store,
echo     or download manually:
echo     https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist
start "" "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"
goto GF_B

:: ------------------------------------------------------------
:GF_MEMTEST
cls
echo === WINDOWS MEMORY DIAGNOSTIC ===
echo.
echo This will RESTART your PC and test the RAM. Save your work first.
set "yn="
set /p "yn=Continue? (Y/N): "
if /i "!yn!"=="Y" start "" mdsched.exe
if /i not "!yn!"=="Y" echo Cancelled.
goto GF_B

:: ------------------------------------------------------------
:GF_CLEAN
cls
echo === CLEARING SHADER CACHES ===
echo.
echo This removes local DirectX, NVIDIA and AMD shader cache folders.
echo Games may take longer on the next launch while caches rebuild.
set "shyn="
set /p "shyn=Continue? (Y/N): "
if /i not "!shyn!"=="Y" (echo Cancelled. & goto GF_B)
call :CLEAN_SHADERS
echo.
echo Done. The first game launch may be a bit slower while shaders rebuild.
goto GF_B
:CLEAN_SHADERS
echo Cleaning DirectX shader cache...
if exist "%LOCALAPPDATA%\D3DSCache" rd /s /q "%LOCALAPPDATA%\D3DSCache" >nul 2>&1
echo Cleaning NVIDIA shader cache...
if exist "%LOCALAPPDATA%\NVIDIA\DXCache" rd /s /q "%LOCALAPPDATA%\NVIDIA\DXCache" >nul 2>&1
if exist "%LOCALAPPDATA%\NVIDIA\GLCache" rd /s /q "%LOCALAPPDATA%\NVIDIA\GLCache" >nul 2>&1
echo Cleaning AMD shader cache...
if exist "%LOCALAPPDATA%\AMD\DxCache" rd /s /q "%LOCALAPPDATA%\AMD\DxCache" >nul 2>&1
exit /b

:: ------------------------------------------------------------
:GF_EVENTS
cls
echo === RECENT APPLICATION CRASHES (last 15) ===
echo.
powershell -NoProfile -Command "Get-WinEvent -FilterHashtable @{LogName='Application';ProviderName='Application Error'} -MaxEvents 15 -ErrorAction SilentlyContinue | ForEach-Object { $_.TimeCreated.ToString('yyyy-MM-dd HH:mm') + '  ' + ($_.Message -split \"`n\")[0] + '  ' + ($_.Message -split \"`n\")[1] }"
echo.
echo === GPU DRIVER RESETS (TDR - Display events) ===
powershell -NoProfile -Command "Get-WinEvent -FilterHashtable @{LogName='System';ProviderName='Display'} -MaxEvents 5 -ErrorAction SilentlyContinue | ForEach-Object { $_.TimeCreated.ToString('yyyy-MM-dd HH:mm') + '  ' + $_.Message }"
echo.
echo Tips:
echo   - Faulting module nvlddmkm.dll / atikmdag.sys / igdkmd64.dll = GPU driver problem
echo   - Faulting module ntdll.dll / KERNELBASE.dll = corrupt files or RAM/overclock
echo   - Opening full Event Viewer...
start "" eventvwr.msc
goto GF_B

:: ------------------------------------------------------------
:GF_TEMPS
cls
echo === CPU TEMPERATURE (ACPI sensor, not available on all PCs) ===
echo.
powershell -NoProfile -Command "try { Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction Stop | ForEach-Object { $c=[math]::Round(($_.CurrentTemperature/10)-273.15,1); $_.InstanceName + ' : ' + $c + ' C' } } catch { 'No temperature sensor exposed by Windows on this PC.' }"
echo.
echo For accurate readings (CPU + GPU), use HWMonitor or MSI Afterburner while gaming.
echo   CPU above ~90 C or GPU above ~85 C under load = overheating risk.
echo.
set "yn="
set /p "yn=Open the HWMonitor download page? (Y/N): "
if /i "!yn!"=="Y" start "" "https://www.cpuid.com/softwares/hwmonitor.html"
goto GF_B

:: ------------------------------------------------------------
:GF_STEAM
cls
echo === VERIFY STEAM GAME FILES ===
echo.
echo Find the AppID in the game's Steam store page URL:
echo   store.steampowered.com/app/XXXXXXX/
echo.
set "appid="
set /p "appid=Enter Steam AppID (or press Enter to cancel): "
if not defined appid goto GAMEFIX
set "abad="
for /f "delims=0123456789" %%x in ("!appid!") do set "abad=1"
if defined abad goto GF_STEAM_BAD
start "" "steam://validate/!appid!"
echo.
echo Steam should now be verifying the game files.
echo For Epic Games: Library - three dots - Manage - Verify.
goto GF_B
:GF_STEAM_BAD
echo   That is not a number. The AppID is digits only, like 730.
goto GF_B

:: ------------------------------------------------------------
:GF_DDU
cls
echo === DDU (Display Driver Uninstaller) ===
echo.
echo Clean driver install steps:
echo   1. Download the new GPU driver first (option 1).
echo   2. Download DDU and extract it.
echo   3. Boot into Safe Mode.
echo   4. Run DDU - Clean and restart.
echo   5. Install the new driver.
echo.
echo DDU must run in Safe Mode, so it cannot be fully automated here.
start "" "https://www.guru3d.com/files-details/display-driver-uninstaller-download.html"
echo.
echo WARNING: Safe Mode is a persistent boot setting. If it is not removed,
echo Windows may keep starting in Safe Mode.
echo Recovery command (run in an elevated Command Prompt):
echo   bcdedit /deletevalue {current} safeboot
echo.
set "yn="
set /p "yn=Type SAFE MODE to schedule this change, or press Enter to cancel: "
if /i not "!yn!"=="SAFE MODE" goto GF_B
call :REQADMIN || goto GF_B
bcdedit /set {current} safeboot minimal
if errorlevel 1 (
    echo Could not configure Safe Mode. No restart was scheduled.
    goto GF_B
)
echo Safe Mode is configured. Save your work; restart in 10 seconds.
pause
shutdown /r /t 10 /c "Restarting into Safe Mode for DDU"
goto GF_B

:: ------------------------------------------------------------
:GF_OVERLAYS
cls
echo === PROGRAMS THAT OFTEN CONFLICT WITH GAMES ===
echo.
set "FOUND=0"
for %%p in (Discord.exe GeForceExperience.exe NVIDIA*Overlay*.exe RTSS.exe MSIAfterburner.exe Steam.exe EpicGamesLauncher.exe OneDrive.exe obs64.exe Overwolf.exe RadeonSoftware.exe) do (
    tasklist /fi "imagename eq %%p" 2>nul | find /i ".exe" >nul && (
        echo   RUNNING: %%p
        set "FOUND=1"
    )
)
if "!FOUND!"=="0" echo   None of the common overlay apps were found running.
echo.
echo If a game crashes, temporarily close overlays from Discord, Steam,
echo GeForce Experience or MSI Afterburner. Keep antivirus enabled.
goto GF_B

:: ------------------------------------------------------------
:GF_AUTO
cls
echo === RUNNING DIAGNOSTIC CHECKS (NO SYSTEM CHANGES) ===
echo.
call :GF_SILENT_INFO
echo [OK] No cleanup or power-plan changes were made.
echo.
echo --- Disk space ---
powershell -NoProfile -Command "Get-PSDrive -PSProvider FileSystem | Where-Object {$_.Used -ne $null} | Select-Object Name,@{n='Free(GB)';e={[math]::Round($_.Free/1GB,1)}} | Format-Table -AutoSize"
echo --- Recent crashes ---
powershell -NoProfile -Command "Get-WinEvent -FilterHashtable @{LogName='Application';ProviderName='Application Error'} -MaxEvents 5 -ErrorAction SilentlyContinue | ForEach-Object { $_.TimeCreated.ToString('yyyy-MM-dd HH:mm') + '  ' + ($_.Message -split \"`n\")[0] + '  ' + ($_.Message -split \"`n\")[1] }"
echo.
echo Report saved to: %GFREPORT%
echo Tip: check the GPU driver date and compare it with the GPU maker's current recommended driver.
echo Next steps: option 1 here (GPU driver), option 2 here (VC++/DirectX),
echo then main menu 3 (Windows Update) and main menu 4 (SFC/DISM).
goto GF_B
:GF_SILENT_INFO
call :GF_REPORTPATH
call :GF_SILENT_BODY > "%GFREPORT%" 2>&1
type "%GFREPORT%"
echo [OK] System info collected
exit /b
:GF_SILENT_BODY
echo Game Fix Report - %date% %time%
powershell -NoProfile -Command "Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion,DriverDate | Format-List"
powershell -NoProfile -Command "Get-CimInstance Win32_OperatingSystem | Select-Object Caption,Version | Format-List"
exit /b


:: ============================================================
:: INTRUSION CHECK  (ported from PC Intrusion Check)
:: Read-only. It only looks at your system and writes a report.
:: All labels here start with ID_ so they never clash.
:: ============================================================
:INTRUSION
cls
call :HEADER
echo %A%  --- INTRUSION CHECK ---%R%
echo   %D%Read-only. It only looks at your system and writes a report.%R%
echo.
echo   %Y%[1]%R% Run the full check  %D%needs admin, takes 30-60 seconds%R%
echo   %Y%[2]%R% Open the last report
echo   %Y%[0]%R% Back
echo.
set "c="
set /p "c=  Select: "
if "!c!"=="1" (
    call :LOG "Intrusion Check > Run full check" & goto ID_RUN
)
if "!c!"=="2" (
    call :LOG "Intrusion Check > Open last report" & goto ID_OPEN
)
if "!c!"=="0" goto MAIN
goto INTRUSION

:ID_RUN
call :REQADMIN || goto ID_B
for /f "usebackq delims=" %%d in (`powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"`) do set "IDSTAMP=%%d"
if not defined IDSTAMP set "IDSTAMP=%RANDOM%"
set "IDREPORT=%USERPROFILE%\PC_Security_Report-!IDSTAMP!.txt"
echo   Scanning your PC. This takes about 30-60 seconds...
call :ID_REPORT > "%IDREPORT%" 2>&1
echo.
echo   Done. Report saved to: %IDREPORT%
echo   Opening it now...
start "" notepad "%IDREPORT%"
goto ID_B

:ID_OPEN
set "IDREPORT="
for /f "usebackq delims=" %%f in (`powershell -NoProfile -Command "Get-ChildItem -Path $env:USERPROFILE -Filter 'PC_Security_Report-*.txt' -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName"`) do set "IDREPORT=%%f"
if not defined IDREPORT if exist "%USERPROFILE%\PC_Security_Report.txt" set "IDREPORT=%USERPROFILE%\PC_Security_Report.txt"
if not defined IDREPORT goto ID_NOREPORT
if not exist "%IDREPORT%" goto ID_NOREPORT
start "" notepad "%IDREPORT%"
goto ID_B
:ID_NOREPORT
echo   No report yet. Run the full check first.
goto ID_B

:ID_B
echo.
pause
goto INTRUSION

:: ------------------------------------------------------------
:: ID_REPORT: the original report routine, unchanged
:ID_REPORT
echo ============================================================
echo  PC INTRUSION CHECK REPORT
echo  %DATE% %TIME%   Computer: %COMPUTERNAME%   User: %USERNAME%
echo ============================================================
echo.

echo [1] WHO IS LOGGED IN RIGHT NOW
echo     Look for usernames or session names you do not recognize.
echo     A session type of "rdp-tcp" means someone connected remotely.
echo ------------------------------------------------------------
query user
echo.

echo [2] ACTIVE CONNECTIONS TO THE INTERNET (excluding local network)
echo     Normal apps create connections. A port number alone does not
echo     prove malware; verify the process, publisher and destination.
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-NetTCPConnection -State Established | Where-Object { $_.RemoteAddress -notmatch '^(127\.|::1|10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)' } | Select-Object RemoteAddress,RemotePort,OwningProcess,@{n='Process';e={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}} | Sort-Object Process | Format-Table -AutoSize"
echo.

echo [3] PROGRAMS LISTENING FOR INCOMING CONNECTIONS (not local-only)
echo     Listening ports can be normal Windows or app services. Verify the owning process.
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-NetTCPConnection -State Listen | Where-Object { $_.LocalAddress -notin '127.0.0.1','::1' } | Select-Object LocalAddress,LocalPort,@{n='Process';e={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}} | Sort-Object LocalPort | Format-Table -AutoSize"
echo.

echo [4] REMOTE DESKTOP SETTING
echo     fDenyTSConnections=0 means Remote Desktop connections are allowed.
echo     fDenyTSConnections=1 means Remote Desktop connections are denied.
echo ------------------------------------------------------------
reg query "HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server" /v fDenyTSConnections
echo.

echo [5] REMOTE ACCESS TOOLS CURRENTLY RUNNING
echo     Blank below means none of the common ones were found.
echo ------------------------------------------------------------
tasklist | findstr /i "anydesk teamviewer vnc rustdesk screenconnect ammyy supremo logmein radmin ngrok"
echo.

echo [6] SHARED FOLDERS AND INCOMING SESSIONS
echo ------------------------------------------------------------
net share
echo.
net session
echo.

echo [7] LOCAL USER ACCOUNTS AND ADMINISTRATORS
echo     Look for accounts you did not create.
echo ------------------------------------------------------------
net user
echo.
net localgroup administrators
echo.

echo [8] ACCOUNTS CREATED IN THE LAST 30 DAYS
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-WinEvent -FilterHashtable @{LogName='Security';Id=4720;StartTime=(Get-Date).AddDays(-30)} -ErrorAction SilentlyContinue | Select-Object TimeCreated,@{n='NewAccount';e={$_.Properties[0].Value}} | Format-Table -AutoSize"
echo.

echo [9] FAILED LOGIN ATTEMPTS IN THE LAST 24 HOURS
echo     Many failures from the same address can mean someone is
echo     guessing passwords. LogonType 10 is Remote Desktop,
echo     3 is network, 2 is at the keyboard.
echo ------------------------------------------------------------
powershell -NoProfile -Command "$e = Get-WinEvent -FilterHashtable @{LogName='Security';Id=4625;StartTime=(Get-Date).AddDays(-1)} -ErrorAction SilentlyContinue; 'Total failed logins in 24h: ' + @($e).Count; $e | Select-Object -First 15 TimeCreated,@{n='Account';e={$_.Properties[5].Value}},@{n='LogonType';e={$_.Properties[10].Value}},@{n='SourceIP';e={$_.Properties[19].Value}} | Format-Table -AutoSize"
echo.

echo [10] SUCCESSFUL LOGINS FROM OTHER COMPUTERS (last 7 days)
echo      Network (3) or Remote Desktop (10) logins from an address
echo      you do not recognize are a red flag.
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-WinEvent -FilterHashtable @{LogName='Security';Id=4624;StartTime=(Get-Date).AddDays(-7)} -ErrorAction SilentlyContinue | Where-Object { $_.Properties[8].Value -in 3,10 -and $_.Properties[18].Value -notin '-','::1','127.0.0.1' } | Select-Object -First 15 TimeCreated,@{n='Account';e={$_.Properties[5].Value}},@{n='LogonType';e={$_.Properties[8].Value}},@{n='SourceIP';e={$_.Properties[18].Value}} | Format-Table -AutoSize"
echo.

echo [11] PROGRAMS RUNNING FROM AppData OR Temp FOLDERS
echo      Some legit apps live here, but malware often does too.
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-Process | Where-Object { $_.Path -match 'AppData|\\Temp\\' } | Select-Object Name,Id,Path | Format-Table -AutoSize -Wrap"
echo.

echo [12] STARTUP PROGRAMS
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-CimInstance Win32_StartupCommand | Select-Object Name,Command,Location | Format-List"
reg query "HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
reg query "HKLM\Software\Microsoft\Windows\CurrentVersion\Run"
echo.

echo [13] NON-MICROSOFT SCHEDULED TASKS
echo      Attackers sometimes use these to stay on a PC.
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\Microsoft\*' -and $_.State -ne 'Disabled' } | Select-Object TaskName,TaskPath,State | Format-Table -AutoSize"
echo.

echo [14] HOSTS FILE (non-comment lines)
echo      Normally empty. Entries redirecting bank or antivirus sites
echo      are suspicious.
echo ------------------------------------------------------------
findstr /v /r "^# ^$" "%SystemRoot%\System32\drivers\etc\hosts"
echo.

echo [15] WINDOWS DEFENDER STATUS AND RECENT DETECTIONS
echo ------------------------------------------------------------
powershell -NoProfile -Command "Get-MpComputerStatus | Select-Object AntivirusEnabled,RealTimeProtectionEnabled,AntivirusSignatureLastUpdated | Format-List"
powershell -NoProfile -Command "Get-MpThreatDetection | Sort-Object InitialDetectionTime -Descending | Select-Object -First 10 InitialDetectionTime,ThreatID,Resources | Format-List"
echo.

echo [16] FIREWALL STATUS
echo ------------------------------------------------------------
netsh advfirewall show allprofiles state
echo.

echo ============================================================
echo  END OF REPORT
echo  This shows warning signs only. It cannot prove a PC is clean.
echo  If something looks wrong: disconnect from the internet, run a
echo  Windows Defender Offline scan, and change your passwords from
echo  a different device.
echo ============================================================
exit /b
