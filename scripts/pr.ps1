<#
.SYNOPSIS
    Безопасный помощник открытия PR в master: проверки, push, gh pr create.

.DESCRIPTION
    Скрипт не коммитит и не мержит: коммит и merge — решения человека.

    Что он проверяет до пуша:
    - ветка не master и не orch/*/integration;
    - рабочее дерево чистое (`git status --porcelain` пустой);
    - gh установлен и залогинен;
    - задан заголовок PR.

    Тело PR собирается по шаблону «Что / Зачем / Как / Проверка / Миграция и
    откат». В «Проверке» стоит строка про локальный verify с явным требованием
    вписать фактический результат — выдумывать его скрипт не может.

.PARAMETER Title
    Заголовок PR в стиле conventional-коммитов, по-русски: `feat: …`.

.PARAMETER Draft
    Создать черновик PR (gh pr create --draft).

.PARAMETER DryRun
    Напечатать команды и тело PR, ничего не пушить и не создавать.

.EXAMPLE
    .\scripts\pr.ps1 -Title "feat: validate uploads" -DryRun
    Проверить, что скрипт сделал бы, ничего не отправляя.

.EXAMPLE
    .\scripts\pr.ps1 -Title "feat: validate uploads"
    Запушить текущую ветку и открыть PR в master.
#>
param(
    [string]$Title = "",
    [switch]$Draft,
    [switch]$DryRun
)

. "$PSScriptRoot\_common.ps1"
Set-Location $RepoRoot

$Base = "master"

$body = @'
## Что
<одно предложение: какое поведение изменилось>

## Зачем
<проблема или требование, из которого это следует; ссылка на задачу>

## Как
<ключевые решения и почему именно так>

## Проверка
локально: .\scripts\verify.ps1 — <впишите результат: зелёный / не запускался>
CI: <ссылка на прогон после пуша>

## Миграция и откат
<что нужно владельцу: переменные, миграции, перезапуск; как откатить — или «не требуется»>
'@

try {
    Assert-Command "git"
    Assert-Command "gh"

    $branch = (& git rev-parse --abbrev-ref HEAD)

    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($branch) -or $branch -eq "HEAD") {
        throw "Detached HEAD или не git-репозиторий: переключитесь на рабочую ветку."
    }

    if ($branch -eq "master") {
        throw "Текущая ветка — master. Работа идёт в отдельной ветке, PR открывается из неё."
    }

    if ($branch -like "orch/*/integration") {
        throw "Текущая ветка '$branch' — интеграционная. PR в master открывается из тематической ветки, а не из неё."
    }

    $status = (& git status --porcelain)

    if ($status) {
        Write-ErrMsg "Рабочее дерево грязное — закоммитьте изменения или спрячьте их (git stash) и повторите."
        $status | ForEach-Object { Write-Host "  $_" }
        exit 1
    }

    if ([string]::IsNullOrWhiteSpace($Title)) {
        throw "Нужен -Title: conventional-коммит по-русски, например 'feat: validate uploads'."
    }

    if ($DryRun) {
        Write-Step "Dry run: ничего не пушится и не создаётся"
        Write-Host "  git push -u origin $branch"

        $create = "  gh pr create --base $Base --head $branch"
        if ($Draft) { $create += " --draft" }
        $create += " --title `"$Title`" --body <шаблон ниже>"
        Write-Host $create
        Write-Host ""
        Write-Host "  Тело PR:"
        $body -split "`n" | ForEach-Object { Write-Host "    $_" }
        Write-Ok "Dry run завершён: ветка $branch -> $Base, ничего не отправлено"
        exit 0
    }

    & gh auth status *> $null
    if ($LASTEXITCODE -ne 0) {
        throw "gh не залогинен. Выполните: gh auth login"
    }

    Write-Step "Пуш ветки $branch"
    Invoke-Checked "git" @("push", "-u", "origin", $branch)

    $existing = (& gh pr view --json url -q .url 2>$null)

    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($existing)) {
        Write-WarnMsg "PR для этой ветки уже открыт: $existing"
        Write-Ok "Ветка запушена, новый PR не создавался"
        return
    }

    Write-Step "Создание PR в $Base"

    $arguments = @(
        "pr", "create",
        "--base", $Base,
        "--head", $branch,
        "--title", $Title,
        "--body", $body
    )
    if ($Draft) { $arguments += "--draft" }

    try {
        Invoke-Checked "gh" $arguments
    } catch {
        Write-ErrMsg $_.Exception.Message
        throw "gh pr create не удался. Проверить существующие PR: gh pr list --head $branch"
    }

    Write-Ok "PR создан"
    exit 0
}
catch {
    # Ошибка печатается через Write-ErrMsg, а не через голый throw: вызов
    # `powershell -File` оборачивает throw в NativeCommandError и заваливает
    # экран CategoryInfo.
    Write-ErrMsg $_.Exception.Message
    exit 1
}
