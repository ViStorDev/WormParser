# --- Базовий образ для запуску ASP.NET ---
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

# --- Образ для збірки ---
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Копіюємо csproj та робимо restore
COPY ["WebParser.csproj", "."]
RUN dotnet restore "./WebParser.csproj"

# Копіюємо все і будуємо
COPY . .
RUN dotnet build "./WebParser.csproj" -c $BUILD_CONFIGURATION -o /app/build

# --- Публікація ---
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./WebParser.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# --- Фінальний образ ---
FROM base AS final
WORKDIR /app

# Копіюємо публікацію
COPY --from=publish /app/publish .

# Копіюємо додаткові файли
COPY ["filterConfig.txt", "."]

# Створюємо лог-папку
RUN mkdir -p logs

# --- Встановлюємо Playwright для динамічного рендерингу ---
RUN apt-get update && apt-get install -y wget ca-certificates curl gnupg \
    && curl -sSL https://deb.nodesource.com/setup_20.x | bash - \
    && apt-get install -y nodejs \
    && npm install -g playwright \
    && npx playwright install --with-deps \
    && rm -rf /var/lib/apt/lists/*

# --- Встановлюємо змінні оточення для ASP.NET ---
ENV DOTNET_RUNNING_IN_CONTAINER=true
ENV DOTNET_USE_POLLING_FILE_WATCHER=true
ENV DOTNET_USER_SECRETS=/app

# --- Точка входу ---
ENTRYPOINT ["dotnet", "WebParser.dll"]
