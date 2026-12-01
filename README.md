# Фитнес-клуб · лабораторная работа № 4

Лабораторная работа «Инфраструктура» по дисциплине «Разработка корпоративных приложений». Цель — интегрировать отдельный генератор данных с сервером сервисно-ориентированного приложения.

| Вариант | Предметная область | База данных | Брокер сообщений |
| --- | --- | --- | --- |
| 3 | Фитнес-клуб | Microsoft SQL Server | RabbitMQ |

В предметной области контракт — запись клиента на персональное занятие. Она содержит клиента, тренера, зал, время начала и окончания и признак пробного посещения. REST API также поддерживает работу с клиентами, тренерами и специализациями и публикует аналитические запросы в Scalar. Сервер работает на ASP.NET Core и .NET 10, использует EF Core для SQL Server. Оркестрация выполняется через .NET Aspire 13.5.4.

## Структура решения

```text
FitnessClub.slnx
├── .github/
│   └── workflows/
│       └── Test.yml                                 — CI: восстановление, сборка, запуск тестов
│
├── docs/
│   └── screenshots/
│       ├── aspire-dashboard.png                     — скриншот Aspire Dashboard
│       └── scalar-openapi.png                       — скриншот документации Scalar
│
├── src/
│   ├── FitnessClub.Shared/                          — общие типы
│   │   └── Enums/                                   — Gender, Hall
│   │
│   ├── FitnessClub.Domain/                          — доменная модель
│   │   ├── Entities/                                — Person, Client, Trainer, Specialization, Enrollment
│   │   ├── Seeds/
│   │   │   └── DataSeeder.cs                        — начальные данные
│   │   └── Interfaces/                              — IRepository<T> и интерфейсы репозиториев
│   │
│   ├── FitnessClub.Contracts/                       — контракты API и сообщений
│   │   ├── Dto/                                     — DTO чтения и создания/изменения
│   │   ├── Exceptions/                              — NotFoundException, InvalidRequestException
│   │   ├── Interfaces/                              — интерфейсы сервисов
│   │   └── Messaging/
│   │       └── GeneratedEnrollment.cs                — сообщение RabbitMQ
│   │
│   ├── FitnessClub.Application/                     — бизнес-логика
│   │   ├── DependencyInjection/                     — регистрация сервисов
│   │   ├── Mapping/                                 — ручной маппинг Domain ↔ DTO
│   │   └── Services/                                — CRUD и аналитические запросы
│   │
│   ├── FitnessClub.Infrastructure.InMemory/         — хранилище в памяти
│   │   ├── DependencyInjection/
│   │   └── Repositories/                             — репозитории InMemory
│   │
│   ├── FitnessClub.Infrastructure.MsSqlServer/      — EF Core и SQL Server
│   │   ├── Configurations/                           — настройки таблиц
│   │   ├── DependencyInjection/                      — регистрация и применение миграций
│   │   ├── Migrations/
│   │   │   ├── 20261114132547_InitialCreate.cs       — исходные таблицы и данные
│   │   │   └── 20261130191719_TrackProcessedEnrollmentMessages.cs
│   │   │                                             — таблица обработанных сообщений
│   │   ├── Repositories/                             — EF-реализации репозиториев
│   │   ├── FitnessClubDbContext.cs                   — контекст базы данных
│   │   └── ProcessedEnrollmentMessage.cs             — ключ обработанного сообщения
│   │
│   ├── FitnessClub.Api/                             — ASP.NET Core Web API
│   │   ├── Controllers/                              — REST-контроллеры
│   │   ├── ExceptionHandling/                        — глобальный обработчик ошибок
│   │   ├── Messaging/
│   │   │   ├── EnrollmentConsumer.cs                 — приём и подтверждение RabbitMQ
│   │   │   └── GeneratedEnrollmentStore.cs           — транзакционное сохранение и дедупликация
│   │   └── Program.cs                                — DI, OpenAPI, Scalar и запуск API
│   │
│   ├── FitnessClub.Generator/                       — отдельное приложение генерации данных
│   │   ├── EnrollmentGenerator.cs                    — генерация записей с помощью Bogus
│   │   ├── EnrollmentPublisher.cs                    — публикация сообщений в RabbitMQ
│   │   └── Program.cs                                — конфигурация и запуск генератора
│   │
│   ├── FitnessClub.ServiceDefaults/                 — телеметрия и health checks Aspire
│   │   └── Extensions.cs
│   │
│   └── FitnessClub.AppHost/                         — оркестрация .NET Aspire
│       ├── Properties/
│       │   └── launchSettings.json                   — профили запуска
│       ├── AppHost.cs                                — SQL Server, RabbitMQ, API и генератор
│       └── FitnessClub.AppHost.csproj
│
└── tests/
    ├── FitnessClub.Domain.Tests/                    — тесты доменной модели
    └── FitnessClub.Generator.Tests/                 — тесты генератора и контракта сообщения
```
## Как проходит запись на занятие

