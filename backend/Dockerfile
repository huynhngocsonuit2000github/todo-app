FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY backend/TodoApp.Api/TodoApp.Api.csproj backend/TodoApp.Api/
RUN dotnet restore backend/TodoApp.Api/TodoApp.Api.csproj

COPY backend/TodoApp.Api/ backend/TodoApp.Api/
RUN dotnet publish backend/TodoApp.Api/TodoApp.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish /app
RUN mkdir -p /data && chown -R app:app /data

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_CONTENTROOT=/app

USER app
WORKDIR /data
EXPOSE 8080

ENTRYPOINT ["dotnet", "/app/TodoApp.Api.dll"]
