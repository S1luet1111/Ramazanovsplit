# Ramazanovsplit — сплиттер счетов

Веб-приложение для учёта общих расходов: делит каждый расход поровну между участниками,
считает балансы и схлопывает встречные долги в минимальный набор переводов.

🌐 **Сайт (GitHub Pages):** https://s1luet1111.github.io/Ramazanovsplit/

## Как это работает

- Основная версия — ASP.NET Core (C#) + SQLite: `Program.cs` генерирует страницу на сервере
  и сохраняет расходы в `splitflow.db`.
- `wwwroot/index.html` — та же страница в виде автономного статического сайта: она повторяет
  серверную вёрстку и логику расчётов, но хранит данные в браузере (`localStorage`).
  Именно она публикуется на GitHub Pages, поэтому сайт открывается по ссылке выше без сервера.

## Запуск локально (C#-версия)

```bash
dotnet run
```

## Структура

- `Program.cs` — backend: маршруты `/` и `/add`, SQLite, расчёт балансов и переводов
- `Ramazanov.csproj` — проект ASP.NET Core (`net8.0`)
- `wwwroot/index.html` — статическая версия для GitHub Pages
- `.github/workflows/pages.yml` — автодеплой на GitHub Pages из `wwwroot/`

## Деплой

Любой push в ветку `main` автоматически публикует `wwwroot/` на GitHub Pages
(workflow «Deploy to GitHub Pages»).
