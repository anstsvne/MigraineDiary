# MigraineDiary — Дневник мигрени

Веб-приложение для самостоятельного ведения дневника мигрени, регистрации приступов, приёма лекарственных препаратов и измерений артериального давления и пульса. Проект разработан в рамках курсовой работы. Приложение предназначено для учёта и анализа записей, а не для постановки диагноза или назначения лечения.

## Возможности

- Регистрация, вход, редактирование профиля, смена пароля и удаление аккаунта.
- Создание, просмотр, редактирование и удаление записей о приступах: даты, необязательное точное время, интенсивность, локализация боли, симптомы и триггеры.
- Календарь дневника, история записей, фильтрация и сортировка.
- Персональный справочник препаратов, учёт приёмов и их эффективности.
- Учёт давления и пульса с возможностью связать измерение с приступом.
- Статистика приступов и измерений, совместная аналитика, выбор периода и показатели за всё время.
- Экспорт данных в CSV.

## Архитектура и технологии

Клиентская часть представляет собой SPA на Vue 3, TypeScript, Vue Router и Pinia. Vite используется для разработки и сборки. Серверная часть реализована на C# и ASP.NET Core 8 Web API. Обмен данными осуществляется через HTTP API преимущественно в формате JSON. Entity Framework Core 8 и Npgsql обеспечивают работу с PostgreSQL 16. Для документирования API используется Swagger (OpenAPI).

```mermaid
flowchart LR
    U[Пользователь] --> F[Vue SPA]
    F -->|HTTP / JSON| A[ASP.NET Core Web API]
    A --> S[Сервисы бизнес-логики]
    S --> E[Entity Framework Core / Npgsql]
    E --> D[(PostgreSQL)]
```

## Требования к окружению

| Компонент | Версия |
| --- | --- |
| .NET SDK | 8.0, с поддержкой net8.0 |
| Node.js | 24.12 или новее в ветке 24 (также поддерживается 22.18+ в ветке 22) |
| npm | Поставляется с Node.js |
| PostgreSQL | 16 |
| Docker | Docker Desktop или Docker Engine; необходим также для интеграционных тестов |
| Git | Для получения исходного кода |

Команды ниже приведены для Windows PowerShell. Выполняйте их из корня репозитория, если не указано иное.

## Локальный запуск

### 1. Получение исходного кода

```powershell
git clone https://github.com/anstsvne/MigraineDiary.git
cd MigraineDiary
git switch develop
```

Ветка `develop` содержит актуальную разработку; `main` предназначена для итоговой версии проекта.

### 2. Запуск PostgreSQL

Для новой локальной базы создайте контейнер. Пароль генерируется локально; не используйте приведённые команды для публикации базы в интернет.

```powershell
$dbPassword = [Guid]::NewGuid().ToString('N')
docker run -d --name migraine-postgres -e "POSTGRES_PASSWORD=$dbPassword" -e POSTGRES_DB=migraine_diary -p 127.0.0.1:5433:5432 -v migraine-diary-data:/var/lib/postgresql/data postgres:16
```

Если контейнер `migraine-postgres` уже существует, не создавайте его повторно: выполните `docker start migraine-postgres` и используйте его фактические параметры подключения. Не удаляйте существующий контейнер или том ради повторного запуска. Проверьте готовность базы командой `docker exec migraine-postgres pg_isready -U postgres`.

### 3. Настройка серверной части

В репозитории строка подключения и секрет JWT намеренно не заполнены. Для локальной разработки используйте .NET User Secrets (идентификатор уже задан в проекте). Для новой базы из предыдущего шага:

```powershell
$api = '.\MigraineDiary.Api\MigraineDiary.Api.csproj'
$cs = "Host=localhost;Port=5433;Database=migraine_diary;Username=postgres;Password=$dbPassword"
dotnet user-secrets set 'ConnectionStrings:Postgres' $cs --project $api
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$rng.Dispose()
$jwtSecret = [Convert]::ToBase64String($bytes)
dotnet user-secrets set 'Jwt:Secret' $jwtSecret --project $api
Remove-Variable dbPassword,cs,jwtSecret,bytes -ErrorAction SilentlyContinue
```

Для уже существующей базы задайте её действительные имя, порт, пользователя и пароль вместо параметров новой базы. Не меняйте JWT Secret при каждом запуске: смена секрета делает ранее выданные токены недействительными. User Secrets предназначены только для локальной разработки и не являются зашифрованным хранилищем. В развёрнутом окружении используйте защищённую конфигурацию, например переменные `ConnectionStrings__Postgres` и `Jwt__Secret`.

### 4. Восстановление зависимостей и миграции

```powershell
dotnet restore .\MigraineDiary.sln
dotnet tool install dotnet-ef --tool-path "$env:TEMP\migraine-ef8" --version 8.0.31
$env:ASPNETCORE_ENVIRONMENT = 'Development'
& "$env:TEMP\migraine-ef8\dotnet-ef.exe" database update --project $api --startup-project $api
```

Если EF CLI уже установлен по указанному пути, пропустите установку. Миграции создают и обновляют схему базы данных. Для существующей базы перед обновлением рекомендуется резервное копирование.

### 5. Запуск API

```powershell
dotnet run --project .\MigraineDiary.Api\MigraineDiary.Api.csproj --launch-profile http
```

API: <http://localhost:5281>. Swagger: <http://localhost:5281/swagger> (в режиме Development).

