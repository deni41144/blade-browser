# ============================================================================
# Blade Apply Update — применяет скачанный апдейтером пакет к установке Blade.
# Совместим с PowerShell 5.1 (Windows 10/11 из коробки).
#
# Запуск двумя путями:
#   1) BladeUpdater.uc.js (автообновление, в один клик):
#      powershell -File <этот скрипт> -ZipPath <zip> -BladeRoot <корень>
#        -ProfileDir <профиль> -Auto
#   2) Вручную из консоли (отладка): без -Auto — подтверждения, без рестарта.
#
# Пакет понимает двух видов:
#   ПАТЧ  (Build-Blade-Patch):  files\chrome\..., files\user.js
#   ПОЛНЫЙ (data.zip):          App\Firefox64\..., profile\chrome\..., profile\user.js
# ============================================================================
param(
    [Parameter(Mandatory = $true)][string]$ZipPath,
    [Parameter(Mandatory = $true)][string]$BladeRoot,
    [Parameter(Mandatory = $true)][string]$ProfileDir,
    [switch]$Auto,        # авто-режим: без вопросов, сам перезапустит браузер
    [switch]$SelfCopied   # внутренний: копия уже в %TEMP%, работает основная логика
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch {}

# 2026-09-14, инцидент друга: applier наследует CWD firefox = каталог движка
# (Setup/ярлыки ставят WorkingDirectory=App\Blade) — Move-Item движка запирался
# САМ НА СЕБЯ («файл занят»). Уход с наследованного CWD до любых файловых
# операций; ставим ДО самокопии, чтобы и копия стартовала в безопасном CWD.
try { Set-Location -LiteralPath ([Environment]::GetFolderPath('UserProfile')) } catch { try { Set-Location "$env:SystemDrive\" } catch {} }

# --- Самокопия в %TEMP%: оригинал лежит в chrome\, которую сами же заменяем.
# PowerShell держит .ps1 открытым во время исполнения — без копии удаление
# старого chrome падало бы на этом файле (паттерн деинсталлятора).
if (-not $SelfCopied) {
    # Фиксированное имя: каждая копия перезаписывает прошлую — без мусора в %TEMP%
    $tmpSelf = Join-Path $env:TEMP 'blade-apply-update.ps1'
    Copy-Item -LiteralPath $PSCommandPath -Destination $tmpSelf -Force
    $argList = @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"{0}"' -f $tmpSelf),
        '-ZipPath',   ('"{0}"' -f $ZipPath),
        '-BladeRoot', ('"{0}"' -f $BladeRoot),
        '-ProfileDir',('"{0}"' -f $ProfileDir)
    )
    if ($Auto) { $argList += '-Auto' }
    $argList += '-SelfCopied'
    Start-Process -FilePath 'powershell.exe' -ArgumentList $argList -WindowStyle Normal
    exit 0
}

# ================================ основная логика ================================

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$staging = Join-Path $env:TEMP "blade-update-staging-$stamp"
$chromeDir = Join-Path $ProfileDir 'chrome'
$engineDir = $null

# Папка движка: у друзей App\Blade, на дев-машине App\Firefox64
foreach ($cand in @((Join-Path $BladeRoot 'App\Blade'), (Join-Path $BladeRoot 'App\Firefox64'))) {
    if (Test-Path (Join-Path $cand 'firefox.exe')) { $engineDir = $cand; break }
}

function Write-Result([string]$kind, [string]$msg) {
    # Читает BladeUpdater при следующем старте браузера (однократное уведомление).
    # UTF-8 БЕЗ BOM: readUTF8 в браузере не глотает префикс
    try {
        [System.IO.File]::WriteAllText(
            (Join-Path $ProfileDir 'update_result.txt'),
            "$kind $msg", (New-Object System.Text.UTF8Encoding($false)))
    } catch {}
}

function Restart-Blade {
    if (-not $engineDir) { return }
    $fx = Join-Path $engineDir 'firefox.exe'
    $expectedProfile = [System.IO.Path]::GetFullPath($ProfileDir)
    $programs = [Environment]::GetFolderPath([Environment+SpecialFolder]::Programs)
    $shell = $null
    try { $shell = New-Object -ComObject WScript.Shell } catch {}
    foreach ($shortcutName in @('Blade Browser.lnk', 'Blade.lnk')) {
        $shortcutPath = Join-Path $programs $shortcutName
        if (-not $shell -or -not (Test-Path -LiteralPath $shortcutPath -PathType Leaf)) { continue }
        try {
            $shortcut = $shell.CreateShortcut($shortcutPath)
            $target = [System.IO.Path]::GetFullPath([string]$shortcut.TargetPath)
            $launcher = [System.IO.Path]::GetFullPath((Join-Path $BladeRoot 'BladeBrowser.exe'))
            $targetIsBlade = [string]::Equals($target, $launcher, [System.StringComparison]::OrdinalIgnoreCase)
            if (-not $targetIsBlade -and [string]::Equals($target, [System.IO.Path]::GetFullPath($fx), [System.StringComparison]::OrdinalIgnoreCase)) {
                $profileArgumentPattern = '(?i)-profile\s+"?' + [regex]::Escape($expectedProfile)
                $targetIsBlade = [string]$shortcut.Arguments -match $profileArgumentPattern
            }
            if (-not $targetIsBlade) { continue }
            # ShellExecute через фирменный ярлык сохраняет Blade AppUserModelID
            # и пользовательскую иконку; прямой запуск firefox.exe подхватывает
            # штатную иконку Firefox на панели задач.
            Start-Process -FilePath $shortcutPath -WorkingDirectory $BladeRoot
            return
        } catch { }
    }
    $launcherPath = Join-Path $BladeRoot 'BladeBrowser.exe'
    if (Test-Path -LiteralPath $launcherPath -PathType Leaf) {
        try { Start-Process -FilePath $launcherPath -WorkingDirectory $BladeRoot; return } catch {}
    }
    if (Test-Path $fx) {
        try {
            Start-Process -FilePath $fx `
                -ArgumentList @('-profile', ('"{0}"' -f $ProfileDir)) `
                -WorkingDirectory $engineDir
        } catch { Write-Host "Не удалось запустить браузер: $($_.Exception.Message)" -ForegroundColor Red }
    }
}

function Remove-Staging {
    try { if ($staging -and (Test-Path $staging)) { Remove-Item $staging -Recurse -Force } } catch {}
}

function Get-OwnedBladeProcesses {
    if (-not $engineDir) { return @() }
    $expectedExe = [IO.Path]::GetFullPath((Join-Path $engineDir 'firefox.exe'))
    return @(Get-Process -Name 'firefox' -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -and [IO.Path]::GetFullPath($_.Path).Equals($expectedExe, [StringComparison]::OrdinalIgnoreCase) }
        catch { $false }
    })
}

