# todo-app

Full-stack Todo application built with **Angular 19**, **ASP.NET Core Web API (.NET 8)**, **Entity Framework Core**, and **SQLite**.

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js](https://nodejs.org/) (LTS) and npm

## Project Structure

- `backend/TodoApp.Api/` — ASP.NET Core Web API, EF Core, and SQLite persistence (`todoapp.db` with `AutoMigrate: true`)
- `backend/TodoApp.Api.Tests/` — Backend unit and integration tests
- `frontend/` — Angular 19 SPA with proxy configuration (`proxy.conf.json`) and theme persistence (`localStorage`)
- `contracts/` — Shared OpenAPI specification (`openapi.yaml`) and TypeScript contract definitions (`todo-api.types.ts`)

## Local Setup

### 1. Start the Backend API

```bash
dotnet restore TodoApp.sln
dotnet run --project backend/TodoApp.Api
```

The API listens on `http://localhost:5000` by default (configured in `backend/TodoApp.Api/Properties/launchSettings.json`), automatically applies EF Core SQLite migrations on startup, and allows CORS requests from `http://localhost:4200`.

### 2. Start the Frontend

```bash
cd frontend
npm install
npm start
```

The Angular dev server runs on `http://localhost:4200` and proxies `/api` and `/health` requests to `http://localhost:5000` via `frontend/proxy.conf.json`.

## Verification & Testing

### Backend Tests

```bash
dotnet test TodoApp.sln
```

Covers API startup, dependency injection, contract serialization/validation, EF Core SQLite persistence, CRUD endpoints, completion toggling, and statistics.

### Frontend Tests & Build

```bash
cd frontend
npm test
npm run build
```

Covers Angular bootstrap, components, models, theme service (`localStorage` persistence), HTTP/mock services, and production bundling.

### End-to-End & Restart Persistence Checks

1. Start both the backend (`http://localhost:5000`) and frontend (`http://localhost:4200`).
2. Create, edit, complete/reopen, search, filter, and delete todos, and verify statistics update accordingly.
3. Toggle the UI theme and reload the page to confirm `localStorage` theme persistence.
4. Restart the backend process and reload the frontend to confirm SQLite persistence in `todoapp.db`.