### 6. Запуск клиента

В отдельном терминале из корня репозитория:

```powershell
cd frontend
npm ci
npm run dev
```

Откройте <http://localhost:5173>. Vite проксирует запросы `/api` на `http://localhost:5281`. Если порт 5173 занят, используйте адрес, указанный Vite в терминале. Зарегистрируйте собственную учётную запись; реальные пользовательские данные для демонстрации не требуются.

## Основные API-маршруты

| Метод | Маршрут | Назначение |
| --- | --- | --- |
| POST | `/api/auth/register` | Регистрация |
| POST | `/api/auth/login` | Вход, получение JWT |
| GET / PUT / DELETE | `/api/auth/me` | Просмотр, изменение и удаление аккаунта |
| POST | `/api/auth/change-password` | Смена пароля |
| GET / POST | `/api/migraine-attacks` | Список и создание приступов |
| GET / PUT / DELETE | `/api/migraine-attacks/{id}` | Работа с отдельным приступом |
| GET | `/api/migraine-attacks/calendar` | Календарь |
| GET | `/api/migraine-attacks/statistics` | Статистика приступов |
| GET / POST | `/api/medications` | Список и создание препаратов |
| GET / PUT / DELETE | `/api/medications/{id}` | Работа с отдельным препаратом |
| GET / POST | `/api/vital-measurements` | Список и создание измерений |
| GET / PUT / DELETE | `/api/vital-measurements/{id}` | Работа с отдельным измерением |
| GET | `/api/vital-measurements/statistics` | Статистика измерений |
| GET | `/api/symptoms`, `/api/triggers` | Справочники |
| GET | `/api/data-export` | Экспорт данных |

Кроме регистрации и входа, перечисленные маршруты требуют заголовок `Authorization: Bearer <token>`. Удаление аккаунта требует текущий пароль в теле запроса. Подробные параметры и модели запросов доступны в Swagger и исходных контрактах API.

## Безопасность

- Пароли хранятся в виде хешей ASP.NET Core PasswordHasher; устаревшие хеши обновляются при успешном входе.
- JWT проверяются по подписи, издателю, аудитории, сроку действия и SecurityStamp. Смена пароля отзывает ранее выданные токены.
- Данные дневника изолированы по идентификатору пользователя.
- Rate Limiting ограничивает запросы входа, регистрации, смены пароля и удаления аккаунта.
- Клиент хранит токен в sessionStorage и завершает сессию при истечении срока действия.
- Удаление аккаунта требует подтверждения паролем и удаляет связанные пользовательские данные.

## Тестирование и сборка

Из корня репозитория (Docker должен быть запущен):

```powershell
dotnet build .\MigraineDiary.sln -c Release
dotnet test .\MigraineDiary.Api.Tests\MigraineDiary.Api.Tests.csproj -c Release --no-build
```

Интеграционные тесты используют xUnit и Testcontainers с отдельным экземпляром PostgreSQL; рабочая база дневника не используется для тестовых данных.

Для фронтенда:

```powershell
cd frontend
npm ci
npm run type-check
npm test
npm run build
npx oxlint .
npx eslint .
npm audit
```

Проверка зависимостей .NET из корня:

```powershell
dotnet list .\MigraineDiary.Api\MigraineDiary.Api.csproj package --vulnerable --include-transitive
dotnet list .\MigraineDiary.Api.Tests\MigraineDiary.Api.Tests.csproj package --vulnerable --include-transitive
```

GitHub Actions: Backend CI выполняет восстановление зависимостей, сборку и интеграционные тесты; Frontend CI выполняет установку зависимостей, проверку типов, тесты в часовых поясах Asia/Tomsk и America/Bogota и сборку. Конфигурации находятся в `.github/workflows/`.

## Структура репозитория

```text
MigraineDiary/
├── .github/workflows/       # CI
├── MigraineDiary.Api/
│   ├── Auth/                # JWT и параметры авторизации
│   ├── Contracts/           # DTO запросов и ответов
│   ├── Controllers/         # HTTP API
│   ├── Data/                # DbContext и конфигурация модели
│   ├── Entities/            # Сущности предметной области
│   ├── Enums/               # Перечисления
│   ├── Exceptions/          # Обработка ошибок
│   ├── Migrations/          # Миграции EF Core
│   └── Services/            # Бизнес-логика
├── MigraineDiary.Api.Tests/ # Интеграционные тесты API
├── frontend/
│   └── src/
│       ├── api/             # HTTP-клиент и методы API
│       ├── assets/          # Ресурсы и стили
│       ├── components/      # Компоненты интерфейса
│       ├── layouts/         # Макеты страниц
│       ├── router/          # Маршрутизация
│       ├── stores/          # Состояние Pinia
│       ├── types/           # Типы данных
│       ├── utils/           # Вспомогательные функции
│       └── views/           # Страницы приложения
└── MigraineDiary.sln
```

## Ограничения

Проект рассчитан на локальное демонстрационное развёртывание. Для публичной эксплуатации необходимы HTTPS, защищённое хранение секретов, резервное копирование, настройка инфраструктуры и дополнительный аудит безопасности. Rate Limiting хранит состояние в памяти одного экземпляра API. Хранение JWT в sessionStorage не защищает от выполнения вредоносного JavaScript при XSS. Автоматизированные тесты фронтенда не заменяют полноценные браузерные E2E-тесты. Приложение не является медицинским диагностическим инструментом.