1. **Aspire** запускает контейнеры SQL Server и RabbitMQ. API дожидается ресурсов и применяет миграции. При первом запуске исходная миграция добавляет демонстрационных клиентов, тренеров и занятия.
2. **FitnessClub.Generator** запускается после готовности API. Bogus выбирает из настроенных списков клиентов и тренеров, определяет зал, длительность и признак пробного посещения. Каждая запись получает свой `MessageId`. Единственная прямая ссылка генератора на проект решения ведёт в `FitnessClub.Contracts`.
3. **RabbitMQ** принимает JSON-сообщения по одному в очередь `fitnessclub.enrollments.v1`. Генератор дожидается подтверждения брокера для каждого сообщения. При временной недоступности RabbitMQ отправитель и получатель повторяют подключение с увеличивающейся задержкой от 1 до 15 секунд. При повторе отправки сохраняется исходный `MessageId`.
4. **ASP.NET Core API** читает очередь фоновым сервисом и вызывает тот же `EnrollmentService`, что и REST-контроллер. Сервис проверяет данные и наличие клиента и тренера. Запись в `Enrollments` и ключ сообщения в `ProcessedEnrollmentMessages` фиксируются одной транзакцией. RabbitMQ получает подтверждение после её завершения. Повторная доставка обработанного сообщения не создаёт ещё одну запись.
5. **Ошибки**. Невалидные сообщения попадают в `fitnessclub.enrollments.v1.failed`. При сбое записи сообщение возвращается в исходную очередь с задержкой. У quorum-очереди задан лимит повторных доставок, после которого сообщение переводится в очередь ошибок.

```mermaid
flowchart LR
    G["Generator · Bogus"] -->|"JSON через AMQP"| Q["RabbitMQ"]
    Q -->|"Доставка"| A["API · EnrollmentConsumer"]
    A -->|"Одна транзакция"| S[("SQL Server")]
    A -->|"ACK после COMMIT"| Q
    A -->|"REST / OpenAPI"| UI["Scalar"]
```

В варианте 3 транспорт генератора — RabbitMQ, поэтому требование задания о потоковой передаче применяется только к вариантам с gRPC. Записи передаются в RabbitMQ отдельными сообщениями.

### Настройки генератора

Переменные окружения указываются перед запуском AppHost, который передаёт их генератору. Списки ID должны ссылаться на существующих клиентов и тренеров. Их можно посмотреть через `GET /api/clients` и `GET /api/trainers`.

| Переменная | По умолчанию | Назначение |
| --- | --- | --- |
| `Generator__Count` | `10` | Размер партии, от 1 до 1000 |
| `Generator__ClientIds` | ID от 1 до 10 | ID клиентов через запятую |
| `Generator__TrainerIds` | ID от 1 до 10 | ID тренеров через запятую |
| `ConnectionStrings__rabbitmq` | Инъекция от Aspire | AMQP URI при отдельном запуске генератора или API |

При отдельном запуске API строка `ConnectionStrings__fitnessclub` задаёт подключение к SQL Server. Если AMQP URI отсутствует, REST API можно использовать отдельно.