function Test-PathWithinDirectory([string]$Candidate, [string]$Parent) {
    $candidateFull = [System.IO.Path]::GetFullPath($Candidate)
    $parentFull = [System.IO.Path]::GetFullPath($Parent).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    return $candidateFull.StartsWith($parentFull, [System.StringComparison]::OrdinalIgnoreCase)
}

function Finish([string]$kind, [string]$msg, [int]$code) {
    Write-Host ''
    if ($kind -eq 'OK') { Write-Host "ГОТОВО: $msg" -ForegroundColor Green }
    else { Write-Host "ОШИБКА: $msg" -ForegroundColor Red }
    Write-Result $kind $msg
    Remove-Staging
    # Скачанные файлы чистим только в авто-режиме и только внутри profile\updates.
    # Граница каталога важна: StartsWith без разделителя захватывает соседние папки.
    $updDir = Join-Path $ProfileDir 'updates'
    $safeUpdateDirectory = $false
    try {
        $updItem = Get-Item -LiteralPath $updDir -Force -ErrorAction Stop
        $safeUpdateDirectory = -not ($updItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
    } catch {}
    if ($Auto -and $safeUpdateDirectory -and [System.IO.Path]::GetExtension($ZipPath) -eq '.zip' -and
        (Test-PathWithinDirectory $ZipPath $updDir) -and (Test-Path -LiteralPath $ZipPath -PathType Leaf)) {
        try {
            $zipItem = Get-Item -LiteralPath $ZipPath -Force -ErrorAction Stop
            if (-not ($zipItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
                Remove-Item -LiteralPath $ZipPath -Force
                $hashPath = "$ZipPath.sha256"
                $hashItem = Get-Item -LiteralPath $hashPath -Force -ErrorAction SilentlyContinue
                if ($hashItem -and -not ($hashItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
                    Remove-Item -LiteralPath $hashPath -Force
                }
            }
        } catch {}
    }
    if ($Auto) {
        Write-Host 'Перезапускаю Blade...' -ForegroundColor DarkGray
        Restart-Blade
    } else {
        Write-Host 'Перезапусти Blade вручную.' -ForegroundColor Yellow
    }
    exit $code
}

Write-Host ''
Write-Host '============================================' -ForegroundColor DarkRed
Write-Host '  BLADE UPDATE' -ForegroundColor Red
Write-Host '============================================' -ForegroundColor DarkRed
Write-Host "Установка: $BladeRoot"

# --- Валидация входа ---
if (-not (Test-Path -LiteralPath $ZipPath)) { Finish 'ERR' "архив не найден: $ZipPath" 1 }
if (-not (Test-Path $chromeDir)) { Finish 'ERR' "не найден профиль: $chromeDir" 1 }

# --- Проверка целостности: хеш-файл рядом с zip (формат sha256sum: "<hash>  <имя>") ---
$hashFile = "$ZipPath.sha256"
if (-not (Test-Path -LiteralPath $hashFile)) {
    $hashFile = Join-Path (Split-Path -Parent $ZipPath) 'SHA256SUMS'
}
if (Test-Path -LiteralPath $hashFile) {
    $zipName = Split-Path -Leaf $ZipPath
    $localHash = (Get-FileHash -LiteralPath $ZipPath -Algorithm SHA256).Hash
    $expected = $null
    $hashLines = @(Get-Content -LiteralPath $hashFile | Where-Object { $_.Trim() })
    if ($hashLines.Count -eq 1) {
        # одна строка — берём первый токен как хеш (с именем файла или без)
        $expected = ($hashLines[0].Trim() -split '\s+')[0]
    } else {
        foreach ($line in $hashLines) {
            $t = $line.Trim() -split '\s+'
            if ($t.Count -ge 2 -and $t[1] -eq $zipName) { $expected = $t[0]; break }
        }
    }
    if (-not $expected) { Finish 'ERR' "в хеш-файле ($hashFile) нет записи для $zipName" 1 }
    # -ne в PowerShell сравнивает строки регистронезависимо
    if ($expected -ne $localHash) {
        Finish 'ERR' 'хеш скачанного архива не совпал — файл повреждён или подменён, установка отменена' 1
    }
    Write-Host "Целостность архива проверена ($hashFile)" -ForegroundColor DarkGray
} else {
    # старые патчи шли без хеш-файла — не блокируем
    Write-Host 'хеш-файл не найден — проверка целостности пропущена' -ForegroundColor Yellow
}

# --- Место на дисках ДО распаковки: полный пакет ~200 МБ zip -> ~700 МБ в TEMP ---
$zipItem = Get-Item -LiteralPath $ZipPath
if ($zipItem.Length -gt 50MB) {
    try {
        $tmpDrive = [System.IO.Path]::GetPathRoot($env:TEMP).TrimEnd('\')[0]
        $tmpFree = (Get-PSDrive -Name $tmpDrive -ErrorAction Stop).Free
        if ($tmpFree -lt 1GB) { Finish 'ERR' ("мало места на системном диске (TEMP): " + [Math]::Round($tmpFree / 1MB) + " МБ свободно, нужно ~1000 МБ") 1 }
        $insDrive = [System.IO.Path]::GetPathRoot((Resolve-Path $BladeRoot).Path).TrimEnd('\')[0]
        if ($insDrive -ne $tmpDrive) {
            $insFree = (Get-PSDrive -Name $insDrive -ErrorAction Stop).Free
            if ($insFree -lt 700MB) { Finish 'ERR' ("мало места на диске установки: " + [Math]::Round($insFree / 1MB) + " МБ свободно, нужно ~700 МБ") 1 }
        }
    } catch {}
}

# --- Распаковка в staging ---
try {
    New-Item -ItemType Directory -Path $staging -Force | Out-Null
    Expand-Archive -LiteralPath $ZipPath -DestinationPath $staging -Force
} catch {
    Finish 'ERR' ("архив повреждён или не распаковывается: " + $_.Exception.Message) 1
}

# Compress-Archive кладёт всё в папку-обёртку (Blade-Patch-vX\...); data.zip — без неё
$pkgRoot = $staging
$top = @(Get-ChildItem -LiteralPath $staging)
if ($top.Count -eq 1 -and $top[0].PSIsContainer) { $pkgRoot = $top[0].FullName }

# --- Определение режима пакета ---
$isFull = Test-Path (Join-Path $pkgRoot 'App')
$chromeSrc = Join-Path $pkgRoot 'files\chrome'
$userSrc   = Join-Path $pkgRoot 'files\user.js'
if ($isFull) {
    $chromeSrc = Join-Path $pkgRoot 'profile\chrome'
    $userSrc   = Join-Path $pkgRoot 'profile\user.js'
}
if (-not (Test-Path $chromeSrc)) { Finish 'ERR' 'в пакете нет files\chrome или profile\chrome — неизвестный формат' 1 }

$engineSrc = $null
if ($isFull) {
    $engineSrc = Join-Path $pkgRoot 'App\Firefox64'
    if (-not (Test-Path (Join-Path $engineSrc 'firefox.exe'))) {
        $engineSrc = Join-Path $pkgRoot 'App\Blade'
    }
    if (-not (Test-Path (Join-Path $engineSrc 'firefox.exe'))) { Finish 'ERR' 'в полном пакете нет движка (App\Firefox64)' 1 }
    if (-not $engineDir) { Finish 'ERR' "в установке не найден движок ($BladeRoot\App\Blade)" 1 }
}

# --- Версии ---
$newVersion = 'неизвестно'
$newVerFile = Join-Path $chromeSrc 'VERSION'
if (Test-Path $newVerFile) { $newVersion = (Get-Content $newVerFile -First 1).Trim() }
$oldVersion = 'неизвестно'
$oldVerFile = Join-Path $chromeDir 'VERSION'
if (Test-Path $oldVerFile) { $oldVersion = (Get-Content $oldVerFile -First 1).Trim() }
$modeLabel = if ($isFull) { 'ПОЛНЫЙ (движок + кастомизация)' } else { 'ПАТЧ (кастомизация)' }
Write-Host "Пакет: $modeLabel  v$oldVersion -> v$newVersion"

function Parse-VersionString([string]$v) {
    $p = @()
    foreach ($x in ($v -split '\.')) { $n = 0; if ([int]::TryParse($x, [ref]$n)) { $p += $n } }
    return ,$p
}
function Compare-VersionString([string]$a, [string]$b) {
    # -1: a<b, 0: равны, 1: a>b
    $pa = Parse-VersionString $a; $pb = Parse-VersionString $b
    $max = [Math]::Max($pa.Count, $pb.Count)
    for ($i = 0; $i -lt $max; $i++) {
        $xa = 0; if ($i -lt $pa.Count) { $xa = $pa[$i] }
        $xb = 0; if ($i -lt $pb.Count) { $xb = $pb[$i] }
        if ($xa -lt $xb) { return -1 }
        if ($xa -gt $xb) { return 1 }
    }
    return 0
}
if ($newVersion -ne 'неизвестно' -and $oldVersion -ne 'неизвестно' -and
    ((Compare-VersionString $newVersion $oldVersion) -le 0)) {
    if ($Auto) { Finish 'ERR' "пакет v$newVersion не новее установленной v$oldVersion — пропущено" 1 }
    $c = Read-Host "ВНИМАНИЕ: пакет v$newVersion НЕ новее v$oldVersion. Всё равно ставить? (y/N)"
    if ($c -notmatch '^[yYдД]') { Finish 'ERR' 'отменено пользователем' 0 }
}

# --- Закрываем запущенный Blade (только процессы НАШЕЙ установки).
# Вынесено в функцию (инцидент 2026-09-14): Move-Item движка мог запираться
# опоздавшим на выход процессом — теперь закрытие повторяется между попытками
# move (см. цикл ниже).
function Close-BladeProcesses {
    $running = Get-OwnedBladeProcesses
    if (-not $running) { return }
    Write-Host 'Blade запущен — закрываю...' -ForegroundColor Yellow
    $deadline = (Get-Date).AddSeconds(20)
    do {
        $running | ForEach-Object { try { $_.CloseMainWindow() | Out-Null } catch {} }
        Start-Sleep -Milliseconds 500
        $running = Get-OwnedBladeProcesses
    } while ($running -and (Get-Date) -lt $deadline)
    if ($running) { $running | Stop-Process -Force; Start-Sleep -Seconds 1 }
}

function Wait-BladeLauncherExit {
    $expectedLauncher = [IO.Path]::GetFullPath((Join-Path $BladeRoot 'BladeBrowser.exe'))
    $deadline = (Get-Date).AddSeconds(15)
    do {
        $running = @(Get-CimInstance Win32_Process -Filter "Name = 'BladeBrowser.exe'" -ErrorAction SilentlyContinue |
            Where-Object { $_.ExecutablePath -and [IO.Path]::GetFullPath($_.ExecutablePath).Equals($expectedLauncher, [StringComparison]::OrdinalIgnoreCase) })
        if ($running.Count -eq 0) { return }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    throw 'Значок Blade ещё закрывается; подожди несколько секунд и повтори обновление.'
}

function Repair-BladeLaunchShortcuts {
    if (-not $engineDir -or -not (Test-Path -LiteralPath (Join-Path $BladeRoot 'BladeBrowser.exe') -PathType Leaf)) { return }
    $engineExe = [IO.Path]::GetFullPath((Join-Path $engineDir 'firefox.exe'))
    $profilePath = [IO.Path]::GetFullPath($ProfileDir)
    $launcherPath = [IO.Path]::GetFullPath((Join-Path $BladeRoot 'BladeBrowser.exe'))
    $iconPath = Join-Path $BladeRoot 'Blade.ico'
    if (-not (Test-Path -LiteralPath $iconPath -PathType Leaf)) { $iconPath = $launcherPath }
    $programs = [Environment]::GetFolderPath([Environment+SpecialFolder]::Programs)
    $desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
    $pinned = Join-Path $env:APPDATA 'Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar'
    $legacyStart = Join-Path $programs 'Blade.lnk'
    $canonicalStart = Join-Path $programs 'Blade Browser.lnk'
    $candidates = @((Join-Path $desktop 'Blade.lnk'), $legacyStart, $canonicalStart)
    if (Test-Path -LiteralPath $pinned -PathType Container) {
        try {
            if (-not ((Get-Item -LiteralPath $pinned -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                $candidates += @(Get-ChildItem -LiteralPath $pinned -Filter '*.lnk' -File -ErrorAction Stop |
                    Where-Object { -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } |
                    ForEach-Object { $_.FullName })
            }
        } catch { Write-Warning ('Не удалось перечислить закреплённые ярлыки Blade: ' + $_.Exception.Message) }
    }

    $shell = $null
    try { $shell = New-Object -ComObject WScript.Shell } catch { Write-Warning 'Не удалось открыть Shell для обновления старых ярлыков Blade.'; return }
    try {
        foreach ($path in @($candidates | Select-Object -Unique)) {
            try {
                if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or
                    (Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                $shortcut = $shell.CreateShortcut($path)
                $target = if ($shortcut.TargetPath) { [IO.Path]::GetFullPath([string]$shortcut.TargetPath) } else { '' }
                $isLauncher = $target.Equals($launcherPath, [StringComparison]::OrdinalIgnoreCase)
                $arguments = [string]$shortcut.Arguments
                $isOwnedEngine = $target.Equals($engineExe, [StringComparison]::OrdinalIgnoreCase) -and
                    $arguments.IndexOf($profilePath, [StringComparison]::OrdinalIgnoreCase) -ge 0
                if (-not $isLauncher -and -not $isOwnedEngine) { continue }

                if ($path.Equals($legacyStart, [StringComparison]::OrdinalIgnoreCase) -and
                    (Test-Path -LiteralPath $canonicalStart -PathType Leaf)) {
                    $canonical = $shell.CreateShortcut($canonicalStart)
                    $canonicalTarget = if ($canonical.TargetPath) { [IO.Path]::GetFullPath([string]$canonical.TargetPath) } else { '' }
                    $canonicalOwned = $canonicalTarget.Equals($launcherPath, [StringComparison]::OrdinalIgnoreCase) -or
                        ($canonicalTarget.Equals($engineExe, [StringComparison]::OrdinalIgnoreCase) -and
                            ([string]$canonical.Arguments).IndexOf($profilePath, [StringComparison]::OrdinalIgnoreCase) -ge 0)
                    if ($canonicalOwned) { Remove-Item -LiteralPath $path -Force; continue }
                }

                $shortcut.TargetPath = $launcherPath
                if ($isOwnedEngine) { $shortcut.Arguments = '' }
                $shortcut.WorkingDirectory = $BladeRoot
                $shortcut.Description = 'Blade Browser'
                $shortcut.IconLocation = "$iconPath,0"
                $shortcut.Save()
            } catch { Write-Warning ('Не удалось обновить ярлык Blade ' + $path + ': ' + $_.Exception.Message) }
        }
    } finally {
        if ([Runtime.InteropServices.Marshal]::IsComObject($shell)) {
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
        }
    }
}
Close-BladeProcesses
Wait-BladeLauncherExit

# --- Бэкап профиля (chrome + user.js) — ничего не теряем ---
$backupDir = Join-Path $BladeRoot ("Backups\profile-chrome-v{0}-{1}" -f $oldVersion, $stamp)
try {
    New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
    Copy-Item $chromeDir (Join-Path $backupDir 'chrome') -Recurse -Force
    if (Test-Path (Join-Path $ProfileDir 'user.js')) {
        Copy-Item (Join-Path $ProfileDir 'user.js') (Join-Path $backupDir 'user.js') -Force
    }
    Write-Host "Бэкап профиля: $backupDir" -ForegroundColor DarkGray
} catch {
    Finish 'ERR' ("бэкап профиля не удался: " + $_.Exception.Message + " — установка не тронута") 1
}

# --- Движок (только полный пакет): move-старого + copy-нового, откат при сбое ---
if ($isFull) {
    $engineBackup = Join-Path $BladeRoot ("Backups\engine-v{0}-{1}" -f $oldVersion, $stamp)
    Write-Host 'Замена движка...' -ForegroundColor Cyan
    # Три попытки с паузой 2с и повторным закрытием процессов (инцидент
    # 2026-09-14: одиночный move падал «файл занят» — процессы не успели
    # освободить файлы движка; CWD-причина устранена выше, это броня от
    # опоздавших хвостов)
    $moved = $false
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        try {
            Move-Item $engineDir $engineBackup
            $moved = $true
            break
        } catch {
            if ($attempt -eq 3) {
                Finish 'ERR' ("не удалось убрать старый движок (файл занят?): " + $_.Exception.Message) 1
            }
            Start-Sleep -Seconds 2
            Close-BladeProcesses
        }
    }
    try {
        Copy-Item $engineSrc $engineDir -Recurse -Force
        Write-Host "Бэкап движка: $engineBackup" -ForegroundColor DarkGray
    } catch {
        Write-Host 'Сбой копирования движка — откатываю...' -ForegroundColor Yellow
        try {
            if (Test-Path $engineDir) { Remove-Item $engineDir -Recurse -Force }
            Move-Item $engineBackup $engineDir
            Finish 'ERR' ("копирование движка не удалось (откат выполнен): " + $_.Exception.Message) 1
        } catch {
            Finish 'ERR' ("КОПИРОВАНИЕ И ОТКАТ НЕ УДАЛИСЬ: " + $_.Exception.Message + " — восстанови $engineBackup вручную") 1
        }
    }
}

# --- Движковый патч плиток ---
# В профиле pinnedOnly включён постоянно. Применяем его до замены chrome:
# если новый движок несовместим с точными якорями, профиль остаётся целым.
$tilesPatcher = Join-Path $chromeSrc 'resources\Apply-Blade-Tiles.ps1'
if (-not (Test-Path -LiteralPath $tilesPatcher -PathType Leaf)) {
    Finish 'ERR' 'в пакете нет движкового патча закреплённых плиток — установка отменена' 1
}
if (-not $engineDir) { Finish 'ERR' 'движок Blade не найден для настройки плиток' 1 }
$engineOmni = Join-Path $engineDir 'browser\omni.ja'
$unpackedEngine = $false
if (-not (Test-Path -LiteralPath $engineOmni -PathType Leaf)) {
    $unpackedFeed = Join-Path $engineDir 'browser\chrome\browser\builtin-addons\newtab\lib\TopSitesFeed.sys.mjs'
    $unpackedRows = Join-Path $engineDir 'browser\modules\AboutNewTab.sys.mjs'
    $unpackedOk = $false
    if ((Test-Path -LiteralPath $unpackedFeed -PathType Leaf) -and
        (Test-Path -LiteralPath $unpackedRows -PathType Leaf)) {
        try {
            $feedText = [IO.File]::ReadAllText($unpackedFeed)
            $rowsText = [IO.File]::ReadAllText($unpackedRows)
            $unpackedOk = $feedText.Contains('browser.newtabpage.blade.pinnedOnly') -and
                $rowsText.Contains('TopSites.rows.filter(Boolean)')
        } catch {}
    }
    if (-not $unpackedOk) { Finish 'ERR' 'в движке отсутствует browser\omni.ja' 1 }
    $unpackedEngine = $true
    Write-Host 'Распакованный движок: патч плиток уже встроен, перепаковка omni.ja не нужна.' -ForegroundColor DarkGray
}
if (-not $unpackedEngine) {
    try { $tilesHashBefore = (Get-FileHash -LiteralPath $engineOmni -Algorithm SHA256).Hash }
    catch { Finish 'ERR' ("не удалось проверить движок перед прошивкой плиток: " + $_.Exception.Message) 1 }
    $tileBackupRoot = Join-Path $BladeRoot 'Backups\tiles-engine'
    $tilePowerShell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    if (-not (Test-Path -LiteralPath $tilePowerShell -PathType Leaf)) { $tilePowerShell = 'powershell.exe' }
    $tileArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $tilesPatcher,
                  '-AppDir', $engineDir, '-BackupRoot', $tileBackupRoot, '-SkipSyntaxCheck')
    & $tilePowerShell @tileArgs
    if ($LASTEXITCODE -ne 0) { Finish 'ERR' "движковый патч плиток не применился (код $LASTEXITCODE)" 1 }
    try { $tilesHashAfter = (Get-FileHash -LiteralPath $engineOmni -Algorithm SHA256).Hash }
    catch { Finish 'ERR' ("не удалось проверить движок после прошивки плиток: " + $_.Exception.Message) 1 }
    if ($tilesHashBefore -ne $tilesHashAfter) {
        $startupCache = Join-Path $ProfileDir 'startupCache'
        if (Test-Path -LiteralPath $startupCache -PathType Container) {
            try {
                $cacheItem = Get-Item -LiteralPath $startupCache -Force -ErrorAction Stop
                if ($cacheItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
                    Write-Warning 'startupCache — ссылка; автоматическая очистка пропущена.'
                } else {
                    Remove-Item -LiteralPath $startupCache -Recurse -Force
                    Write-Host 'Кэш запуска очищен после прошивки плиток.' -ForegroundColor DarkGray
                }
            } catch { Finish 'ERR' ("не удалось очистить startupCache: " + $_.Exception.Message) 1 }
        }
    }
}

# --- Применение кастомизации: наши файлы заменяем, img не трогаем (свои обои) ---
try {
    Write-Host 'Обновление кастомизации...' -ForegroundColor Cyan
    # robocopy /MIR перезаписывает существующие файлы надёжно (Copy-Item падал
    # "Cannot create a file when that file already exists" при повторном применении).
    # /XD img сохраняет свои обои юзера.
    & robocopy $chromeSrc $chromeDir /MIR /XD img /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -gt 7) { throw "robocopy exit $LASTEXITCODE" }
    if (Test-Path $userSrc) { Copy-Item $userSrc $ProfileDir -Force }

    # Every installation route, including custom/portable paths, must use the
    # HICON watcher. The default-browser registrar is intentionally canonical-only.
    $launcherSource = Join-Path $chromeDir 'resources\BladeBrowser.exe'
    $launcherDestination = Join-Path $BladeRoot 'BladeBrowser.exe'
    if (-not (Test-Path -LiteralPath $launcherSource -PathType Leaf)) {
        throw 'В патче отсутствует фирменный запускатель Blade.'
    }
    if ((Get-Item -LiteralPath $launcherSource -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Запускатель Blade в профиле является ссылкой.'
    }
    if (Test-Path -LiteralPath $launcherDestination) {
        if ((Get-Item -LiteralPath $launcherDestination -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Файл BladeBrowser.exe в корне установки является ссылкой.'
        }
    }
    $launcherTemp = Join-Path $BladeRoot ('.BladeBrowser-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        Copy-Item -LiteralPath $launcherSource -Destination $launcherTemp
        Move-Item -LiteralPath $launcherTemp -Destination $launcherDestination -Force
    } finally {
        if (Test-Path -LiteralPath $launcherTemp) { Remove-Item -LiteralPath $launcherTemp -Force -ErrorAction SilentlyContinue }
    }
    if ((Get-FileHash -LiteralPath $launcherSource -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $launcherDestination -Algorithm SHA256).Hash) {
        throw 'Проверка установленного запускателя Blade завершилась ошибкой.'
    }
    Repair-BladeLaunchShortcuts

    # Мёртвые файлы старых версий (точные имена, свои файлы не задеваем)
    $deadFiles = @(
        'acheron_bg.jpg', 'acheron_bg_before_shift.jpg', 'acheron_bg_fixed.jpg',
        'acheron_bg_old.jpg', 'acheron_bg_shift_v1.jpg', 'acheron_bg_v3.jpg',
        'acheron_bg_v4.jpg'
    )
    foreach ($f in $deadFiles) {
        $p = Join-Path (Join-Path $chromeDir 'img') $f
        if (Test-Path $p) { Remove-Item $p -Force -ErrorAction SilentlyContinue }
    }
} catch {
    Finish 'ERR' ("применение не удалось (старое в бэкапе: $backupDir): " + $_.Exception.Message) 1
}

$registrationProcess = $null
# Repair browser visibility only for the canonical installed root/profile.
try {
    $installedRoot = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Blade')).TrimEnd('\')
    $installedProfile = Join-Path $installedRoot 'Data\profile'
    if ([IO.Path]::GetFullPath($BladeRoot).TrimEnd('\') -eq $installedRoot -and
        [IO.Path]::GetFullPath($ProfileDir).TrimEnd('\') -eq $installedProfile) {
        $registrationScript = Join-Path $installedProfile 'chrome\resources\set-blade-default.ps1'
        if (-not (Test-Path -LiteralPath $registrationScript)) { throw 'Browser registration resource is missing.' }
        $registrationCommand = "& '" + $registrationScript.Replace("'", "''") + "' -EnginePath '" + $installedRoot.Replace("'", "''") + "' -RegisterOnly"
        $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($registrationCommand))
        $powershell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $registrationProcess = Start-Process -FilePath $powershell -ArgumentList @('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-EncodedCommand',$encoded) -WindowStyle Hidden -PassThru
        if (-not $registrationProcess.WaitForExit(30000)) {
            try { Stop-Process -Id $registrationProcess.Id -ErrorAction SilentlyContinue } catch {}
            throw 'Browser registration timed out; startup will retry.'
        }
        if ($registrationProcess.ExitCode -ne 0) { throw ('Browser registration exit code: ' + $registrationProcess.ExitCode) }
        Write-Host 'Blade Browser registration repaired; current default choices preserved.' -ForegroundColor DarkGray
    }
} catch {
    Write-Warning ('Browser registration will be retried on startup: ' + $_.Exception.Message)
} finally {
    if ($registrationProcess) { $registrationProcess.Dispose() }
}
# --- Чистка старых бэкапов: движковые тяжёлые — держим 1, профильные — 3 ---
try {
    $bkRoot = Join-Path $BladeRoot 'Backups'
    if (Test-Path $bkRoot) {
        $engines = Get-ChildItem $bkRoot -Directory -Filter 'engine-v*' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending
        if ($engines.Count -gt 1) { $engines | Select-Object -Skip 1 | Remove-Item -Recurse -Force }
        $chromes = Get-ChildItem $bkRoot -Directory -Filter 'profile-chrome-v*' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending
        if ($chromes.Count -gt 3) { $chromes | Select-Object -Skip 3 | Remove-Item -Recurse -Force }
    }
} catch {}

Finish 'OK' ("v$oldVersion -> v$newVersion" + $(if ($isFull) { ' (движок + кастомизация)' } else { ' (кастомизация)' })) 0
