# Публикация расширения JASS# в Visual Studio Code Marketplace

## Текущая конфигурация

Расширение находится в `src/jasssharp-vscode`. Его manifest содержит:

- имя пакета: `jasssharp`;
- publisher ID: `YD359Team`;
- версию, синхронизируемую из корневого `Version.props`;
- упаковщик `@vscode/vsce`.

GitHub Actions собирает и тестирует расширение, формирует VSIX и прикладывает его к GitHub Release. Для стабильных тегов `vX.Y.Z` отдельная задача публикует расширение в Visual Studio Code Marketplace через `vsce publish --oidc`. Теги с суффиксом prerelease (например, `v0.1.1-preview.1`) автоматически пропускают публикацию в Marketplace.

## Однократная настройка владельцем publisher

Для публикации используется Marketplace Trusted Publishing. Долгоживущий PAT в GitHub Secrets не нужен.

1. Откройте [Manage Publishers](https://marketplace.visualstudio.com/manage/publishers/).
2. Выберите publisher с ID `YD359Team` (этот ID уже указан в `package.json`; он должен существовать и принадлежать вам).
3. Откройте раздел **Trusted Publishing** и создайте policy:
   - **Policy name:** `JASS# GitHub Actions release` (или любое понятное имя);
   - **Repository owner:** `YD359Team`;
   - **Repository:** `JassSharp-solution`;
   - **Workflow:** `release.yml`;
   - **Environment:** оставить пустым — workflow не использует GitHub Environment.
4. Сохраните policy.

После этого GitHub Actions сможет получить краткоживущие полномочия через OIDC. Workflow запрашивает только `id-token: write` и `contents: read`; секреты публикации не требуются.

## Выпуск новой версии

1. Обновить версию в `Version.props`.
2. Добавить секцию этой версии в `CHANGELOG.md` — GitHub Release извлекает описание именно из неё.
3. Убедиться, что CI проходит на коммите релиза.
4. Создать и отправить тег `v<Version>`, совпадающий с `Version.props`.

После успешных compiler unit tests, smoke tests, VS Code extension tests и Lua runtime integration CI создаст GitHub Release и опубликует стабильную версию расширения в Marketplace. Prerelease-теги публикуют GitHub Release assets, но не отправляют расширение в Marketplace.

## Настройка для нескольких репозиториев

Расширения JASS# и ZeppelinForms для VS Code используют одного издателя `YD359Team`. Для каждого репозитория нужна отдельная политика Trusted Publishing, даже когда файлы workflow называются одинаково.

Идентификатор расширения JASS# в Marketplace — `YD359Team.jasssharp`. Если в установленном вручную VSIX указан прежний издатель `jasssharp`, удалите расширение `jasssharp.jasssharp` перед установкой новой сборки. VS Code различает их по полному идентификатору.

## Ручная локальная упаковка

Из каталога расширения:

```powershell
npm.cmd ci
npm.cmd test
npm.cmd run package
```

Команда создаёт VSIX, который можно установить вручную через **Install from VSIX...**. Публикация из локальной машины не нужна для обычного релиза.
