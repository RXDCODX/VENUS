<#
.SYNOPSIS
    Единый гейт перед пушем: restore, формат, сборка Release, тесты, фронтенд.

.DESCRIPTION
    Проверяет то, что должно быть зелёным до `git push`. Шаги идут по порядку:
    тесты на несобранном коде не дают интерпретируемого результата, поэтому
    блокирующие шаги останавливают гейт на первом падении.

    Формат .NET по умолчанию НЕ блокирует: в репозитории есть унаследованный
    долг (порядок using, IDE0005, whitespace в отдельных файлах). Скрипт
    печатает предупреждение с подсказкой `.\scripts\lint.ps1 -Fix`, а `-Strict`
    делает шаг блокирующим.

    Фронтенд собирается, только если установлены зависимости (`web\node_modules`).
    Если их нет — шаг пропускается с подсказкой про `.\scripts\setup.ps1`, а не
    падает.

.PARAMETER Strict
    Сделать проверку форматирования .NET блокирующей.

.PARAMETER UnitOnly
    Гонять только unit-тесты, без integration.

.PARAMETER NoTests
    Пропустить тесты целиком.

.PARAMETER NoFrontend
    Не собирать фронтенд.

.EXAMPLE
    .\scripts\verify.ps1
    Полный гейт перед пушем.

.EXAMPLE
    .\scripts\verify.ps1 -Strict -NoFrontend
    Строгая проверка формата без сборки клиента.
#>
param(
    [switch]$Strict,
    [switch]$UnitOnly,
    [switch]$NoTests,
    [switch]$NoFrontend
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

$script:Results = @()

function Add-Result([string]$Status, [string]$Name) {
    $script:Results += [pscustomobject]@{ Status = $Status; Name = $Name }
}

function Show-Summary {
    Write-Step "Итог verify"

    foreach ($row in $script:Results) {
        $label = switch ($row.Status) {
            "ok" { "[ok]  " }
            "warn" { "[warn]" }
            "skip" { "[skip]" }
            default { "[fail]" }
        }

        $color = switch ($row.Status) {
            "ok" { "Green" }
            "warn" { "Yellow" }
            "skip" { "Yellow" }
            default { "Red" }
        }

        Write-Host ("  {0} {1}" -f $label, $row.Name) -ForegroundColor $color
    }
}

function Stop-Verify([string]$Name) {
    Add-Result "fail" $Name
    Show-Summary
    Write-ErrMsg "verify не пройден: $Name"
    exit 1
}

Assert-Command "dotnet"

Write-Step "Восстановление пакетов .NET"
try {
    Invoke-Checked "dotnet" @("restore", "VENUS.slnx")
} catch {
    Stop-Verify "restore (dotnet restore VENUS.slnx)"
}
Add-Result "ok" "restore (dotnet restore VENUS.slnx)"

# Не блокирует без -Strict: унаследованный долг формата не должен мешать
# пушить содержательные правки.
Write-Step "Проверка форматирования .NET"
$formatOk = $true
try {
    Invoke-Checked "dotnet" @("format", "VENUS.slnx", "--verify-no-changes")
} catch {
    $formatOk = $false
}

if (-not $formatOk) {
    if ($Strict) {
        Stop-Verify "формат .NET (-Strict)"
    }

    Write-WarnMsg "Форматирование отличается от требуемого (не блокирует)."
    Write-WarnMsg "Поправить: .\scripts\lint.ps1 -Fix    Блокировать: .\scripts\verify.ps1 -Strict"
    Add-Result "warn" "формат .NET (не блокирует; исправить: .\scripts\lint.ps1 -Fix)"
} else {
    Add-Result "ok" "формат .NET"
}

Write-Step "Сборка бэкенда (Release)"
try {
    & "$PSScriptRoot\build.ps1" -Configuration Release -Frontend:$false
} catch {
    Stop-Verify "сборка бэкенда (Release)"
}
Add-Result "ok" "сборка бэкенда (Release)"

if ($NoTests) {
    Write-WarnMsg "Тесты пропущены (-NoTests)"
    Add-Result "skip" "тесты (-NoTests)"
} else {
    try {
        if ($UnitOnly) {
            & "$PSScriptRoot\test.ps1" -Unit
        } else {
            # test.ps1 по умолчанию гоняет unit + integration; frontend-тестов в
            # package.json нет, и test.ps1 сам предупреждает и пропускает шаг.
            & "$PSScriptRoot\test.ps1"
        }
    } catch {
        if ($UnitOnly) { Stop-Verify "unit-тесты" } else { Stop-Verify "тесты (unit + integration)" }
    }

    if ($UnitOnly) { Add-Result "ok" "тесты (unit)" } else { Add-Result "ok" "тесты (unit + integration)" }
}

$nodeModules = Join-Path $RepoRoot "web\node_modules"

if ($NoFrontend) {
    Write-WarnMsg "Сборка фронтенда пропущена (-NoFrontend)"
    Add-Result "skip" "сборка фронтенда (-NoFrontend)"
} elseif (-not (Test-Path $nodeModules)) {
    Write-WarnMsg "web\node_modules не найден — сборка фронтенда пропущена."
    Write-WarnMsg "Установить зависимости: .\scripts\setup.ps1 (или cd web; npm ci)"
    Add-Result "skip" "сборка фронтенда (нет web\node_modules; .\scripts\setup.ps1)"
} else {
    Write-Step "Сборка фронтенда"
    try {
        & "$PSScriptRoot\build.ps1" -Backend:$false
    } catch {
        Stop-Verify "сборка фронтенда"
    }
    Add-Result "ok" "сборка фронтенда"
}

Show-Summary
Write-Ok "verify пройден — можно коммитить и пушить в свою ветку"

# Явный код возврата: $LASTEXITCODE от неблокирующей проверки формата остаётся
# равным 1, и `powershell -File` иначе вернул бы его наружу как провал гейта.
exit 0
