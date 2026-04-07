# HTTP Monitor — WPF-приложение

Практическое задание по дисциплине «Программирование корпоративных систем»

## Структура проекта

```
HttpMonitor/
├── HttpMonitor.sln
└── HttpMonitor/
    ├── HttpMonitor.csproj
    ├── App.xaml / App.xaml.cs
    ├── MainWindow.xaml / MainWindow.xaml.cs
    ├── Models/
    │   └── Models.cs               — Модели данных
    └── Services/
        ├── HttpServer.cs           — HTTP-сервер (HttpListener)
        ├── HttpClientService.cs    — HTTP-клиент (HttpClient)
        └── LoadMonitor.cs          — Мониторинг нагрузки
```

## Требования

- .NET 8 SDK (https://dotnet.microsoft.com/download)
- Windows (WPF требует Windows)
- Visual Studio 2022 или JetBrains Rider

## Запуск

### Через Visual Studio
1. Открыть `HttpMonitor.sln`
2. Нажать F5 или "Запустить"

### Через командную строку
```bash
cd HttpMonitor
dotnet build
dotnet run --project HttpMonitor
```

> ⚠️ При запуске сервера на порту ниже 1024 или без прав администратора 
> могут потребоваться права администратора. Запустите Visual Studio 
> от имени администратора или выберите порт 8080+.

## Функциональность

### Вкладка «Сервер»
- Настройка порта и файла логов
- Запуск/остановка HTTP-сервера
- Статистика: всего запросов, GET/POST, среднее время обработки
- Таблица логов с фильтрацией по методу (GET/POST) и направлению
- Детали выбранного запроса (заголовки, тело, ответ)
- Экспорт логов в файл

### Вкладка «Клиент»
- Отправка GET и POST запросов
- Настройка URL, метода, тела запроса
- Пресеты: JSONPlaceholder, localhost:8080, httpbin
- Отображение ответа с кодом статуса и временем выполнения

### Вкладка «Аналитика»
- График нагрузки по минутам (последний час)
- График нагрузки по часам (последние 24 часа)
- Визуализация на Canvas (без сторонних библиотек)

### Вкладка «Системный лог»
- Все события приложения
- Очистка и сохранение в файл

## Тестирование сервера

После запуска сервера на порту 8080:

**GET-запрос (статус сервера):**
```
GET http://localhost:8080/
```

**POST-запрос (сохранение сообщения):**
```
POST http://localhost:8080/
Content-Type: application/json

{"message": "Привет, сервер!"}
```

Ответ POST:
```json
{
  "success": true,
  "id": "A1B2C3D4",
  "message": "Сообщение сохранено",
  "receivedAt": "2025-01-15 14:30:00"
}
```
