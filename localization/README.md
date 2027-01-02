# Локализация

Здесь лежат resx-ресурсы серверных сообщений (API и фоновые ошибки). Словари интерфейса SPA остаются в `web/src/i18n/` (`ru` — эталон, `en` — перевод).

## Файлы

- `Messages.resx` — русский язык; нейтральный/default-ресурс и fallback для остальных языков.
- `Messages.en.resx` — английский язык.
- `Messages.template.resx` — скелет для нового языка. В сборку не входит.

## Как добавить язык серверных сообщений

1. Скопируйте `Messages.template.resx` в `Messages.<culture>.resx` (например, `Messages.de.resx`).
2. Замените каждый `TODO` переводом. Не переименовывайте `data name`, не удаляйте ключи и сохраняйте `xml:space="preserve"`.
3. Добавьте культуру в `SupportedCultures` в `src/VENUS.Common/Localization/LocalizationDefaults.cs`.
4. Для неё же при необходимости добавьте локаль и словарь во фронтенде (`web/src/i18n/locale.ts`, `web/src/i18n/dictionary.ts`).
5. Соберите проект и проверьте ответы API с заголовком `Accept-Language: <culture>`.

Новые файлы `Messages.<culture>.resx` подхватываются `src/VENUS.Common/VENUS.Common.csproj` автоматически; шаблон из сборки исключён. Русский остаётся языком по умолчанию, пока культура не добавлена в `SupportedCultures`.
